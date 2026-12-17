using System.Text;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using OpsDesk.Application.Abstractions;
using OpsDesk.Domain.Entities;

namespace OpsDesk.Application.Signatures;

/// <summary>Configuração do gerador, como o administrador a vê.</summary>
/// <param name="Template">O modelo em uso: o gravado, ou o padrão quando não há um.</param>
/// <param name="IsDefaultTemplate">Nenhum modelo gravado, vale o padrão do produto.</param>
/// <param name="DefaultTemplate">O padrão, para a tela oferecer "restaurar".</param>
/// <param name="PhotoUrl">
/// Endereço da foto de cada pessoa, com <c>{usuario}</c> no lugar do login. Nulo: assinatura
/// sem foto.
/// </param>
/// <param name="VerticalOffset">Valor padrão do campo <c>{ajuste_vertical}</c>, em pixels.</param>
public record EmailSignatureSettings(
    bool Enabled,
    string Template,
    bool IsDefaultTemplate,
    string DefaultTemplate,
    string? PhotoUrl,
    int VerticalOffset = 0);

/// <param name="Template">Vazio, ou igual ao padrão, volta ao padrão.</param>
/// <param name="PhotoUrl">Vazio tira a foto.</param>
public record UpdateEmailSignatureSettingsRequest(
    bool Enabled, string? Template, string? PhotoUrl = null, int VerticalOffset = 0);

/// <summary>Modelo, endereço da foto e ajuste vertical ainda não gravados, como estão na tela.</summary>
public record PreviewEmailSignatureRequest(string? Template, string? PhotoUrl = null, int VerticalOffset = 0);

/// <summary>A assinatura de quem pediu.</summary>
/// <param name="Html">Nulo com o gerador desligado.</param>
/// <param name="MissingJobTitle">
/// A conta não tem cargo: a assinatura sai sem ele, e a tela avisa que quem cadastra é o
/// administrador.
/// </param>
public record MyEmailSignature(bool Enabled, string? Html, bool MissingJobTitle);

public record EmailSignaturePreview(string Html);

/// <summary>
/// Os dados de uma pessoa que entram no modelo, ainda sem escape. <c>PhotoUrl</c> é o endereço
/// configurado, ainda com <c>{usuario}</c>.
/// </summary>
public record EmailSignatureData(
    string Name,
    string Email,
    string? JobTitle,
    string Organization,
    string? PhotoUrl = null,
    int VerticalOffset = 0);

/// <summary>
/// A correção da assinatura de uma pessoa, como a equipe a envia. Campo vazio ou nulo volta ao
/// de sempre: nome e cargo da conta, endereço da foto e ajuste vertical das configurações.
/// </summary>
/// <param name="PhotoUrl">Endereço completo da foto desta pessoa.</param>
/// <param name="VerticalOffset">Valor do campo <c>{ajuste_vertical}</c> só para esta pessoa.</param>
public record EmailSignatureAdjustmentRequest(
    string? Name = null, string? JobTitle = null, string? PhotoUrl = null, int? VerticalOffset = null);

/// <summary>
/// A assinatura de uma pessoa, como a equipe a vê no gerador: o resultado, a correção gravada
/// e o que vale sem ela, para a tela mostrar o padrão ao lado de cada campo.
/// </summary>
/// <param name="AccountName">Nome da conta, que vale sem correção.</param>
/// <param name="AccountJobTitle">Cargo da conta, que vale sem correção. Nulo: sem cargo.</param>
/// <param name="DefaultPhotoUrl">A foto montada com o login, sem correção. Nulo: sem foto.</param>
/// <param name="DefaultVerticalOffset">O ajuste vertical das configurações.</param>
/// <param name="TemplateUsesVerticalOffset">
/// O modelo tem <c>{ajuste_vertical}</c>. Sem ele, mexer no ajuste não muda nada, e a tela avisa.
/// </param>
/// <param name="MissingJobTitle">A assinatura sai sem cargo: nem a conta nem a correção têm um.</param>
public record PersonEmailSignature(
    Guid UserId,
    string Email,
    string AccountName,
    string? AccountJobTitle,
    string? DefaultPhotoUrl,
    int DefaultVerticalOffset,
    bool TemplateUsesVerticalOffset,
    EmailSignatureAdjustmentRequest Adjustment,
    string Html,
    bool MissingJobTitle);

public abstract record PersonEmailSignatureResult
{
    public sealed record Found(PersonEmailSignature Signature) : PersonEmailSignatureResult;

