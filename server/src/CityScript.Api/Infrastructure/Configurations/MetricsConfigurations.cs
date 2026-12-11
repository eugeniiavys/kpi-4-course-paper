using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CityScript.Api.Infrastructure.Configurations;

/// <summary>Таблиця <c>metric_snapshots</c> — історія значень показників якості.</summary>
public sealed class MetricSnapshotConfiguration : IEntityTypeConfiguration<MetricSnapshot>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<MetricSnapshot> b)
    {
        b.Property(m => m.MetricCode).HasMaxLength(64);
        b.HasIndex(m => new { m.MetricCode, m.ComputedAt });
        b.HasIndex(m => m.ComputedAt);
        b.ToTable(t => t.HasCheckConstraint("ck_metric_snapshots_sample", "sample_size >= 0"));
    }
}

/// <summary>Таблиця <c>scenario_judgements</c>: оцінка видаляється разом зі сценарієм.</summary>
public sealed class ScenarioJudgementConfiguration : IEntityTypeConfiguration<ScenarioJudgement>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScenarioJudgement> b)
    {
        b.Property(j => j.Model).HasMaxLength(64);
        b.Property(j => j.Reasons).HasColumnType("jsonb");
        b.Property(j => j.Summary).HasMaxLength(2000);
        b.Property(j => j.BatchId).HasMaxLength(128);
        b.HasIndex(j => new { j.ScenarioId, j.CreatedAt });
        b.HasIndex(j => j.CreatedAt);
        b.HasOne<Scenario>().WithMany().HasForeignKey(j => j.ScenarioId).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("ck_scenario_judgements_score", "score BETWEEN 1 AND 5"));
    }
}
