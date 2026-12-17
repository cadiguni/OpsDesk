using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsDesk.Domain.Entities;

namespace OpsDesk.Infrastructure.Persistence.Configurations;

public class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public const int NameMaxLength = 40;

    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Name).HasMaxLength(NameMaxLength).IsRequired();
        builder.Property(t => t.NormalizedName).HasMaxLength(NameMaxLength).IsRequired();

        // A unicidade é pela forma normalizada: é ela que impede "VPN" e "vpn" lado a lado,
        // mesmo quando duas pessoas criam a tag ao mesmo tempo.
        builder.HasIndex(t => t.NormalizedName).IsUnique();
    }
}

public class TicketTagConfiguration : IEntityTypeConfiguration<TicketTag>
{
    public void Configure(EntityTypeBuilder<TicketTag> builder)
    {
        builder.HasKey(tt => new { tt.TicketId, tt.TagId });

        builder.HasOne(tt => tt.Ticket)
            .WithMany(t => t.Tags)
            .HasForeignKey(tt => tt.TicketId)
            .OnDelete(DeleteBehavior.Cascade);

        // Excluir tag na administração tira a tag dos chamados; é uma operação de catálogo,
        // feita em lote, e não um evento de cada chamado (especificação, seção 13.17).
        builder.HasOne(tt => tt.Tag)
            .WithMany(t => t.Tickets)
            .HasForeignKey(tt => tt.TagId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(tt => tt.AddedById)
            .OnDelete(DeleteBehavior.SetNull);

        // O filtro da lista vai da tag aos chamados.
        builder.HasIndex(tt => tt.TagId);
    }
}