    public sealed record UserNotFound : PersonEmailSignatureResult;

    /// <summary>O gerador está desligado: com ele desligado, ninguém recebe assinatura.</summary>
    public sealed record Disabled : PersonEmailSignatureResult;
}

public class UpdateEmailSignatureSettingsRequestValidator : AbstractValidator<UpdateEmailSignatureSettingsRequest>
{
    public UpdateEmailSignatureSettingsRequestValidator()
    {
        RuleFor(r => r.Template).SetValidator(new EmailSignatureTemplateValidator());
        RuleFor(r => r.PhotoUrl).SetValidator(new EmailSignaturePhotoUrlValidator());
        RuleFor(r => r.VerticalOffset).SetValidator(new EmailSignatureVerticalOffsetValidator());
    }
}

public class PreviewEmailSignatureRequestValidator : AbstractValidator<PreviewEmailSignatureRequest>
{
    public PreviewEmailSignatureRequestValidator()
    {
        RuleFor(r => r.Template).SetValidator(new EmailSignatureTemplateValidator());
        RuleFor(r => r.PhotoUrl).SetValidator(new EmailSignaturePhotoUrlValidator());
        RuleFor(r => r.VerticalOffset).SetValidator(new EmailSignatureVerticalOffsetValidator());
    }
}

public class EmailSignatureAdjustmentRequestValidator : AbstractValidator<EmailSignatureAdjustmentRequest>
{
    public EmailSignatureAdjustmentRequestValidator()
    {
        RuleFor(r => r.Name)
            .MaximumLength(EmailSignatureAdjustment.NameMaxLength)
            .WithMessage($"O nome pode ter no máximo {EmailSignatureAdjustment.NameMaxLength} caracteres.");

        RuleFor(r => r.JobTitle)
            .MaximumLength(EmailSignatureAdjustment.JobTitleMaxLength)
            .WithMessage($"O cargo pode ter no máximo {EmailSignatureAdjustment.JobTitleMaxLength} caracteres.");

        RuleFor(r => r.PhotoUrl).SetValidator(new EmailSignaturePhotoUrlValidator());

        RuleFor(r => r.VerticalOffset!.Value)
            .SetValidator(new EmailSignatureVerticalOffsetValidator())
            .When(r => r.VerticalOffset.HasValue);
    }
}

/// <summary>Uma faixa larga o bastante para qualquer foto, e estreita para pegar dígito a mais.</summary>
public class EmailSignatureVerticalOffsetValidator : AbstractValidator<int>
{
    public EmailSignatureVerticalOffsetValidator()
    {
        RuleFor(offset => offset)
            .InclusiveBetween(SystemSettings.EmailSignatureVerticalOffsetMin, SystemSettings.EmailSignatureVerticalOffsetMax)
            .WithMessage(
                $"O ajuste vertical vai de {SystemSettings.EmailSignatureVerticalOffsetMin} a " +
                $"{SystemSettings.EmailSignatureVerticalOffsetMax} pixels.");
    }
}

/// <summary>
/// O endereço da foto: absoluto e em <c>https</c> — a assinatura é lida fora da empresa, e
/// programa de e-mail bloqueia imagem por <c>http</c> —, com <c>{usuario}</c> como único campo.
/// </summary>
public class EmailSignaturePhotoUrlValidator : AbstractValidator<string?>
{
    public EmailSignaturePhotoUrlValidator()
    {
        When(url => !string.IsNullOrWhiteSpace(url), () =>
        {
            RuleFor(url => url)
                .MaximumLength(SystemSettings.EmailSignaturePhotoUrlMaxLength)
                .WithMessage($"O endereço da foto pode ter no máximo {SystemSettings.EmailSignaturePhotoUrlMaxLength} caracteres.");

            RuleFor(url => url)
                .Must(url => EmailSignatureRenderer.IsPhotoUrl(url!))
                .WithMessage("O endereço da foto precisa ser completo e começar por https://, como https://empresa.com/fotos/{usuario}.png.");

            RuleFor(url => url)
                .Must(url => EmailSignatureRenderer.UnknownFields(url, EmailSignatureRenderer.PhotoUrlFields).Count == 0)
                .WithMessage("No endereço da foto, o único campo é {usuario}.");
        });
    }
}

