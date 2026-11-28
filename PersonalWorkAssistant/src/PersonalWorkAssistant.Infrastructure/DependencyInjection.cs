using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.Common;
using PersonalWorkAssistant.Application.Health;
using PersonalWorkAssistant.Application.AI.Summaries;
using PersonalWorkAssistant.Infrastructure.AI;
using PersonalWorkAssistant.Infrastructure.Export;
using PersonalWorkAssistant.Infrastructure.Health;
using PersonalWorkAssistant.Infrastructure.Persistence;

namespace PersonalWorkAssistant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        var cs = config.GetConnectionString("Default") ?? "Data Source=App_Data/workassistant.db";
        EnsureSqliteDirectory(cs);

        services.AddDbContext<AppDbContext>(o => o.UseSqlite(cs));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IDatabaseHealthProbe, DatabaseHealthProbe>();

        // Local AI: one runtime instance exposed through several narrow interfaces.
        services.Configure<AiOptions>(config.GetSection(AiOptions.Section));
        services.AddSingleton<AiConfigWriter>();
        services.AddSingleton<FoundryLocalRuntime>();
        services.AddSingleton<IAiRuntimeStatus>(sp => sp.GetRequiredService<FoundryLocalRuntime>());
        services.AddSingleton<ILocalAIService>(sp => sp.GetRequiredService<FoundryLocalRuntime>());
        services.AddSingleton<IEmbeddingService>(sp => sp.GetRequiredService<FoundryLocalRuntime>());
        services.AddSingleton<IAiRuntimeController>(sp => sp.GetRequiredService<FoundryLocalRuntime>());
        services.AddHostedService<AiStartupService>();
        services.AddHostedService<EmbeddingIndexWorker>();
        services.AddSingleton<IPdfExporter, MarkdownPdfExporter>();
        return services;
    }

    /// <summary>Applies pending EF Core migrations; creates the database file if absent.</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider sp, CancellationToken ct = default)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync(ct);
    }

    private static void EnsureSqliteDirectory(string cs)
    {
        var source = new SqliteConnectionStringBuilder(cs).DataSource;
        if (string.IsNullOrEmpty(source) || source == ":memory:" || source.StartsWith("file:")) return;
        var dir = Path.GetDirectoryName(Path.GetFullPath(source));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }
}
