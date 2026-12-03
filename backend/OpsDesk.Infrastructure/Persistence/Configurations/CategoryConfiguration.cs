using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsDesk.Domain.Entities;

namespace OpsDesk.Infrastructure.Persistence.Configurations;

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Name).HasMaxLength(100).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(500);

        // text[] do PostgreSQL. A lista é curta e sempre lida inteira com a categoria; uma
        // tabela própria só acrescentaria junção.
        builder.Property(c => c.Keywords).IsRequired();
        builder.Property(c => c.AssigneeIds).IsRequired();

        builder.HasIndex(c => c.Name).IsUnique();
    }
}