/// <summary>Regras do modelo, as mesmas para gravar e para pré-visualizar.</summary>
public class EmailSignatureTemplateValidator : AbstractValidator<string?>
{
    public EmailSignatureTemplateValidator()
    {
        RuleFor(t => t)
            .MaximumLength(SystemSettings.EmailSignatureTemplateMaxLength)
            .WithMessage($"O modelo pode ter no máximo {SystemSettings.EmailSignatureTemplateMaxLength} caracteres.");

        // Os programas de e-mail descartam script, e a pessoa abre o arquivo baixado no
        // próprio navegador: num modelo de assinatura, script só pode ser engano ou abuso.
        RuleFor(t => t)
            .Must(t => t is null || !t.Contains("<script", StringComparison.OrdinalIgnoreCase))
            .WithMessage("O modelo não pode ter <script>: os programas de e-mail o descartam.");

        // Campo com erro de digitação, ou trazido de outro gerador, sairia literal em toda
        // assinatura. Melhor recusar ao gravar do que descobrir no e-mail de alguém.
        RuleFor(t => t)
            .Must(t => EmailSignatureRenderer.UnknownFields(t).Count == 0)
            .WithMessage(t =>
                $"Campo desconhecido: {string.Join(", ", EmailSignatureRenderer.UnknownFields(t))}. " +
                $"Os campos são {string.Join(", ", EmailSignatureRenderer.Fields.Select(f => $"{{{f}}}"))}.");
    }
}

/// <summary>
/// Troca os campos do modelo pelos dados da pessoa. Mora aqui, e só aqui, para a assinatura e a
/// pré-visualização do administrador saírem iguais.
/// </summary>
public static partial class EmailSignatureRenderer
{
    /// <summary>
    /// Os campos aceitos no modelo, em minúsculas. <c>usuario</c> é a parte do e-mail antes da
    /// arroba. <c>foto</c> é a imagem pronta, ou nada quando não há endereço de foto configurado;
    /// <c>endereco_foto</c> é só o endereço, para quem quer montar a própria <c>&lt;img&gt;</c>.
    /// <c>ajuste_vertical</c> é um número de pixels, para o modelo usar num estilo — como
    /// <c>padding-top: {ajuste_vertical}px</c> — e a equipe acertar a altura do texto ao lado
    /// de uma foto feita diferente.
    /// </summary>
    public static readonly IReadOnlyList<string> Fields =
        ["nome", "cargo", "email", "usuario", "organizacao", "foto", "endereco_foto", "ajuste_vertical"];

    public static bool UsesVerticalOffset(string template) =>
        template.Contains("{ajuste_vertical}", StringComparison.OrdinalIgnoreCase);

    /// <summary>No endereço da foto, o login é o que distingue uma pessoa da outra.</summary>
    public static readonly IReadOnlyList<string> PhotoUrlFields = ["usuario"];

    /// <summary>Largura da imagem do campo <c>{foto}</c>, em pixels.</summary>
    public const int PhotoWidth = 100;

    /// <summary>
    /// Só palavra simples entre chaves conta como campo. Regra de CSS (<c>{color: red}</c>) tem
    /// espaço ou dois-pontos e passa intacta.
    /// </summary>
    [GeneratedRegex(@"\{([A-Za-z_]+)\}")]
    private static partial Regex FieldPattern();

    public static string Render(string template, EmailSignatureData data)
    {
        var login = data.Email.Split('@')[0];
        var photoUrl = PhotoUrlOf(data.PhotoUrl, login);

        // Já em HTML, com o escape feito: `foto` é marcação, e não texto.
        var html = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["nome"] = Escape(data.Name),
            ["cargo"] = Escape(data.JobTitle ?? string.Empty),
            ["email"] = Escape(data.Email),
            ["usuario"] = Escape(login),
            ["organizacao"] = Escape(data.Organization),
            ["endereco_foto"] = Escape(photoUrl ?? string.Empty),
            ["ajuste_vertical"] = data.VerticalOffset.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["foto"] = photoUrl is null
                ? string.Empty
                : $"<img src=\"{Escape(photoUrl)}\" width=\"{PhotoWidth}\" alt=\"{Escape(data.Name)}\" " +
                  $"style=\"display: block; width: {PhotoWidth}px; height: auto; border: 0;\">",
        };

