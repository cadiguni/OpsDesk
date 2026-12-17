using OpsDesk.Domain.Common;

namespace OpsDesk.Domain.Entities;

/// <summary>
/// Configuração geral do sistema, editada pelo gestor (especificação, seção 13.12). Linha única.
/// </summary>
public class SystemSettings : IHasUpdatedAt
{
    public const int SingletonId = 1;

    public const string DefaultOrganizationName = "OpsDesk";

    public const int EmailSignatureTemplateMaxLength = 20_000;

    public const int EmailSignaturePhotoUrlMaxLength = 500;

    /// <summary>Faixa aceita para o campo <c>{ajuste_vertical}</c>, em pixels.</summary>
    public const int EmailSignatureVerticalOffsetMin = -100;

    public const int EmailSignatureVerticalOffsetMax = 300;

    public int Id { get; set; } = SingletonId;

    /// <summary>Nome exibido no portal e nos e-mails. Nulo usa o nome do produto.</summary>
    public string? OrganizationName { get; set; }

    /// <summary>
    /// Qualquer pessoa pode criar conta pelo portal. Desligado, contas só nascem pela
    /// administração de usuários — o caso de quem não quer o portal aberto para a internet.
    /// </summary>
    public bool AllowSelfRegistration { get; set; } = true;

    /// <summary>
    /// Domínios aceitos no autocadastro, separados por vírgula, em minúsculas — por exemplo
    /// <c>empresa.com,empresa.com.br</c>. Vazio aceita qualquer domínio. Não restringe o que
    /// o gestor cadastra pela administração.
    /// </summary>
    public string? AllowedEmailDomains { get; set; }

    /// <summary>
    /// Botão "Entrar com Microsoft" no login. Usa o aplicativo do Entra ID já configurado para o
    /// e-mail (tenant, client id e secret), e cria a conta de solicitante no primeiro acesso de
    /// qualquer pessoa do tenant — independentemente do autocadastro, que é o cadastro com senha.
    /// </summary>
    public bool MicrosoftSignInEnabled { get; set; }

    /// <summary>
    /// Atribuição automática na abertura (especificação, seção 10.1). Desligada por padrão: ligar
    /// muda o que acontece com todo chamado novo, e é decisão de quem administra.
    /// </summary>
    public bool AutoAssignmentEnabled { get; set; }

    /// <summary>
    /// Gerador de assinatura de e-mail em "Minha assinatura" (especificação, seção 13.19). Desligado
    /// por padrão: a assinatura leva o nome da organização, e quem decide oferecê-la é o
    /// administrador.
    /// </summary>
    public bool EmailSignatureEnabled { get; set; }

    /// <summary>
    /// Modelo HTML da assinatura, com os campos entre chaves (<c>{nome}</c>, <c>{cargo}</c>…).
    /// Nulo usa o modelo padrão do produto, que não leva marca de empresa nenhuma.
    /// </summary>
    public string? EmailSignatureTemplate { get; set; }

    /// <summary>
    /// Endereço da foto de cada pessoa na assinatura, com <c>{usuario}</c> no lugar do login —
    /// por exemplo <c>https://empresa.com/fotos/{usuario}.png</c>. Fica aqui, e não no código nem
    /// no modelo padrão, porque é de cada instalação. Nulo: assinatura sem foto.
    /// </summary>
    public string? EmailSignaturePhotoUrl { get; set; }

    /// <summary>
    /// Valor padrão do campo <c>{ajuste_vertical}</c>, em pixels: quanto o texto desce para ficar
    /// na altura da foto. A equipe muda o de uma pessoa só em
    /// <see cref="EmailSignatureAdjustment.VerticalOffset"/>, quando a foto dela foi feita
    /// diferente das outras.
    /// </summary>
    public int EmailSignatureVerticalOffset { get; set; }

    public Guid? UpdatedById { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
