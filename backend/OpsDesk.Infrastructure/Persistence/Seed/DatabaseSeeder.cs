using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpsDesk.Domain.Entities;
using OpsDesk.Domain.Enums;

namespace OpsDesk.Infrastructure.Persistence.Seed;

/// <summary>
/// Popula os dados de referência do sistema.
///
/// Categorias, políticas de SLA e feriados são dados que a aplicação não funciona sem, e
/// entram em qualquer ambiente. Usuários de exemplo entram apenas em desenvolvimento, por
/// motivo óbvio: são credenciais conhecidas.
///
/// O método é idempotente — roda a cada subida da API sem duplicar nada.
/// </summary>
public class DatabaseSeeder(
    OpsDeskDbContext db,
    IPasswordHasher<User> passwordHasher,
    IOptions<BootstrapAdminOptions> bootstrapOptions,
    ILogger<DatabaseSeeder> logger)
{
    /// <summary>Senha dos usuários de exemplo. Vale apenas em desenvolvimento.</summary>
    public const string DevelopmentPassword = "OpsDesk@123";

    /// <summary>
    /// O catálogo inicial, com palavras-chave de partida para a classificação automática
    /// (especificação, seção 7.1). São um começo: o administrador ajusta pela tela de categorias.
    /// A migration <c>AddCategoryKeywords</c> tem uma cópia destas listas para quem já tinha
    /// o catálogo antes delas — de propósito, porque migration não muda depois de aplicada.
    /// </summary>
    public static readonly (string Name, string Description, string[] Keywords)[] Categories =
    [
        ("Acesso", "Permissões, contas e bloqueios de acesso",
            ["senha", "acesso", "login", "bloqueado", "bloqueada", "desbloquear", "permissao", "permissoes", "liberar acesso", "conta"]),
        ("Hardware", "Equipamentos, periféricos e manutenção física",
            ["notebook", "computador", "monitor", "teclado", "mouse", "headset", "fone", "webcam", "carregador", "nao liga"]),
        ("Software", "Instalação, licença e erro de aplicativo",
            ["instalar", "instalacao", "licenca", "office", "excel", "word", "teams", "aplicativo"]),
        ("Rede", "Conectividade, Wi-Fi e cabeamento",
            ["internet", "wifi", "wi-fi", "rede", "sem conexao", "cabo de rede", "ponto de rede"]),

        // "remoto" além de "acesso remoto": a expressão contém "acesso", da categoria Acesso,
        // e as duas empatariam. Com as duas palavras, VPN ganha.
        ("VPN", "Acesso remoto à rede corporativa",
            ["vpn", "forticlient", "acesso remoto", "remoto"]),
        ("E-mail", "Caixa postal, listas e entrega de mensagens",
            ["e-mail", "email", "outlook", "caixa de entrada", "caixa postal", "lista de distribuicao", "spam"]),
        ("Impressora", "Fila de impressão, driver e suprimentos",
            ["impressora*", "imprimir", "impressao", "toner", "scanner", "digitalizar", "papel"]),
        ("Sistemas internos", "Aplicações desenvolvidas pela própria empresa", []),
        ("Banco de dados", "Consulta, desempenho e restauração de dados",
            ["banco de dados", "sql", "postgres*", "restaurar", "backup"]),
        ("Servidores", "Infraestrutura de servidores e serviços",
            ["servidor*", "fora do ar"]),
        ("Cloud/Azure", "Recursos em nuvem e assinaturas",
            ["azure", "nuvem", "cloud"]),
        ("Outros", "Assuntos que não se encaixam nas demais categorias", [])
    ];

    /// <summary>
    /// Prazos da seção 8 da especificação, sempre em horas úteis. A especificação expressa a resolução
    /// em dias úteis, e um dia útil é o expediente inteiro: 08:00 às 18:00, dez horas.
    /// </summary>
    private static readonly (TicketPriority Priority, int ResponseHours, int ResolutionHours)[] SlaPolicies =
    [
        (TicketPriority.Low, 24, 50),     // 5 dias úteis
        (TicketPriority.Medium, 8, 30),   // 3 dias úteis
        (TicketPriority.High, 4, 10),     // 1 dia útil
        (TicketPriority.Critical, 1, 4)
    ];

    public async Task SeedAsync(bool includeDevelopmentUsers, CancellationToken cancellationToken = default)
    {
        await SeedCategoriesAsync(cancellationToken);
        await SeedSlaPoliciesAsync(cancellationToken);
        await SeedHolidaysAsync(cancellationToken);

        if (includeDevelopmentUsers)
        {
            await SeedDevelopmentUsersAsync(cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Catálogo inicial de categorias, só em banco sem nenhuma.
    ///
    /// Depois da instalação o catálogo é do gestor, que renomeia e desativa pela tela de
    /// administração. Comparar por nome, como antes, recriava a categoria renomeada a
    /// cada subida em desenvolvimento e a cada <c>--seed</c> em produção: renomear "VPN"
    /// para "Acesso remoto" terminava com as duas no seletor. Desativada não conta como
    /// ausente pelo mesmo motivo — desativar é decisão, e o seed não a desfaz.
    /// </summary>
    private async Task SeedCategoriesAsync(CancellationToken cancellationToken)
    {
        if (await db.Categories.AnyAsync(cancellationToken))
        {
            return;
        }

        db.Categories.AddRange(
            Categories.Select(c => new Category { Name = c.Name, Description = c.Description, Keywords = [.. c.Keywords] }));

        logger.LogInformation("Seed: {Count} categorias adicionadas.", Categories.Length);
    }

    private async Task SeedSlaPoliciesAsync(CancellationToken cancellationToken)
    {
        var existing = await db.SlaPolicies
            .Where(p => p.IsActive)
            .Select(p => p.Priority)
            .ToListAsync(cancellationToken);

        var missing = SlaPolicies
            .Where(p => !existing.Contains(p.Priority))
            .Select(p => new SlaPolicy
            {
                Priority = p.Priority,
                ResponseHours = p.ResponseHours,
                ResolutionHours = p.ResolutionHours
            })
            .ToList();

        if (missing.Count > 0)
        {
            db.SlaPolicies.AddRange(missing);
            logger.LogInformation("Seed: {Count} políticas de SLA adicionadas.", missing.Count);
        }
    }

    /// <summary>
    /// Garante os feriados nacionais do ano corrente e dos dois seguintes, e grava.
    ///
    /// Chamado todo dia pela renovação em segundo plano. Fora de desenvolvimento o seed
    /// roda uma vez, na instalação, e sem isto a janela parava no terceiro ano: dali em
    /// diante, feriado contaria como expediente — em silêncio, e o sintoma seria prazo
    /// estranho, não erro.
    /// </summary>
    /// <returns>Quantos feriados entraram.</returns>
    public async Task<int> RenewHolidaysAsync(CancellationToken cancellationToken = default)
    {
        var added = await SeedHolidaysAsync(cancellationToken);

        if (added > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return added;
    }

    /// <summary>
    /// Feriados nacionais que faltam. A comparação é pela data, e conta o feriado
    /// desligado pelo gestor: ele existe, só não vale — recriá-lo desfaria a decisão.
    /// </summary>
    private async Task<int> SeedHolidaysAsync(CancellationToken cancellationToken)
    {
        // O ano corrente e os dois seguintes. Prazo de chamado não olha mais longe que isso.
        var currentYear = DateTime.UtcNow.Year;
        var candidates = Enumerable.Range(currentYear, 3)
            .SelectMany(BrazilianHolidays.ForYear)
            .ToList();

        var existing = await db.Holidays
            .Select(h => h.Date)
            .ToListAsync(cancellationToken);

        var missing = candidates
            .Where(h => !existing.Contains(h.Date))
            .GroupBy(h => h.Date)
            .Select(g => g.First())
            .ToList();

        if (missing.Count > 0)
        {
            db.Holidays.AddRange(missing);
            logger.LogInformation("Seed: {Count} feriados adicionados.", missing.Count);
        }

        return missing.Count;
    }

    /// <summary>
    /// Cria o primeiro gestor a partir de <see cref="BootstrapAdminOptions"/>.
    ///
    /// Roda uma única vez, no sentido que importa: havendo qualquer gestor no banco, não
    /// faz nada. É o que impede a variável de ambiente esquecida no orquestrador de
    /// ressuscitar uma conta administrativa a cada deploy — inclusive depois de alguém a
    /// ter desativado de propósito, que é o caso perigoso.
    ///
    /// Quando o e-mail já pertence a alguém, promovemos essa conta em vez de tentar criar
    /// outra: é o que a pessoa que se cadastrou pelo portal e agora precisa administrar o
    /// sistema espera, e evita colidir no índice único. Nesse caminho a senha
    /// configurada é ignorada — a pessoa já tem a dela.
    /// </summary>
    public async Task<BootstrapAdminResult> EnsureBootstrapAdminAsync(
        CancellationToken cancellationToken = default)
    {
        var options = bootstrapOptions.Value;

        if (!options.IsConfigured)
        {
            logger.LogInformation(
                "Bootstrap: {Section}:Email e {Section}:Password não configurados, nada a fazer.",
                BootstrapAdminOptions.SectionName, BootstrapAdminOptions.SectionName);

            return BootstrapAdminResult.NotConfigured;
        }

        if (await db.Users.AnyAsync(u => u.Role == UserRole.Manager, cancellationToken))
        {
            logger.LogInformation("Bootstrap: já existe administrador no sistema, nada a fazer.");

            return BootstrapAdminResult.ManagerAlreadyExists;
        }

        // Mesmo critério do login: e-mail é identificador, sempre em minúsculas.
        var email = options.Email!.Trim().ToLowerInvariant();

        var existing = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (existing is not null)
        {
            existing.Role = UserRole.Manager;
            existing.IsActive = true;

            await db.SaveChangesAsync(cancellationToken);

            logger.LogWarning(
                "Bootstrap: {Email} já existia e foi promovido a administrador. A senha configurada " +
                "foi ignorada — a conta mantém a senha que já tinha.", email);

            return BootstrapAdminResult.Promoted;
        }

        var manager = new User
        {
            Name = options.Name.Trim(),
            Email = email,
            Role = UserRole.Manager,

            // A senha chegou por configuração, e configuração vaza. Vale uma vez.
            MustChangePassword = true
        };

        // Invariante 8 do CLAUDE.md: o hash sai do PasswordHasher, nunca de código próprio.
        manager.PasswordHash = passwordHasher.HashPassword(manager, options.Password!);

        db.Users.Add(manager);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogWarning(
            "Bootstrap: administrador {Email} criado. A senha configurada vale uma vez e precisa ser " +
            "trocada no primeiro acesso.", email);

        return BootstrapAdminResult.Created;
    }

    private async Task SeedDevelopmentUsersAsync(CancellationToken cancellationToken)
    {
        (string Email, string Name, UserRole Role)[] users =
        [
            ("gestor@opsdesk.local", "Administradora de Suporte", UserRole.Manager),
            ("tecnico@opsdesk.local", "Técnico de Suporte", UserRole.Technician),
            ("usuario@opsdesk.local", "Usuário de Exemplo", UserRole.Requester)
        ];

        var existing = await db.Users
            .Select(u => u.Email)
            .ToListAsync(cancellationToken);

        foreach (var (email, name, role) in users.Where(u => !existing.Contains(u.Email)))
        {
            var user = new User { Email = email, Name = name, Role = role };

            // Invariante 8 do CLAUDE.md: o hash sai do PasswordHasher, nunca de código próprio.
            user.PasswordHash = passwordHasher.HashPassword(user, DevelopmentPassword);

            db.Users.Add(user);
            logger.LogInformation("Seed: usuário de desenvolvimento {Email} ({Role}).", email, role);
        }
    }
}

/// <summary>O que o bootstrap do primeiro gestor fez, para o comando relatar.</summary>
public enum BootstrapAdminResult
{
    /// <summary>Sem e-mail ou sem senha em configuração.</summary>
    NotConfigured,

    /// <summary>Já havia gestor: o bootstrap não toca em sistema já instalado.</summary>
    ManagerAlreadyExists,

    /// <summary>Conta já existente promovida a gestor, com a senha que já tinha.</summary>
    Promoted,

    /// <summary>Gestor criado, com troca de senha obrigatória no primeiro acesso.</summary>
    Created
}