        return FieldPattern().Replace(template, match =>
            html.TryGetValue(match.Groups[1].Value, out var value) ? value : match.Value);
    }

    /// <summary>
    /// O endereço da foto de uma pessoa. O login entra com escape de URL: é parte do caminho, e
    /// um <c>+</c> no e-mail quebraria o endereço.
    /// </summary>
    public static string? PhotoUrlOf(string? configured, string login) =>
        string.IsNullOrWhiteSpace(configured)
            ? null
            : FieldPattern().Replace(configured.Trim(), match =>
                string.Equals(match.Groups[1].Value, "usuario", StringComparison.OrdinalIgnoreCase)
                    ? Uri.EscapeDataString(login)
                    : match.Value);

    public static bool IsPhotoUrl(string url) =>
        Uri.TryCreate(FieldPattern().Replace(url.Trim(), "x"), UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && !string.IsNullOrEmpty(uri.Host);

    public static IReadOnlyList<string> UnknownFields(string? template) => UnknownFields(template, Fields);

    public static IReadOnlyList<string> UnknownFields(string? text, IReadOnlyList<string> accepted) =>
        text is null
            ? []
            : FieldPattern().Matches(text)
                .Select(m => m.Value)
                .Where(field => !accepted.Contains(field[1..^1], StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

    /// <summary>
    /// Escapa só o que muda o sentido do HTML. Não usa <c>WebUtility.HtmlEncode</c>, que troca
    /// acento por entidade: a pessoa baixa o arquivo, e "Conclu&amp;#237;do" no código-fonte da
    /// própria assinatura parece defeito, mesmo exibindo certo.
    /// </summary>
    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var c in value)
        {
            builder.Append(c switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\'' => "&#39;",
                _ => c.ToString()
            });
        }

        return builder.ToString();
    }
}

/// <summary>
/// Gerador de assinatura de e-mail (especificação, seções 13.19 e 13.20). A assinatura sai dos dados
/// da conta — nome, cargo e e-mail —, da correção que a equipe gravou para a pessoa, quando há,
/// e do modelo que o administrador mantém. A pessoa não edita a própria: é isso que mantém as
/// assinaturas iguais entre si. Nada é enviado por e-mail; quem a tem copia ou baixa.
/// </summary>
public class EmailSignatureService(IOpsDeskDbContext db)
{
    public const string AuditArea = "Signature";

    /// <summary>
    /// Modelo do produto: tabela com estilo em linha, que é o que os programas de e-mail
    /// respeitam. Sem logotipo nem endereço de site, porque não sabe de que empresa é. A foto
    /// só aparece com endereço configurado: sem ele, <c>{foto}</c> fica vazio e a linha some.
    /// </summary>
    public const string DefaultTemplate =
        """
        <table cellpadding="0" cellspacing="0" style="border-collapse: collapse; font-family: Arial, Helvetica, sans-serif; color: #212529;">
          <tr>
            <td style="padding: 0;">{foto}</td>
          </tr>
          <tr>
            <td style="padding: 6px 0 2px 0; font-size: 16px; font-weight: bold;">{nome}</td>
          </tr>
          <tr>
            <td style="padding: 0 0 10px 0; font-size: 13px; color: #6c757d;">{cargo}</td>
          </tr>
          <tr>
            <td style="padding: 8px 0 0 0; border-top: 2px solid #2563eb; font-size: 12px; color: #6c757d;">
              <strong style="color: #212529;">{organizacao}</strong><br>
              <a href="mailto:{email}" style="color: #6c757d; text-decoration: none;">{email}</a>
            </td>
          </tr>
        </table>
        """;

