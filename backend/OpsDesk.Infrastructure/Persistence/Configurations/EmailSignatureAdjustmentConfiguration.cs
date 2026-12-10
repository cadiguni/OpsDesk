using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpsDesk.Domain.Entities;

namespace OpsDesk.Infrastructure.Persistence.Configurations;

public class EmailSignatureAdjustmentConfiguration : IEntityTypeConfiguration<EmailSignatureAdjustment>
{
    public void Configure(EntityTypeBuilder<EmailSignatureAdjustment> builder)
    {
        // Uma correção por pessoa: a chave é a própria pessoa.
        builder.HasKey(a => a.UserId);

        builder.Property(a => a.Name).HasMaxLength(EmailSignatureAdjustment.NameMaxLength);
        builder.Property(a => a.JobTitle).HasMaxLength(EmailSignatureAdjustment.JobTitleMaxLength);
        builder.Property(a => a.PhotoUrl).HasMaxLength(SystemSettings.EmailSignaturePhotoUrlMaxLength);

        // A correção é da pessoa, e some com ela: só se apaga conta sem histórico.
        builder.HasOne(a => a.User)
            .WithOne()
            .HasForeignKey<EmailSignatureAdjustment>(a => a.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(a => a.UpdatedById)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
