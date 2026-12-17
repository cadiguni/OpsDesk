using OpsDesk.Domain.Common;

namespace OpsDesk.Domain.Entities;

/// <summary>
/// Correção da assinatura de e-mail de uma pessoa (especificação, seção 13.20), feita pela equipe
/// quando o cadastro ou a foto não dão a assinatura certa: o cargo que não está no catálogo, a
/// foto com outro nome de arquivo, o texto fora da altura de uma foto feita diferente.
///
/// Cada campo nulo deixa valer o de sempre: nome e cargo da conta, endereço e ajuste vertical
/// das configurações. Vale em toda assinatura da pessoa, inclusive na que ela mesma abre em
/// "Minha assinatura". Sem nenhum campo preenchido, a linha não existe.
/// </summary>
public class EmailSignatureAdjustment : IHasUpdatedAt
{
    public const int NameMaxLength = 200;

    public const int JobTitleMaxLength = 100;

    public Guid UserId { get; set; }

    public User User { get; set; } = null!;

    public string? Name { get; set; }

    public string? JobTitle { get; set; }

    /// <summary>Endereço completo da foto, no lugar do montado com o login.</summary>
    public string? PhotoUrl { get; set; }

    /// <summary>Valor do campo <c>{ajuste_vertical}</c> só para esta pessoa, em pixels.</summary>
    public int? VerticalOffset { get; set; }

    public Guid? UpdatedById { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
