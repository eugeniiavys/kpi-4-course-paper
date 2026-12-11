using CityScript.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Infrastructure;

/// <summary>Контекст EF Core для PostgreSQL + PostGIS; імена таблиць і колонок — snake_case.</summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<District> Districts => Set<District>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<AtmosphereTag> AtmosphereTags => Set<AtmosphereTag>();

    public DbSet<Location> Locations => Set<Location>();

    public DbSet<LocationTag> LocationTags => Set<LocationTag>();

    public DbSet<VenueAlias> VenueAliases => Set<VenueAlias>();

    public DbSet<Event> Events => Set<Event>();

    public DbSet<Source> Sources => Set<Source>();

    public DbSet<SourceRun> SourceRuns => Set<SourceRun>();

    public DbSet<RawPost> RawPosts => Set<RawPost>();

    public DbSet<ModerationItem> ModerationItems => Set<ModerationItem>();

    public DbSet<Setting> Settings => Set<Setting>();

    public DbSet<ScenarioRequest> ScenarioRequests => Set<ScenarioRequest>();

    public DbSet<Scenario> Scenarios => Set<Scenario>();

    public DbSet<ScenarioPoint> ScenarioPoints => Set<ScenarioPoint>();

    public DbSet<ScenarioRoute> ScenarioRoutes => Set<ScenarioRoute>();

    public DbSet<ScenarioRating> ScenarioRatings => Set<ScenarioRating>();

    public DbSet<ScenarioJudgement> ScenarioJudgements => Set<ScenarioJudgement>();

    public DbSet<MetricSnapshot> MetricSnapshots => Set<MetricSnapshot>();

    /// <summary>Заповнює <c>created_at</c>/<c>updated_at</c> і зберігає зміни.</summary>
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        TouchTimestamps();
        return base.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Заповнює <c>created_at</c>/<c>updated_at</c> і зберігає зміни.</summary>
    public override int SaveChanges()
    {
        TouchTimestamps();
        return base.SaveChanges();
    }

    /// <summary>Застосовує розширення PostgreSQL, конвенції й конфігурації сутностей.</summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.HasPostgresExtension("citext");
        modelBuilder.HasPostgresExtension("pg_trgm");

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Значення за замовчуванням у БД — щоб Python-скрипти могли вставляти рядки без id і часових міток.
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(IHasTimestamps).IsAssignableFrom(entity.ClrType))
            {
                modelBuilder.Entity(entity.ClrType).Property(nameof(IHasTimestamps.CreatedAt)).HasDefaultValueSql("now()");
                modelBuilder.Entity(entity.ClrType).Property(nameof(IHasTimestamps.UpdatedAt)).HasDefaultValueSql("now()");
            }

            if (typeof(Entity).IsAssignableFrom(entity.ClrType))
            {
                modelBuilder.Entity(entity.ClrType).Property(nameof(Entity.Id)).HasDefaultValueSql("gen_random_uuid()");
            }
        }
    }

    /// <summary>Enum'и зберігаються рядками ("Osm", "Manual"), а не числами.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Interest>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<LocationSource>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<LocationStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<TagSource>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<SerperStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<EventStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<SourceKind>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<SourceRunStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<RunTrigger>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<RawPostStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<ModerationReason>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<ModerationStatus>().HaveConversion<string>().HaveMaxLength(16);
        configurationBuilder.Properties<UserRole>().HaveConversion<string>().HaveMaxLength(16);
    }

    private void TouchTimestamps()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IHasTimestamps>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }
}
