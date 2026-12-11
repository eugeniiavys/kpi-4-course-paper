using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>users</c>: email — <c>citext</c> з унікальним індексом (NFR-01).</summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.Property(u => u.Email).HasColumnType("citext").HasMaxLength(254);
        b.Property(u => u.PasswordHash).HasMaxLength(200);
        b.Property(u => u.DisplayName).HasMaxLength(100);
        b.Property(u => u.SecurityStamp).HasMaxLength(64);
        b.HasIndex(u => u.Email).IsUnique();
    }
}
