using System.Security.Cryptography;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Pipeline;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.Rag;

/// <summary>What one ingestion did to one file.</summary>
public record IngestionItem(string DocKey, string Outcome, int Chunks, string? Error);

public record IngestionReport(IngestionRun Run, IReadOnlyList<IngestionItem> Items);

public interface IDocumentIngestion
{
    /// <summary>Ingests every supported file under the knowledge folder; files that have gone are deactivated.</summary>
    Task<IngestionReport> IngestFolderAsync(string trigger, CancellationToken ct = default);
    /// <summary>Ingests one uploaded file under uploads/&lt;name&gt; (an admin action).</summary>
    Task<IngestionReport> IngestUploadAsync(string fileName, byte[] content, string? category, CancellationToken ct = default);
}

/// <summary>
/// Turns files into searchable chunks: validate, extract, chunk, scan each chunk for injection, embed, store as a new
/// version. A document's identity is its key (its path under the knowledge folder); its SHA-256 decides whether anything
/// changed. Unchanged files are skipped (only chunks missing an embedding are embedded); changed files get a new version
/// whose chunks replace the old ones in search; missing files are deactivated. A file that fails is recorded with its
/// error and doesn't stop the others. If the embedding model is down, chunks are stored without vectors (BM25 still
/// finds them) and the next run embeds them.
/// </summary>
public sealed class DocumentIngestion(IKnowledgeRepository knowledge, IEmbedder embedder, IOptions<RagOptions> options,
    IHostEnvironment environment, TimeProvider clock, ILogger<DocumentIngestion> logger) : IDocumentIngestion
{
    private readonly RagOptions _o = options.Value;
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public string KnowledgeRoot => Path.GetFullPath(Path.Combine(environment.ContentRootPath, _o.KnowledgeFolder));

    public async Task<IngestionReport> IngestFolderAsync(string trigger, CancellationToken ct = default)
    {
        await OneAtATime.WaitAsync(ct);
        try
        {
            var run = new IngestionRun { Trigger = trigger, StartedAt = Now };
            await knowledge.StartIngestionRunAsync(run, ct);
            var items = new List<IngestionItem>();
            var files = Directory.Exists(KnowledgeRoot)
                ? Directory.EnumerateFiles(KnowledgeRoot, "*", SearchOption.AllDirectories)
                    .Where(f => KnowledgeSourceTypes.FromExtension(Path.GetExtension(f)) is not null
                                && !Path.GetFileName(f).Equals("README.md", StringComparison.OrdinalIgnoreCase)
                                // the handbook's HTML is the source of its PDF; ingest the PDF only, so the text isn't there twice
                                && !(f.EndsWith(".html", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.ChangeExtension(f, ".pdf"))))
                    .OrderBy(f => f, StringComparer.Ordinal)
                    .ToList()
                : [];
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                var key = Path.GetRelativePath(KnowledgeRoot, file).Replace('\\', '/');
                keys.Add(key);
                items.Add(await IngestOneAsync(key, Path.GetFileName(file), await File.ReadAllBytesAsync(file, ct), null, run, ct));
            }

            // Files that were indexed before and are gone now stop being searched. Uploads aren't files here, so they stay.
            foreach (var doc in (await knowledge.GetDocumentsAsync(ct)).Where(d => d.IsActive && !d.DocKey.StartsWith("uploads/") && !keys.Contains(d.DocKey)))
            {
                await knowledge.DeactivateAsync(doc.DocumentId, ct);
                run.Removed++;
                items.Add(new IngestionItem(doc.DocKey, "removed", 0, null));
            }

            run.ChunksEmbedded += await EmbedMissingAsync(ct);
            return await FinishAsync(run, items, ct);
        }
        finally { OneAtATime.Release(); }
    }

    public async Task<IngestionReport> IngestUploadAsync(string fileName, byte[] content, string? category, CancellationToken ct = default)
    {
        await OneAtATime.WaitAsync(ct);
        try
        {
            var run = new IngestionRun { Trigger = "upload", StartedAt = Now };
            await knowledge.StartIngestionRunAsync(run, ct);
            var safeName = string.Concat(Path.GetFileName(fileName).Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '-'));
            var item = await IngestOneAsync("uploads/" + safeName, safeName, content, category, run, ct);
            run.ChunksEmbedded += await EmbedMissingAsync(ct);
            return await FinishAsync(run, [item], ct);
        }
        finally { OneAtATime.Release(); }
    }

    private async Task<IngestionItem> IngestOneAsync(string key, string fileName, byte[] content, string? categoryOverride, IngestionRun run, CancellationToken ct)
    {
        run.Seen++;
        var hash = Convert.ToHexStringLower(SHA256.HashData(content));
        var existing = await knowledge.GetDocumentByKeyAsync(key, ct);
        if (existing is { IsActive: true, CurrentVersionId: { } current } && (await knowledge.GetVersionsAsync(existing.DocumentId, ct)).FirstOrDefault(v => v.VersionId == current)?.ContentHash == hash)
        {
            run.Unchanged++;
            return new IngestionItem(key, "unchanged", existing.ChunkCount, null);
        }

        var document = new KnowledgeDocument { DocKey = key, Title = Path.GetFileNameWithoutExtension(fileName), SourceType = KnowledgeSourceTypes.FromExtension(Path.GetExtension(fileName)) ?? "txt", CreatedAt = Now };
        var version = new KnowledgeDocumentVersion { ContentHash = hash, FileName = fileName, SizeBytes = content.Length, IngestedAt = Now };
        try
        {
            var extracted = TextExtractor.Extract(fileName, content);
            document.Title = extracted.Title;
            // A file that declares no category (a PDF from a browser has nowhere to put one) takes its folder's name.
            document.Category = categoryOverride ?? extracted.Category ?? (key.Contains('/') && !key.StartsWith("uploads/") ? key[..key.IndexOf('/')] : null);
            document.SourceUrl = extracted.SourceUrl;
            var drafts = Chunker.Split(extracted.Blocks, new ChunkingOptions(_o.ChunkWords, _o.OverlapWords));
            if (drafts.Count == 0) throw new IngestionException($"{fileName}: no text to index.");

            var chunks = drafts.Select(d => new KnowledgeChunk
            {
                Ordinal = d.Ordinal, Section = d.Section, PageNumber = d.PageNumber, Text = d.Text, ContentHash = d.Hash, TokenCount = d.WordCount,
                InjectionFlag = PromptInjectionDetector.Assess(d.Text).IsAttack,
            }).ToList();

            try
            {
                var vectors = await embedder.EmbedDocumentsAsync([.. chunks.Select(EmbeddingText(extracted.Title))], ct);
                for (var i = 0; i < chunks.Count; i++) { chunks[i].Embedding = vectors[i]; chunks[i].EmbeddingModel = embedder.ModelName; }
                run.ChunksEmbedded += chunks.Count;
            }
            catch (EmbeddingUnavailableException ex)
            {
                logger.LogWarning(ex, "Storing {Key} without embeddings; the next ingestion embeds them", key);
            }

            await knowledge.AddVersionAsync(document, version, chunks, ct);
            if (existing is null) run.Added++; else run.Updated++;
            var flagged = chunks.Count(c => c.InjectionFlag);
            return new IngestionItem(key, existing is null ? "added" : "new version", chunks.Count, flagged > 0 ? $"{flagged} chunk(s) flagged as possible prompt injection" : null);
        }
        catch (IngestionException ex)
        {
            version.Error = ex.Message;
            await knowledge.AddFailedVersionAsync(document, version, ct);
            run.Failed++;
            return new IngestionItem(key, "failed", 0, ex.Message);
        }
    }

    /// <summary>What is embedded for a chunk: the document title and section give the passage its context.</summary>
    public static Func<KnowledgeChunk, string> EmbeddingText(string title) => c => $"{title}. {c.Section}\n{c.Text}";

    private async Task<int> EmbedMissingAsync(CancellationToken ct)
    {
        var missing = await knowledge.GetChunksMissingEmbeddingAsync(embedder.ModelName, ct);
        if (missing.Count == 0) return 0;
        try
        {
            var vectors = await embedder.EmbedDocumentsAsync([.. missing.Select(c => EmbeddingText(c.DocumentTitle)(c))], ct);
            await knowledge.SetEmbeddingsAsync(embedder.ModelName, [.. missing.Select((c, i) => (c.ChunkId, vectors[i]))], ct);
            return missing.Count;
        }
        catch (EmbeddingUnavailableException ex)
        {
            logger.LogWarning(ex, "{Count} chunks still have no embedding", missing.Count);
            return 0;
        }
    }

    private async Task<IngestionReport> FinishAsync(IngestionRun run, List<IngestionItem> items, CancellationToken ct)
    {
        run.FinishedAt = Now;
        run.Detail = System.Text.Json.JsonSerializer.Serialize(items);
        await knowledge.FinishIngestionRunAsync(run, ct);
        logger.LogInformation("Knowledge ingestion ({Trigger}): {Seen} files, {Added} added, {Updated} updated, {Unchanged} unchanged, {Removed} removed, {Failed} failed, {Embedded} chunks embedded",
            run.Trigger, run.Seen, run.Added, run.Updated, run.Unchanged, run.Removed, run.Failed, run.ChunksEmbedded);
        return new IngestionReport(run, items);
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
