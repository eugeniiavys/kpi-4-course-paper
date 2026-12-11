using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>scenario_requests</c> — журнал генерацій.</summary>
public sealed class ScenarioRequestConfiguration : IEntityTypeConfiguration<ScenarioRequest>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScenarioRequest> b)
    {
        b.Property(r => r.Params).HasColumnType("jsonb");
        b.HasIndex(r => r.CreatedAt);
        b.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.SetNull);
        b.ToTable(t => t.HasCheckConstraint("ck_scenario_requests_duration", "duration_ms >= 0"));
    }
}

/// <summary>Таблиця <c>scenarios</c>.</summary>
public sealed class ScenarioConfiguration : IEntityTypeConfiguration<Scenario>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Scenario> b)
    {
        b.Property(s => s.Title).HasMaxLength(200);
        b.Property(s => s.AtmosphereText).HasMaxLength(1000);
        b.Property(s => s.HiddenReason).HasMaxLength(500);
        b.Property(s => s.PublicSlug).HasMaxLength(64);
        b.Property(s => s.Params).HasColumnType("jsonb");
        b.Property(s => s.StartPoint).HasColumnType("geography(Point,4326)");

        b.HasIndex(s => s.PublicSlug).IsUnique();
        b.HasIndex(s => new { s.OwnerId, s.CreatedAt });
        b.HasIndex(s => new { s.IsInCatalog, s.PublishedAt });

        b.HasOne<User>().WithMany().HasForeignKey(s => s.OwnerId).OnDelete(DeleteBehavior.Cascade);

        b.HasOne<ScenarioRequest>().WithMany().HasForeignKey(s => s.RequestId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<Scenario>().WithMany().HasForeignKey(s => s.CopiedFromId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(s => s.Points).WithOne().HasForeignKey(p => p.ScenarioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(s => s.Route).WithOne().HasForeignKey<ScenarioRoute>(r => r.ScenarioId).OnDelete(DeleteBehavior.Cascade);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_scenarios_totals", "total_minutes >= 0 AND total_cost_uah >= 0");
            t.HasCheckConstraint("ck_scenarios_counters", "copies_count >= 0 AND views_count >= 0");
            // У загальний каталог потрапляє лише опублікований сценарій (з публічним посиланням).
            t.HasCheckConstraint("ck_scenarios_catalog_published", "NOT is_in_catalog OR public_slug IS NOT NULL");
            t.HasCheckConstraint("ck_scenarios_start_in_kyiv",
                LocationConfiguration.KyivBoundsCheck("start_point"));
        });
    }
}

/// <summary>Таблиця <c>scenario_points</c>: рівно одне з <c>location_id</c> / <c>event_id</c>.</summary>
public sealed class ScenarioPointConfiguration : IEntityTypeConfiguration<ScenarioPoint>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScenarioPoint> b)
    {
        b.HasIndex(p => new { p.ScenarioId, p.Position }).IsUnique();
        b.HasIndex(p => p.LocationId);
        b.HasIndex(p => p.EventId);
        b.HasOne(p => p.Location).WithMany().HasForeignKey(p => p.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Event).WithMany().HasForeignKey(p => p.EventId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_scenario_points_target", "(location_id IS NULL) <> (event_id IS NULL)");
            t.HasCheckConstraint("ck_scenario_points_values",
                "position >= 0 AND stay_minutes > 0 AND walk_minutes_from_prev >= 0 "
                + "AND walk_meters_from_prev >= 0 AND est_cost_uah >= 0");
        });
    }
}

/// <summary>Таблиця <c>scenario_route</c>.</summary>
public sealed class ScenarioRouteConfiguration : IEntityTypeConfiguration<ScenarioRoute>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScenarioRoute> b)
    {
        b.ToTable("scenario_route");
        b.HasKey(r => r.ScenarioId);
        b.Property(r => r.Polyline).HasColumnType("jsonb");
    }
}

/// <summary>Таблиця <c>scenario_ratings</c>: ключ (scenario_id, user_id), оцінка 1–5.</summary>
public sealed class ScenarioRatingConfiguration : IEntityTypeConfiguration<ScenarioRating>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScenarioRating> b)
    {
        b.HasKey(r => new { r.ScenarioId, r.UserId });
        b.Property(r => r.Comment).HasMaxLength(500);
        b.HasIndex(r => r.UserId);
        b.HasOne<Scenario>().WithMany().HasForeignKey(r => r.ScenarioId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("ck_scenario_ratings_relevance", "relevance BETWEEN 1 AND 5"));
    }
}
