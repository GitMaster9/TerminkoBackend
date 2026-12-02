using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class RegistrationConfiguration : IEntityTypeConfiguration<Registration>
{
    public const int StatusMaxLength = 20;

    public void Configure(EntityTypeBuilder<Registration> builder)
    {
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).ValueGeneratedNever();

        builder.Property(r => r.RegisteredAtUtc).IsRequired();

        builder.Property(r => r.Status)
            .HasConversion<string>()
            .HasMaxLength(StatusMaxLength)
            .IsRequired();

        builder.Property(r => r.CancelledAtUtc);

        builder.Ignore(r => r.IsActive);

        // One row per player per session (re-signing up reuses it), enforced by the
        // database too, so two simultaneous requests can't create a duplicate.
        builder.HasIndex(r => new { r.SessionId, r.UserId }).IsUnique();

        builder.HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
