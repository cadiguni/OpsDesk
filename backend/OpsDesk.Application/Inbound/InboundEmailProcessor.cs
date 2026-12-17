using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpsDesk.Application.Abstractions;
using OpsDesk.Application.Attachments;
using OpsDesk.Application.Authorization;
using OpsDesk.Application.Categories;
using OpsDesk.Application.Notifications;
using OpsDesk.Application.Settings;
using OpsDesk.Application.Tickets;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Application.Inbound;

/// <summary>
/// Decide o destino de uma mensagem recebida (docs/integracao-email.md, seção 4): duplicata,
/// mensagem automática, spam, resposta a chamado existente ou chamado novo.
///
/// Roda num escopo próprio por mensagem, agindo em nome de quem a mandou (<see cref="IActorScope"/>):
/// o histórico e as notificações tratam a resposta por e-mail exatamente como a resposta
/// pelo portal — inclusive a regra de visibilidade. Quem manda "[OPS-000123]" no assunto sem
/// ser o solicitante nem da equipe não comenta no chamado alheio; a mensagem vira chamado
/// novo, dele.
/// </summary>
public partial class InboundEmailProcessor(
    IOpsDeskDbContext db,
    IActorScope actor,
    TicketService tickets,
    CategoryClassificationService classifier,
    TicketCommentService comments,
    AttachmentService attachments,
    IMailboxReader reader,
    EmailSettingsService emailSettings,
    IClock clock,
    ILogger<InboundEmailProcessor> logger)
{
    public const int TitleMaxLength = 200;

    /// <summary>
    /// Título do chamado de e-mail sem assunto. Fica fora da comparação com os chamados
    /// parecidos: todos os chamados sem assunto são idênticos entre si.
    /// </summary>
    public const string UntitledSubject = "Chamado sem assunto";

    public async Task ProcessAsync(Guid inboundId, CancellationToken cancellationToken = default)
    {
        var email = await db.InboundEmails
            .Include(e => e.EmailAccount)
            .SingleOrDefaultAsync(e => e.Id == inboundId, cancellationToken);

        if (email is null || email.Status is not (InboundEmailStatus.Pending or InboundEmailStatus.Failed))
        {
            return;
        }

        var headers = email.HeadersJson is null
            ? new Dictionary<string, string>()
            : JsonSerializer.Deserialize<Dictionary<string, string>>(email.HeadersJson) ?? [];

        // 4.2 — reentrega do mesmo e-mail.
        if (email.MessageId is { } messageId && await db.InboundEmails.AnyAsync(
                e => e.Id != email.Id
                     && e.EmailAccountId == email.EmailAccountId
                     && e.MessageId == messageId
                     && e.Status != InboundEmailStatus.Duplicate,
                cancellationToken))
        {
            await FinishAsync(email, InboundEmailStatus.Duplicate, cancellationToken);
            return;
        }

        // 4.3 — resposta de férias, aviso de falha, robô.
        var automatic = AutomaticMessageDetector.Check(email.FromAddress, email.EmailAccount.Address, headers);

        if (automatic.Held)
        {
            await HoldAsync(email, automatic, cancellationToken);
            return;
        }

        // 4.6 — regras da equipe, domínio, autenticação, conteúdo.
        var rules = await db.SpamRules.AsNoTracking().Where(r => r.IsActive).ToListAsync(cancellationToken);
        IReadOnlyCollection<string>? internalDomains = null;

        if (email.EmailAccount.InternalDomainsOnly)
        {
            internalDomains = SystemSettingsService.DomainsOf(
                await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken));
        }

        var spam = SpamClassifier.Classify(email.FromAddress, email.Subject, email.BodyText, headers, rules, internalDomains);

        if (spam.Held)
        {
            await HoldAsync(email, spam, cancellationToken);
            return;
        }

        email.SpamScore = spam.Score;

        await DeliverAsync(email, cancellationToken);
    }

    /// <summary>
    /// Entrega a mensagem — como resposta, ou como chamado novo. É também o que "não é spam"
    /// faz na caixa de SPAM: a revisão humana passa por cima da classificação, e não da
    /// regra de visibilidade.
    /// </summary>
    public async Task DeliverAsync(InboundEmail email, CancellationToken cancellationToken)
    {
        // 4.5 — quem mandou.
        var requester = await RequesterAsync(email, cancellationToken);

        if (requester is null)
        {
            await HoldAsync(email, new Verdict(true, 0, "Remetente com conta desativada"), cancellationToken);
            return;
        }

        actor.ActAs(requester.Id, requester.Role);
        var viewer = TicketViewer.From(requester);

        // 4.4 — resposta a chamado existente.
        var previousTicket = await LinkedTicketAsync(email, viewer, cancellationToken);

        if (previousTicket is { } linked)
        {
            var imported = await ImportAttachmentsAsync(email, requester.Id, cancellationToken);
            var reply = ReplyTextExtractor.Extract(ReplaceInlineImages(email.BodyText, imported));
            var attachable = await AttachableAsync(db, linked.Id, imported, cancellationToken);

            var result = await comments.AddAsync(
                linked.Id,
                new AddCommentRequest(Truncate(reply, 10_000), AttachmentIds: attachable.Count > 0 ? [.. attachable] : null),
                viewer,
                cancellationToken);

            if (result is AddCommentResult.Added)
            {
                email.TicketId = linked.Id;
                await FinishAsync(email, InboundEmailStatus.Processed, cancellationToken);
                return;
            }

            // Fechado há mais tempo que a janela, ou cancelado: a resposta vira chamado novo,
            // que cita o antigo para a equipe ligar os pontos.
            logger.LogInformation(
                "Resposta por e-mail ao {Code} não coube no chamado ({Result}); abrindo chamado novo.",
                linked.Code, result.GetType().Name);
        }

        // Reprocessamento depois de uma falha no meio do caminho: o chamado pode já existir.
        if (email.MessageId is { } messageId
            && await db.Tickets.Where(t => t.Source == TicketSource.Email && t.ExternalId == messageId)
                .Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken) is { } existing)
        {
            email.TicketId = existing;
            await FinishAsync(email, InboundEmailStatus.Processed, cancellationToken);
            return;
        }

        // 4.7 — chamado novo.
        var title = CleanSubject(email.Subject) is { Length: > 0 } clean
            ? Truncate(clean, TitleMaxLength)
            : UntitledSubject;

        var staged = await ImportAttachmentsAsync(email, requester.Id, cancellationToken);
        var body = ReplaceInlineImages(email.BodyText, staged);
        var description = string.IsNullOrWhiteSpace(body) ? "(mensagem sem texto)" : body.Trim();

        if (previousTicket is { } old)
        {
            description = $"Resposta por e-mail ao chamado {old.Code}, que já estava encerrado.\n\n{description}";
        }

        var category = email.EmailAccount.DefaultCategoryId is { } configured
                       && await db.Categories.AnyAsync(c => c.Id == configured && c.IsActive, cancellationToken)
            ? configured
            : await FallbackCategoryAsync(cancellationToken);

        // especificação, seção 7.1: as palavras-chave das categorias escolhem por cima da categoria
        // padrão da caixa, que fica para quando nada bate. Só a categoria: a prioridade
        // continua a padrão da caixa, e a triagem é da equipe.
        var classification = await classifier.ClassifyAsync(title, body, cancellationToken);

        var ticket = await tickets.CreateFromEmailAsync(
            requester.Id, title, Truncate(description, 20_000), category, email.EmailAccount.DefaultPriority, email.MessageId,
            classification, cancellationToken)
            ?? throw new InvalidOperationException(
                $"Não há política de SLA ativa para a prioridade {email.EmailAccount.DefaultPriority}.");

        // Anexos da abertura: do chamado, sem comentário, públicos como a descrição.
        foreach (var item in Distinct(staged).Take(AttachmentService.MaxPerTicket))
        {
            item.Attachment.TicketId = ticket.Id;
            item.Attachment.CommentId = null;
            item.Attachment.IsInternal = false;
        }

        email.TicketId = ticket.Id;
        await FinishAsync(email, InboundEmailStatus.Processed, cancellationToken);

        logger.LogInformation("E-mail de {From} virou o chamado {Code}.", email.FromAddress, ticket.Code);
    }

    /// <summary>Anexo do e-mail já gravado como pendente, em nome do remetente.</summary>
    internal sealed record ImportedAttachment(TicketAttachment Attachment, bool IsInline, string? ContentId);

    private List<ImportedAttachment>? _imported;

    /// <summary>
    /// Baixa os anexos da mensagem e os grava como anexos <b>pendentes</b> do remetente — o
    /// mesmo caminho do envio pelo portal (invariante 9): é o vínculo, logo em seguida, que
    /// os torna visíveis no chamado. Tipo e tamanho seguem as regras do portal; o que não
    /// serve fica de fora, sem impedir o chamado.
    ///
    /// Feito só na entrega, e não na leitura da caixa: duplicata, resposta automática e
    /// spam não ocupam armazenamento. Uma falha do Graph aqui falha o processamento, que
    /// volta à fila antes de qualquer chamado existir.
    /// </summary>
    private async Task<List<ImportedAttachment>> ImportAttachmentsAsync(
        InboundEmail email, Guid uploaderId, CancellationToken cancellationToken)
    {
        if (_imported is not null)
        {
            return _imported;
        }

        _imported = [];

        if (email.ProviderId is not { } providerId)
        {
            return _imported;
        }

        var settings = await db.EmailSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        if (emailSettings.LoadApplicationCredentials(settings) is not { } credentials)
        {
            return _imported;
        }

        var fetched = await reader.FetchAttachmentsAsync(
            credentials, email.EmailAccount.Address, providerId, AttachmentService.MaxFileSizeInBytes, cancellationToken);

        foreach (var file in fetched)
        {
            if (await attachments.StagePendingAsync(file.FileName, file.ContentType, file.Content, uploaderId, cancellationToken)
                is { } attachment)
            {
                _imported.Add(new ImportedAttachment(attachment, file.IsInline, NormalizeContentId(file.ContentId)));
            }
        }

        if (_imported.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return _imported;
    }

    /// <summary>
    /// Os anexos que entram num chamado que já existe. A imagem inline repetida — a da
    /// assinatura, que volta em toda resposta — entra uma vez só: a que já está no chamado,
    /// com o mesmo nome e tamanho, não entra de novo. E nunca além do teto por chamado, que
    /// faria o comentário inteiro ser recusado.
    /// </summary>
    internal static async Task<List<Guid>> AttachableAsync(
        IOpsDeskDbContext db, Guid ticketId, List<ImportedAttachment> imported, CancellationToken cancellationToken)
    {
        if (imported.Count == 0)
        {
            return [];
        }

        var existing = await db.TicketAttachments
            .Where(a => a.TicketId == ticketId)
            .Select(a => new { a.FileName, a.SizeInBytes })
            .ToListAsync(cancellationToken);

        var onTicket = existing.Select(a => (a.FileName, a.SizeInBytes)).ToHashSet();

        return [.. Distinct(imported)
            .Where(i => !i.IsInline || !onTicket.Contains((i.Attachment.FileName, i.Attachment.SizeInBytes)))
            .Take(Math.Max(0, AttachmentService.MaxPerTicket - existing.Count))
            .Select(i => i.Attachment.Id)];
    }

    /// <summary>A mesma imagem inline duas vezes na mesma mensagem entra uma vez.</summary>
    internal static IEnumerable<ImportedAttachment> Distinct(List<ImportedAttachment> imported)
    {
        var seen = new HashSet<(string, long)>();

        return imported.Where(i => !i.IsInline || seen.Add((i.Attachment.FileName, i.Attachment.SizeInBytes)));
    }

    /// <summary>
    /// O texto puro que o Graph entrega marca cada imagem inline como <c>[cid:…]</c>. A
    /// marca vira o nome do arquivo, que aparece logo abaixo como anexo; a de imagem que
    /// não foi trazida — grande demais, tipo recusado — vira só "[imagem]".
    /// </summary>
    internal static string ReplaceInlineImages(string text, List<ImportedAttachment> imported) =>
        ContentIdMark().Replace(text, match =>
            imported.FirstOrDefault(i => i.ContentId == NormalizeContentId(match.Groups[1].Value)) is { } found
                ? $"[imagem: {found.Attachment.FileName}]"
                : "[imagem]");

    internal static string? NormalizeContentId(string? contentId) =>
        contentId?.Trim().Trim('<', '>').ToLowerInvariant();

    [GeneratedRegex(@"\[cid:([^\]\s]+)\]", RegexOptions.IgnoreCase)]
    internal static partial Regex ContentIdMark();

    /// <summary>
    /// O solicitante, pelo endereço do remetente. Desconhecido vira usuário sem senha: é
    /// dono dos chamados que abriu por e-mail e os reencontra no portal quando definir uma
    /// senha por "esqueci minha senha". Conta desativada não abre chamado.
    /// </summary>
    private async Task<User?> RequesterAsync(InboundEmail email, CancellationToken cancellationToken)
    {
        var address = email.FromAddress.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == address, cancellationToken);

        if (user is not null)
        {
            return user.IsActive ? user : null;
        }

        var name = string.IsNullOrWhiteSpace(email.FromName) ? address.Split('@')[0] : email.FromName.Trim();

        user = new User { Name = Truncate(name, 200), Email = address, Role = UserRole.Requester };
        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);

        return user;
    }

    /// <summary>
    /// O chamado a que a mensagem responde: primeiro pelos cabeçalhos — uma mensagem já
    /// recebida no mesmo fio —, e depois pelo código no assunto, que é o que as
    /// notificações do OpsDesk levam. Só devolve chamado que o remetente enxerga.
    /// </summary>
    private async Task<Ticket?> LinkedTicketAsync(InboundEmail email, TicketViewer viewer, CancellationToken cancellationToken)
    {
        var referenced = $"{email.InReplyTo} {email.References}"
            .Split([' ', '\t', '\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .ToList();

        Guid? ticketId = null;

        if (referenced.Count > 0)
        {
            ticketId = await db.InboundEmails
                .Where(e => e.TicketId != null && e.MessageId != null && referenced.Contains(e.MessageId))
                .OrderByDescending(e => e.ReceivedAt)
                .Select(e => e.TicketId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (ticketId is null && TicketCodeInSubject().Match(email.Subject) is { Success: true } match)
        {
            var code = match.Groups[1].Value.ToUpperInvariant();
            ticketId = await db.Tickets.Where(t => t.Code == code).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken);
        }

        return ticketId is { } id
            ? await db.Tickets.AsNoTracking().VisibleTo(viewer).SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            : null;
    }

    private async Task<Guid> FallbackCategoryAsync(CancellationToken cancellationToken) =>
        await db.Categories.Where(c => c.IsActive && c.Name == "Outros").Select(c => (Guid?)c.Id).FirstOrDefaultAsync(cancellationToken)
        ?? await db.Categories.Where(c => c.IsActive).OrderBy(c => c.Name).Select(c => c.Id).FirstAsync(cancellationToken);

    private async Task HoldAsync(InboundEmail email, Verdict verdict, CancellationToken cancellationToken)
    {
        email.SpamScore = verdict.Score;
        email.SpamReason = verdict.Reason;
        await FinishAsync(email, InboundEmailStatus.Spam, cancellationToken);
    }

    private async Task FinishAsync(InboundEmail email, InboundEmailStatus status, CancellationToken cancellationToken)
    {
        email.Status = status;
        email.ProcessedAt = clock.UtcNow;
        email.ProcessingError = null;
        email.NextAttemptAt = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    /// <summary>
    /// O assunto como título: sem o código do chamado e sem os prefixos de resposta e
    /// encaminhamento que os clientes de e-mail empilham — senão todo chamado reaberto por
    /// e-mail começaria com "RE:".
    /// </summary>
    public static string CleanSubject(string subject)
    {
        var text = TicketCodeInSubject().Replace(subject, " ");

        string previous;
        do
        {
            previous = text;
            text = ReplyPrefix().Replace(text.Trim(), "");
        }
        while (text != previous);

        return MultipleSpaces().Replace(text, " ").Trim();
    }

    [GeneratedRegex(@"\[(OPS-\d{6,})\]", RegexOptions.IgnoreCase)]
    private static partial Regex TicketCodeInSubject();

    [GeneratedRegex(@"^(re|res|resp|fw|fwd|enc|tr|aw|wg)\s*(\[\d+\])?\s*:\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ReplyPrefix();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex MultipleSpaces();
}
