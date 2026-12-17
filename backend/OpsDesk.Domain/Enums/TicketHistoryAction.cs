namespace OpsDesk.Domain.Enums;

/// <summary>Tipo de evento registrado em <c>TicketHistory</c>. Persistido como string.</summary>
public enum TicketHistoryAction
{
    Created,
    StatusChanged,
    PriorityChanged,
    CategoryChanged,
    TechnicianAssigned,
    TechnicianUnassigned,
    CommentAdded,
    InternalCommentAdded,
    Resolved,
    Closed,
    Cancelled,

    /// <summary>Resolvido ou fechado de volta para atendimento.</summary>
    Reopened,

    /// <summary>
    /// A categoria foi escolhida pela classificação automática na abertura. Sem autor, e com
    /// a palavra-chave que decidiu em <c>NewValue</c>; a categoria é a do próprio chamado
    /// (<c>Ticket.AutoCategoryId</c>).
    /// </summary>
    CategoryClassified,

    /// <summary>
    /// A categoria foi escolhida pelos chamados parecidos já encerrados (especificação, seção 7.3),
    /// porque nenhuma palavra-chave decidiu. Sem autor, e com o código do chamado mais
    /// parecido em <c>NewValue</c> — por isso só a equipe vê este evento: o código é de um
    /// chamado de outra pessoa.
    /// </summary>
    CategoryClassifiedBySimilarTickets,

    /// <summary>
    /// Tag posta ou tirada, com o nome dela naquele momento em <c>NewValue</c> ou
    /// <c>PreviousValue</c>. Só a equipe vê estes eventos, como vê as tags.
    /// </summary>
    TagAdded,

    TagRemoved,

    /// <summary>
    /// Responsável escolhido pela atribuição automática na abertura (especificação, seção 10.1),
    /// sem autor e com o identificador do responsável em <c>NewValue</c>, como em
    /// <see cref="TechnicianAssigned"/>. Um evento por motivo.
    /// </summary>
    AutoAssignedByCategory,

    AutoAssignedByRotation
}
