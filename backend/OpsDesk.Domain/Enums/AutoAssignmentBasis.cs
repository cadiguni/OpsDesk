namespace OpsDesk.Domain.Enums;

/// <summary>Por que a atribuição automática escolheu o responsável (especificação, seção 10.1).</summary>
public enum AutoAssignmentBasis
{
    /// <summary>Um dos responsáveis da categoria do chamado.</summary>
    Category,

    /// <summary>A categoria não tem responsável disponível: o rodízio entre os técnicos.</summary>
    Rotation
}
