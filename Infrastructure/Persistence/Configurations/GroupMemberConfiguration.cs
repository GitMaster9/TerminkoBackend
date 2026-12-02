using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class GroupMemberConfiguration : IEntityTypeConfiguration<GroupMember>
{
    public const int RoleMaxLength = 20;

    public void Configure(EntityTypeBuilder<GroupMember> builder)
    {
        // A user can be in a group only once.
        builder.HasKey(m => new { m.GroupId, m.UserId });

        // Stored as text ("Admin"/"Member"): readable in the database,
        // and safe if the enum values are ever reordered.
        builder.Property(m => m.Role)
            .HasConversion<string>()
            .HasMaxLength(RoleMaxLength)
            .IsRequired();

        builder.Property(m => m.JoinedAtUtc).IsRequired();

        builder.HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // IsAdmin is computed from Role, it's not a column.
        builder.Ignore(m => m.IsAdmin);
    }
}
