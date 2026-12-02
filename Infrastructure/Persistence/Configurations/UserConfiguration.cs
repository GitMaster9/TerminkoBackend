using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TerminkoBackend.Domain;

namespace TerminkoBackend.Infrastructure.Persistence.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(u => u.Id);
        // Ids are generated in the domain (Guid v7), never by the database.
        builder.Property(u => u.Id).ValueGeneratedNever();

        builder.Property(u => u.DisplayName)
            .HasMaxLength(User.DisplayNameMaxLength)
            .IsRequired();

        builder.Property(u => u.Email)
            .HasMaxLength(User.EmailMaxLength)
            .IsRequired();

        // Email is normalized to lowercase in the entity, so a plain unique index is enough.
        builder.HasIndex(u => u.Email).IsUnique();

        builder.Property(u => u.CreatedAtUtc).IsRequired();
    }
}
