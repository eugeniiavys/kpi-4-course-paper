using CityScript.Api.Common.Geo;
using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>locations</c> (spec §3, NFR-13…15).</summary>
/// <remarks>
/// Частковий UNIQUE-індекс <c>(lower(name), lower(address)) WHERE source = 'Manual'</c> (ключ кураторського
/// імпорту) EF не вміє описати — він створюється SQL-ом у міграції <c>InitialSchema</c>.
/// </remarks>
public sealed class LocationConfiguration : IEntityTypeConfiguration<Location>
{
    /// <summary>CHECK меж Києва (bbox) для колонки <c>geography(Point)</c>.</summary>
    // Invariant — інакше в українській локалі вийде «50,21» і SQL зламається.
    public static string KyivBoundsCheck(string column) => FormattableString.Invariant(
        $"ST_Y({column}::geometry) BETWEEN {KyivGeo.MinLat} AND {KyivGeo.MaxLat} AND ST_X({column}::geometry) BETWEEN {KyivGeo.MinLng} AND {KyivGeo.MaxLng}");

    public const string ManualUniqueIndex = "ux_locations_manual_name_address";

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Location> b)
    {
        b.Property(l => l.OsmType).HasMaxLength(10);
        b.Property(l => l.Name).HasMaxLength(300);
        b.Property(l => l.CategoryCode).HasMaxLength(32);
        b.Property(l => l.DistrictCode).HasMaxLength(32);
        b.Property(l => l.Address).HasMaxLength(300);
        b.Property(l => l.OpeningHours).HasMaxLength(500);
        b.Property(l => l.GooglePlaceId).HasMaxLength(200);
        b.Property(l => l.CommonsImage).HasMaxLength(500);
        b.Property(l => l.SourceUrl).HasMaxLength(1000);
        b.Property(l => l.Point).HasColumnType("geography (point, 4326)");
        b.Property(l => l.PhotoPaths).HasColumnType("text[]").HasDefaultValueSql("'{}'::text[]").IsRequired();

        b.HasIndex(l => new { l.OsmType, l.OsmId }).IsUnique();
        b.HasIndex(l => l.Point).HasMethod("gist");
        b.HasIndex(l => l.Name).HasMethod("gin").HasOperators("gin_trgm_ops");
        b.HasIndex(l => l.CategoryCode);
        b.HasIndex(l => l.Status);

        b.HasOne(l => l.Category).WithMany().HasForeignKey(l => l.CategoryCode).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(l => l.District).WithMany().HasForeignKey(l => l.DistrictCode).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_locations_kyiv_bounds", KyivBoundsCheck("point"));
            t.HasCheckConstraint("ck_locations_price_level", "price_level BETWEEN 0 AND 3");
            t.HasCheckConstraint("ck_locations_avg_check", "avg_check_uah IS NULL OR avg_check_uah >= 0");
            t.HasCheckConstraint("ck_locations_visit_minutes", "visit_minutes > 0");
            t.HasCheckConstraint("ck_locations_osm_completeness", "osm_completeness IS NULL OR osm_completeness BETWEEN 0 AND 4");
            t.HasCheckConstraint("ck_locations_atmosphere_confidence",
                "atmosphere_confidence IS NULL OR atmosphere_confidence BETWEEN 0 AND 1");
            // OSM-записи мають osm_type + osm_id, ручні — ні.
            t.HasCheckConstraint("ck_locations_osm_identity",
                "(source = 'Osm' AND osm_type IS NOT NULL AND osm_id IS NOT NULL) " +
                "OR (source = 'Manual' AND osm_type IS NULL AND osm_id IS NULL)");
        });
    }
}

/// <summary>Таблиця <c>location_tags</c>: PK (location_id, tag_code), CASCADE на локацію, RESTRICT на тег.</summary>
public sealed class LocationTagConfiguration : IEntityTypeConfiguration<LocationTag>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<LocationTag> b)
    {
        b.HasKey(t => new { t.LocationId, t.TagCode });
        b.Property(t => t.TagCode).HasMaxLength(32);
        b.HasOne<Location>().WithMany(l => l.Tags).HasForeignKey(t => t.LocationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(t => t.Tag).WithMany().HasForeignKey(t => t.TagCode).OnDelete(DeleteBehavior.Restrict);
        b.ToTable(t => t.HasCheckConstraint("ck_location_tags_confidence", "confidence BETWEEN 0 AND 1"));
    }
}

/// <summary>Таблиця <c>venue_aliases</c>: <c>citext</c>, UNIQUE (location_id, alias), CASCADE на локацію.</summary>
public sealed class VenueAliasConfiguration : IEntityTypeConfiguration<VenueAlias>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<VenueAlias> b)
    {
        b.Property(a => a.Alias).HasColumnType("citext").HasMaxLength(300);
        b.HasIndex(a => new { a.LocationId, a.Alias }).IsUnique();
        b.HasOne<Location>().WithMany(l => l.Aliases).HasForeignKey(a => a.LocationId).OnDelete(DeleteBehavior.Cascade);
    }
}
