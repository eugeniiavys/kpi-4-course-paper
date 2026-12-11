using Microsoft.EntityFrameworkCore;

namespace CityScript.Api.Infrastructure;

/// <summary>
/// Реєстрація <see cref="AppDbContext"/> (Npgsql + NetTopologySuite) і застосування міграцій.
/// </summary>
public static class DatabaseSetup
{
    /// <summary>
    /// Підключає БД. Рядок підключення — <c>ConnectionStrings:Default</c>
    /// (у Docker — змінна оточення <c>ConnectionStrings__Default</c>).
    /// </summary>
    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Не задано ConnectionStrings:Default");

        services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(connectionString, npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention());

        return services;
    }

    /// <summary>
    /// Застосовує EF-міграції під час старту (<c>Database:MigrateOnStartup</c>, за замовчуванням увімкнено).
    /// Недоступність БД не зупиняє застосунок: помилка логується, а <c>/api/health</c> покаже <c>down</c>.
    /// </summary>
    public static async Task MigrateDatabaseAsync(this WebApplication app)
    {
        if (!app.Configuration.GetValue("Database:MigrateOnStartup", true))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            app.Logger.LogError(ex, "Не вдалося застосувати міграції БД");
        }
    }
}
