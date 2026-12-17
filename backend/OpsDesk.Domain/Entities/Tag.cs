using OpsDesk.Domain.Common;

namespace OpsDesk.Domain.Entities;

/// <summary>
/// Marca livre da equipe, várias por chamado (especificação, seção 7.2). Criada na hora por quem
/// atende; o administrador renomeia, mescla e exclui. Só a equipe a vê.
/// </summary>
public class Tag : IHasUpdatedAt
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Como foi digitada pela primeira vez, sem espaço sobrando.</summary>
    public string Name { get; set; } = null!;

    /// <summary>
    /// Sem acento, minúscula, pontuação como espaço: "VPN", "vpn" e "Vpn." são a mesma tag.
    /// É a chave única, e é por ela que o filtro da lista procura.
    /// </summary>
    public string NormalizedName { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<TicketTag> Tickets { get; set; } = [];
}

/// <summary>Uma tag num chamado. Pôr e tirar entram no histórico, pelo interceptor.</summary>
public class TicketTag
{
    public Guid TicketId { get; set; }

    public Ticket Ticket { get; set; } = null!;

    public Guid TagId { get; set; }

    public Tag Tag { get; set; } = null!;

    public Guid? AddedById { get; set; }

    public DateTimeOffset AddedAt { get; set; }
}
