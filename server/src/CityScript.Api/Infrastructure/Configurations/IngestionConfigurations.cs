using CityScript.Api.Domain;
using CityScript.Api.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>sources</c>: налаштування в <c>jsonb</c>, посилання на останній запуск — SET NULL.</summary>
public sealed class SourceConfiguration : IEntityTypeConfiguration<Source>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Source> b)
    {
        b.Property(s => s.Name).HasMaxLength(200);
        b.Property(s => s.Config).HasColumnType("jsonb");
        b.HasOne(s => s.LastRun).WithMany().HasForeignKey(s => s.LastRunId).OnDelete(DeleteBehavior.SetNull);
        b.ToTable(t => t.HasCheckConstraint("ck_sources_interval", "interval_minutes > 0"));
        b.HasData(SeedData.Sources);
    }
}

/// <summary>Таблиця <c>source_runs</c> (A-18): CASCADE на джерело, лічильники ≥ 0.</summary>
public sealed class SourceRunConfiguration : IEntityTypeConfiguration<SourceRun>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SourceRun> b)
    {
        b.Property(r => r.ErrorText).HasMaxLength(4000);
        b.HasOne(r => r.Source).WithMany().HasForeignKey(r => r.SourceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(r => new { r.SourceId, r.CreatedAt });
        b.ToTable(t => t.HasCheckConstraint("ck_source_runs_counters",
            "items_fetched >= 0 AND items_created >= 0 AND items_queued >= 0 AND items_skipped >= 0 AND items_ignored >= 0"));
    }
}

/// <summary>Таблиця <c>raw_posts</c> (S-09): UNIQUE (source_id, external_id) — ідемпотентний збір (NFR-14).</summary>
public sealed class RawPostConfiguration : IEntityTypeConfiguration<RawPost>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<RawPost> b)
    {
        b.Property(p => p.ExternalId).HasMaxLength(200);
        b.Property(p => p.Url).HasMaxLength(1000);
        b.Property(p => p.MediaUrls).HasColumnType("text[]");
        b.Property(p => p.SkipReason).HasMaxLength(32);
        b.Property(p => p.LastError).HasMaxLength(2000);
        b.HasIndex(p => new { p.SourceId, p.ExternalId }).IsUnique();
        b.HasIndex(p => p.ProcessingStatus);
        b.HasOne<Source>().WithMany().HasForeignKey(p => p.SourceId).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("ck_raw_posts_attempts", "attempts >= 0"));
    }
}

/// <summary>Таблиця <c>events</c> (NFR-13, NFR-15).</summary>
public sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Event> b)
    {
        b.Property(e => e.Title).HasMaxLength(500);
        b.Property(e => e.TicketUrl).HasMaxLength(1000);
        b.Property(e => e.ImageUrl).HasMaxLength(1000);
        b.Property(e => e.SourceUrl).HasMaxLength(1000);
        b.Property(e => e.VenueName).HasMaxLength(300);
        b.Property(e => e.Address).HasMaxLength(500);
        b.Property(e => e.Tags).HasColumnType("text[]");
        b.Property(e => e.AtmosphereTags).HasColumnType("text[]");

        b.HasIndex(e => e.StartsAt);
        b.HasOne(e => e.Venue).WithMany().HasForeignKey(e => e.VenueId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Source>().WithMany().HasForeignKey(e => e.SourceId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RawPost>().WithMany().HasForeignKey(e => e.RawPostId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<Event>().WithMany().HasForeignKey(e => e.DuplicateOfId).OnDelete(DeleteBehavior.SetNull);

        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_events_time", "ends_at IS NULL OR ends_at > starts_at");
            t.HasCheckConstraint("ck_events_price_min", "price_min IS NULL OR price_min >= 0");
            t.HasCheckConstraint("ck_events_price_max",
                "price_max IS NULL OR (price_max >= 0 AND (price_min IS NULL OR price_max >= price_min))");
            t.HasCheckConstraint("ck_events_atmosphere_confidence",
                "atmosphere_confidence IS NULL OR atmosphere_confidence BETWEEN 0 AND 1");
        });
    }
}

/// <summary>
/// Таблиця <c>moderation_items</c> (A-19…A-25): CASCADE на джерело й сирий пост, SET NULL на запропоновані
/// майданчик/дублікат, створену подію й модератора (spec §3, NFR-13).
/// </summary>
public sealed class ModerationItemConfiguration : IEntityTypeConfiguration<ModerationItem>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ModerationItem> b)
    {
        b.Property(m => m.Extracted).HasColumnType("jsonb");
        b.HasIndex(m => new { m.Status, m.CreatedAt });
        b.HasOne(m => m.Source).WithMany().HasForeignKey(m => m.SourceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(m => m.RawPost).WithMany().HasForeignKey(m => m.RawPostId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(m => m.SuggestedVenue).WithMany().HasForeignKey(m => m.SuggestedVenueId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(m => m.SuggestedDuplicate).WithMany().HasForeignKey(m => m.SuggestedDuplicateId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<Event>().WithMany().HasForeignKey(m => m.EventId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<User>().WithMany().HasForeignKey(m => m.ResolvedById).OnDelete(DeleteBehavior.SetNull);
        b.ToTable(t => t.HasCheckConstraint("ck_moderation_items_resolved",
            "(status = 'Pending') = (resolved_at IS NULL)"));
    }
}
