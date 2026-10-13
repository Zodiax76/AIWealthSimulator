using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.Rag;

/// <summary>
/// After the app has started, ingests the KnowledgeBase folder in the background (Rag:IngestOnStartup), so a new or
/// edited document is searchable without anyone pressing a button. Unchanged files are skipped by their hash, so a
/// normal start costs a few file reads. It never delays start-up and never stops the site: a failure is logged.
/// </summary>
public sealed class KnowledgeStartupIngestion(IServiceScopeFactory scopes, IOptions<RagOptions> options, ILogger<KnowledgeStartupIngestion> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.IngestOnStartup) return;
        await Task.Yield();
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IDocumentIngestion>().IngestFolderAsync("startup", stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Knowledge base ingestion at start-up failed; retrieval uses what was indexed before");
        }
    }
}
