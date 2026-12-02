using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class ScheduleConfiguration : IEntityTypeConfiguration<Schedule>
{
    public const int DayOfWeekMaxLength = 10;

    public void Configure(EntityTypeBuilder<Schedule> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.DayOfWeek)
            .HasConversion<string>()
            .HasMaxLength(DayOfWeekMaxLength)
            .IsRequired();

        builder.Property(s => s.StartTime).IsRequired();   // PostgreSQL "time"
        builder.Property(s => s.Duration).IsRequired();    // PostgreSQL "interval"

        builder.Property(s => s.Location)
            .HasMaxLength(Session.LocationMaxLength)
            .IsRequired();

        builder.Property(s => s.Capacity).IsRequired();
        builder.Property(s => s.IsActive).IsRequired();
        builder.Property(s => s.CreatedAtUtc).IsRequired();

        builder.HasOne<Group>()
            .WithMany()
            .HasForeignKey(s => s.GroupId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
