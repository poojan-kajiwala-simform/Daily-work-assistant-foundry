using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PersonalWorkAssistant.Application.AI;
using PersonalWorkAssistant.Application.AI.Retrieval;
using PersonalWorkAssistant.Application.Common;

namespace PersonalWorkAssistant.Infrastructure.AI;

/// <summary>Starts the local AI runtime in the background (so the app is usable immediately) and cleans up old call metadata.</summary>
public class AiStartupService(FoundryLocalRuntime runtime, IOptionsMonitor<AiOptions> options, IServiceScopeFactory scopes,
    ILogger<AiStartupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        await PruneInteractionsAsync(ct);
        if (options.CurrentValue.AutoInitialize) await runtime.InitializeAsync(ct);
    }

    public async Task StopAsync(CancellationToken ct) => await runtime.DisposeAsync();

    private async Task PruneInteractionsAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, options.CurrentValue.InteractionRetentionDays));
            var old = await db.AIInteractions.Where(i => i.CreatedAt < cutoff).ToListAsync(ct);
            if (old.Count > 0) { db.AIInteractions.RemoveRange(old); await db.SaveChangesAsync(ct); }
        }
        catch (Exception ex) { logger.LogDebug(ex, "AI interaction pruning skipped"); }
    }
}

/// <summary>Keeps note/summary embeddings up to date whenever the embedding model is ready.</summary>
public class EmbeddingIndexWorker(IServiceScopeFactory scopes, IEmbeddingService embeddings, ILogger<EmbeddingIndexWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                if (!embeddings.IsAvailable) continue;
                using var scope = scopes.CreateScope();
                var indexer = scope.ServiceProvider.GetRequiredService<IEmbeddingIndexer>();
                var n = await indexer.IndexPendingAsync(10, stoppingToken);
                if (n > 0) logger.LogInformation("Indexed {Count} item(s) for semantic search", n);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Embedding indexing pass failed"); }
        }
    }
}