    public async Task<EmailSignatureSettings> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        View(await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken));

    public async Task<EmailSignatureSettings> UpdateSettingsAsync(
        UpdateEmailSignatureSettingsRequest request, Guid actorId, CancellationToken cancellationToken = default)
    {
        var settings = await db.SystemSettings.SingleOrDefaultAsync(cancellationToken);

        if (settings is null)
        {
            settings = new SystemSettings();
            db.SystemSettings.Add(settings);
        }

        var template = Normalize(request.Template);
        var photoUrl = string.IsNullOrWhiteSpace(request.PhotoUrl) ? null : request.PhotoUrl.Trim();
        var changed = new List<string>();

        if (settings.EmailSignatureEnabled != request.Enabled)
        {
            settings.EmailSignatureEnabled = request.Enabled;
            changed.Add("EmailSignatureEnabled");
        }

        if (settings.EmailSignatureTemplate != template)
        {
            settings.EmailSignatureTemplate = template;
            changed.Add("EmailSignatureTemplate");
        }

        if (settings.EmailSignaturePhotoUrl != photoUrl)
        {
            settings.EmailSignaturePhotoUrl = photoUrl;
            changed.Add("EmailSignaturePhotoUrl");
        }

        if (settings.EmailSignatureVerticalOffset != request.VerticalOffset)
        {
            settings.EmailSignatureVerticalOffset = request.VerticalOffset;
            changed.Add("EmailSignatureVerticalOffset");
        }

        if (changed.Count > 0)
        {
            settings.UpdatedById = actorId;

            db.SettingsAudit.Add(new SettingsAuditEntry
            {
                Area = AuditArea,
                ChangedFields = string.Join(",", changed),
                ChangedById = actorId
            });

            await db.SaveChangesAsync(cancellationToken);
        }

        return View(settings);
    }

    /// <summary>
    /// O modelo ainda não gravado, com os dados de quem está configurando — que é quem tem
    /// certeza de como o próprio nome deve sair. Funciona com o gerador desligado: é como o
    /// administrador confere antes de ligar.
    /// </summary>
    public async Task<EmailSignaturePreview?> PreviewAsync(
        PreviewEmailSignatureRequest request, Guid userId, CancellationToken cancellationToken = default)
    {
        var data = await DataOfAsync(userId, cancellationToken);

        return data is null
            ? null
            : new EmailSignaturePreview(EmailSignatureRenderer.Render(
                Normalize(request.Template) ?? DefaultTemplate,
                data with { PhotoUrl = request.PhotoUrl, VerticalOffset = request.VerticalOffset }));
    }

    public async Task<MyEmailSignature> GetMineAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var settings = await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        if (settings is not { EmailSignatureEnabled: true })
        {
            return new MyEmailSignature(false, null, false);
        }

        var data = await DataOfAsync(userId, cancellationToken)
            ?? throw new InvalidOperationException($"Usuário autenticado {userId} não encontrado.");

        return new MyEmailSignature(
            true,
            EmailSignatureRenderer.Render(settings.EmailSignatureTemplate ?? DefaultTemplate, data),
            data.JobTitle is null);
    }

    /// <summary>
    /// A assinatura de qualquer pessoa, para a equipe gerar e corrigir (especificação, seção 13.20).
    /// Com <paramref name="draft"/>, aplica a correção ainda não gravada, sem gravar.
    /// </summary>
    public async Task<PersonEmailSignatureResult> GetForAsync(
        Guid userId, EmailSignatureAdjustmentRequest? draft = null, CancellationToken cancellationToken = default)
    {
        var settings = await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

        if (settings is not { EmailSignatureEnabled: true })
        {
            return new PersonEmailSignatureResult.Disabled();
        }

        var person = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Name,
                u.Email,
                JobTitle = u.JobTitle == null ? null : u.JobTitle.Name,
                Adjustment = db.EmailSignatureAdjustments.FirstOrDefault(a => a.UserId == u.Id)
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (person is null)
        {
            return new PersonEmailSignatureResult.UserNotFound();
        }

        var adjustment = draft is null ? ViewOf(person.Adjustment) : Normalize(draft);
        var template = settings.EmailSignatureTemplate ?? DefaultTemplate;
        var data = Apply(
            new EmailSignatureData(
                person.Name,
                person.Email,
                person.JobTitle,
                settings.OrganizationName ?? SystemSettings.DefaultOrganizationName,
                settings.EmailSignaturePhotoUrl,
                settings.EmailSignatureVerticalOffset),
            adjustment);

        return new PersonEmailSignatureResult.Found(new PersonEmailSignature(
            userId,
            person.Email,
            person.Name,
            person.JobTitle,
            EmailSignatureRenderer.PhotoUrlOf(settings.EmailSignaturePhotoUrl, person.Email.Split('@')[0]),
            settings.EmailSignatureVerticalOffset,
            EmailSignatureRenderer.UsesVerticalOffset(template),
            adjustment,
            EmailSignatureRenderer.Render(template, data),
            data.JobTitle is null));
    }

    /// <summary>
    /// Grava a correção da assinatura de uma pessoa. Tudo vazio apaga a correção, e a pessoa
    /// volta à assinatura de sempre.
    /// </summary>
    public async Task<PersonEmailSignatureResult> AdjustAsync(
        Guid userId, EmailSignatureAdjustmentRequest request, Guid actorId, CancellationToken cancellationToken = default)
    {
        if (!await db.SystemSettings.AnyAsync(s => s.EmailSignatureEnabled, cancellationToken))
        {
            return new PersonEmailSignatureResult.Disabled();
        }

        if (!await db.Users.AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return new PersonEmailSignatureResult.UserNotFound();
        }

        var wanted = Normalize(request);
        var isEmpty = wanted is { Name: null, JobTitle: null, PhotoUrl: null, VerticalOffset: null };
        var adjustment = await db.EmailSignatureAdjustments.SingleOrDefaultAsync(a => a.UserId == userId, cancellationToken);

        if (adjustment is null && !isEmpty)
        {
            db.EmailSignatureAdjustments.Add(new EmailSignatureAdjustment
            {
                UserId = userId,
                Name = wanted.Name,
                JobTitle = wanted.JobTitle,
                PhotoUrl = wanted.PhotoUrl,
                VerticalOffset = wanted.VerticalOffset,
                UpdatedById = actorId
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        else if (adjustment is not null && isEmpty)
        {
            db.EmailSignatureAdjustments.Remove(adjustment);
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (adjustment is not null && ViewOf(adjustment) != wanted)
        {
            adjustment.Name = wanted.Name;
            adjustment.JobTitle = wanted.JobTitle;
            adjustment.PhotoUrl = wanted.PhotoUrl;
            adjustment.VerticalOffset = wanted.VerticalOffset;
            adjustment.UpdatedById = actorId;

            await db.SaveChangesAsync(cancellationToken);
        }

        return await GetForAsync(userId, cancellationToken: cancellationToken);
    }

    private static EmailSignatureData Apply(EmailSignatureData data, EmailSignatureAdjustmentRequest adjustment) =>
        data with
        {
            Name = adjustment.Name ?? data.Name,
            JobTitle = adjustment.JobTitle ?? data.JobTitle,
            PhotoUrl = adjustment.PhotoUrl ?? data.PhotoUrl,
            VerticalOffset = adjustment.VerticalOffset ?? data.VerticalOffset
        };

    private static EmailSignatureAdjustmentRequest ViewOf(EmailSignatureAdjustment? adjustment) =>
        adjustment is null
            ? new EmailSignatureAdjustmentRequest()
            : new EmailSignatureAdjustmentRequest(
                adjustment.Name, adjustment.JobTitle, adjustment.PhotoUrl, adjustment.VerticalOffset);

    /// <summary>Texto em branco conta como não preenchido, e o que sobra perde os espaços das pontas.</summary>
    private static EmailSignatureAdjustmentRequest Normalize(EmailSignatureAdjustmentRequest request) =>
        new(Blank(request.Name), Blank(request.JobTitle), Blank(request.PhotoUrl), request.VerticalOffset);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<EmailSignatureData?> DataOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var settings = await db.SystemSettings
            .AsNoTracking()
            .Select(s => new { s.OrganizationName, s.EmailSignaturePhotoUrl, s.EmailSignatureVerticalOffset })
            .SingleOrDefaultAsync(cancellationToken);

        var data = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new EmailSignatureData(
                u.Name,
                u.Email,
                u.JobTitle == null ? null : u.JobTitle.Name,
                settings == null || settings.OrganizationName == null
                    ? SystemSettings.DefaultOrganizationName
                    : settings.OrganizationName,
                settings == null ? null : settings.EmailSignaturePhotoUrl,
                settings == null ? 0 : settings.EmailSignatureVerticalOffset))
            .SingleOrDefaultAsync(cancellationToken);

        if (data is null)
        {
            return null;
        }

        // A correção da equipe vale também na assinatura que a pessoa abre sozinha.
        var adjustment = await db.EmailSignatureAdjustments
            .AsNoTracking()
            .SingleOrDefaultAsync(a => a.UserId == userId, cancellationToken);

        return Apply(data, ViewOf(adjustment));
    }

    private static EmailSignatureSettings View(SystemSettings? settings) =>
        new(
            settings?.EmailSignatureEnabled ?? false,
            settings?.EmailSignatureTemplate ?? DefaultTemplate,
            settings?.EmailSignatureTemplate is null,
            DefaultTemplate,
            settings?.EmailSignaturePhotoUrl,
            settings?.EmailSignatureVerticalOffset ?? 0);

    /// <summary>Vazio ou igual ao padrão grava nulo, para o padrão do produto continuar valendo se mudar.</summary>
    private static string? Normalize(string? template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return null;
        }

        var trimmed = template.Trim();

        return trimmed == DefaultTemplate.Trim() ? null : trimmed;
    }
}
