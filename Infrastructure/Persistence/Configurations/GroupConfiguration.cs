using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class GroupConfiguration : IEntityTypeConfiguration<Group>
{
    public void Configure(EntityTypeBuilder<Group> builder)
    {
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).ValueGeneratedNever();

        builder.Property(g => g.Name)
            .HasMaxLength(Group.NameMaxLength)
            .IsRequired();

        builder.Property(g => g.InviteCode)
            .HasMaxLength(Group.InviteCodeLength)
            .IsFixedLength()
            .IsRequired();

        builder.HasIndex(g => g.InviteCode).IsUnique();

        builder.Property(g => g.TimeZoneId)
            .HasMaxLength(Group.TimeZoneIdMaxLength)
            .IsRequired();

        builder.Property(g => g.CreatedAtUtc).IsRequired();

        builder.HasMany(g => g.Members)
            .WithOne()
            .HasForeignKey(m => m.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        // EF reads and writes the private _members list directly,
        // while the rest of the code only sees the read-only Members.
        builder.Navigation(g => g.Members)
            .HasField("_members")
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
