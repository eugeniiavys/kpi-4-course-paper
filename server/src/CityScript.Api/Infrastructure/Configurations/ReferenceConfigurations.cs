using CityScript.Api.Domain;
using CityScript.Api.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>districts</c>: код — PK, полігон району в <c>geography</c>.</summary>
public sealed class DistrictConfiguration : IEntityTypeConfiguration<District>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<District> b)
    {
        b.HasKey(d => d.Code);
        b.Property(d => d.Code).HasMaxLength(32);
        b.Property(d => d.NameUk).HasMaxLength(100);
        b.Property(d => d.Geom).HasColumnType("geography (multipolygon, 4326)").IsRequired();
        b.HasIndex(d => d.Geom).HasMethod("gist");
    }
}

/// <summary>Таблиця <c>categories</c> з довідковими даними.</summary>
public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.HasKey(c => c.Code);
        b.Property(c => c.Code).HasMaxLength(32);
        b.Property(c => c.NameUk).HasMaxLength(100);
        b.Property(c => c.Icon).HasMaxLength(50);
        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_categories_default_price_level", "default_price_level BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_categories_default_visit_minutes", "default_visit_minutes > 0");
        });
        b.HasData(SeedData.Categories);
    }
}

/// <summary>Таблиця <c>atmosphere_tags</c> з фіксованим списком тегів.</summary>
public sealed class AtmosphereTagConfiguration : IEntityTypeConfiguration<AtmosphereTag>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AtmosphereTag> b)
    {
        b.HasKey(t => t.Code);
        b.Property(t => t.Code).HasMaxLength(32);
        b.Property(t => t.NameUk).HasMaxLength(100);
        b.HasData(SeedData.AtmosphereTags);
    }
}

/// <summary>Таблиця <c>settings</c>: ключ — PK, значення — <c>jsonb</c>.</summary>
public sealed class SettingConfiguration : IEntityTypeConfiguration<Setting>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Setting> b)
    {
        b.HasKey(s => s.Key);
        b.Property(s => s.Key).HasMaxLength(100);
        b.Property(s => s.Value).HasColumnType("jsonb");
        b.HasData(SeedData.Settings);
    }
}
