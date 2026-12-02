using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public const int StatusMaxLength = 20;

    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.StartsAtUtc).IsRequired();
        builder.Property(s => s.Duration).IsRequired();

        builder.Property(s => s.Location)
            .HasMaxLength(Session.LocationMaxLength)
            .IsRequired();

        builder.Property(s => s.Capacity).IsRequired();

        builder.Property(s => s.Status)
            .HasConversion<string>()
            .HasMaxLength(StatusMaxLength)
            .IsRequired();

        builder.Property(s => s.CreatedAtUtc).IsRequired();

        // Computed in code, not columns.
        builder.Ignore(s => s.EndsAtUtc);
        builder.Ignore(s => s.IsFull);

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(s => s.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        // Deleting a schedule keeps its past sessions (for history), just unlinked.
        builder.HasOne<Schedule>()
            .WithMany()
            .HasForeignKey(s => s.ScheduleId)
            .OnDelete(DeleteBehavior.SetNull);

        // "Upcoming sessions of a group" query.
        builder.HasIndex(s => new { s.GroupId, s.StartsAtUtc });

        // The session generator can never create the same occurrence twice.
        builder.HasIndex(s => new { s.ScheduleId, s.StartsAtUtc }).IsUnique();

        builder.HasMany(s => s.Registrations)
            .WithOne()
            .HasForeignKey(r => r.SessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(s => s.Registrations)
            .HasField("_registrations")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
