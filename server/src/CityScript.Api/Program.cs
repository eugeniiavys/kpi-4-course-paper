using System.Text.Json.Serialization;
using CityScript.Api.Common.Auth;
using CityScript.Api.Common.Cli;
using CityScript.Api.Common.Endpoints;
using CityScript.Api.Common.Errors;
using CityScript.Api.Common.Logging;
using CityScript.Api.Common.RateLimiting;
using CityScript.Api.Features.Ingestion.Shared;
using CityScript.Api.Features.Locations.Shared;
using CityScript.Api.Features.Metrics.Shared;
using CityScript.Api.Features.Scenarios.Shared;
using CityScript.Api.Infrastructure;
using CityScript.Api.Infrastructure.Llm;
using CityScript.Api.Infrastructure.Routing;
using CityScript.Api.Infrastructure.Uploads;
using FluentValidation;
using Microsoft.AspNetCore.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddJsonLogging();
builder.Services.AddApiProblemDetails();
builder.Services.AddDatabase(builder.Configuration);
// Вкладені Request/Response різних зрізів інакше злилися б в одну схему «Response».
builder.Services.AddOpenApi(o => o.CreateSchemaReferenceId = info => info.Type.IsNested && !info.Type.IsGenericType
    ? info.Type.DeclaringType!.Name + info.Type.Name
    : OpenApiOptions.CreateDefaultSchemaReferenceId(info));
builder.Services.AddLlm(builder.Configuration);
builder.Services.AddIngestion(builder.Configuration);
builder.Services.AddWalkingRouting(builder.Configuration);
builder.Services.AddScenarios();
builder.Services.AddLocations();
builder.Services.AddQualityMetrics();
builder.Services.AddApiRateLimiting(builder.Configuration);
builder.Services.AddJwtAuth(builder.Configuration);

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // Інакше OpenAPI описує числа як «number | string», і це протікає в TS-типи клієнта.
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});

builder.Services.AddValidatorsFromAssemblyContaining<Program>(includeInternalTypes: true);
builder.Services.AddFeatureHandlers(typeof(Program).Assembly);

// CORS лише для origin клієнта (spec §7); у Docker клієнт ходить через проксі nginx на тому ж origin.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(corsOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

await app.MigrateDatabaseAsync();

// Довгі операції (імпорт OSM, тегування) — консольні команди, а не HTTP-запити.
if (ConsoleCommands.IsCommand(args))
{
    return await ConsoleCommands.RunAsync(app, args);
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages(); // порожні 4xx/5xx (напр. невідомий маршрут) → ProblemDetails
app.UseRequestLogging();
app.UseUploads();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// OpenAPI-документ: /openapi/v1.json (C-06); з нього генерується TS-клієнт (npm run gen:api).
app.MapOpenApi();
app.MapFeatureEndpoints(typeof(Program).Assembly);

await app.RunAsync();
return 0;

/// <summary>Точка входу; partial — щоб інтеграційні тести могли використати <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
