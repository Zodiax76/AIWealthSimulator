using System.Text.Json;
using System.Text.Json.Serialization;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Rag;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Eval;

/// <summary>
/// The fine-tuning dataset for the learning assistant's tutor model (docs/ai-platform/02-STAGE2-DESIGN.md §4).
/// Chunks come from the real ingestion of KnowledgeBase/ (DocumentIngestion + Chunker), so the passages the model is
/// trained on are cut exactly as the ones it is served. The embedder is a stand-in: chunking doesn't depend on vectors.
///
///   --tutor-chunks out.jsonl     every current chunk, for writing questions against
/// </summary>
public static class TutorDataset
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Vectors of zeros: ingestion needs an embedder, the chunk text and metadata don't depend on it.</summary>
    private sealed class NoEmbedder : IEmbedder
    {
        public string ModelName => "none";
        public int Dimensions => 8;
        public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(true);
        public Task<float[]> EmbedQueryAsync(string text, CancellationToken ct = default) => Task.FromResult(new float[8]);
        public Task<List<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct = default) =>
            Task.FromResult(texts.Select(_ => new float[8]).ToList());
    }

    /// <summary>Ingests KnowledgeBase/ in memory and returns its current chunks, in document and reading order.</summary>
    public static async Task<List<KnowledgeChunk>> ChunksAsync(string repoRoot)
    {
        var options = new RagOptions { KnowledgeFolder = "KnowledgeBase" };
        var store = new DemoDataStore();
        var ingestion = new DocumentIngestion(store, new NoEmbedder(), Options.Create(options),
            new HostingEnvironment { ContentRootPath = repoRoot }, TimeProvider.System, NullLogger<DocumentIngestion>.Instance);
        await ingestion.IngestFolderAsync("tutor-dataset");
        return [.. (await store.GetCurrentChunksAsync()).OrderBy(c => c.DocKey, StringComparer.Ordinal).ThenBy(c => c.Ordinal)];
    }

    public static async Task<int> ExportChunksAsync(string repoRoot, string outFile)
    {
        var chunks = await ChunksAsync(repoRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
        await using var w = new StreamWriter(outFile);
        foreach (var c in chunks)
        {
            var source = new RetrievedSource("S1", c, null);
            await w.WriteLineAsync(JsonSerializer.Serialize(new
            {
                c.DocKey, c.DocumentTitle, c.VersionNo, c.Ordinal, c.Section, c.PageNumber, locator = source.Locator,
                words = c.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, c.Text,
            }, Json));
        }
        Console.WriteLine($"{chunks.Count} chunks from {chunks.Select(c => c.DocKey).Distinct().Count()} documents -> {outFile}");
        return 0;
    }
}
