using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Rag;

namespace AIWealthSimulator.Data;

/// <summary>The knowledge base in memory: the demo-data twin of <see cref="KnowledgeRepository"/>. Vector search is a
/// cosine similarity computed here instead of SQL Server's VECTOR_DISTANCE; the results are the same.</summary>
public sealed partial class DemoDataStore : IKnowledgeRepository
{
    private readonly List<KnowledgeDocument> _kDocs = [];
    private readonly List<KnowledgeDocumentVersion> _kVersions = [];
    private readonly List<KnowledgeChunk> _kChunks = [];
    private readonly List<IngestionRun> _kRuns = [];

    public Task<KnowledgeDocument?> GetDocumentByKeyAsync(string docKey, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_kDocs.FirstOrDefault(d => d.DocKey == docKey) is { } d ? WithCounts(d) : null);
    }

    public Task<List<KnowledgeDocument>> GetDocumentsAsync(CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_kDocs.OrderBy(d => d.Title).Select(WithCounts).ToList());
    }

    private KnowledgeDocument WithCounts(KnowledgeDocument d)
    {
        var v = _kVersions.FirstOrDefault(x => x.VersionId == d.CurrentVersionId);
        return Copy(d, v?.VersionNo ?? 0, v?.ChunkCount ?? 0);
    }

    private static KnowledgeDocument Copy(KnowledgeDocument d, int versionNo, int chunks) => new()
    {
        DocumentId = d.DocumentId, DocKey = d.DocKey, Title = d.Title, SourceType = d.SourceType, Category = d.Category, SourceUrl = d.SourceUrl,
        CurrentVersionId = d.CurrentVersionId, CurrentVersionNo = versionNo, ChunkCount = chunks, IsActive = d.IsActive, CreatedAt = d.CreatedAt, UpdatedAt = d.UpdatedAt,
    };

    public Task<List<KnowledgeDocumentVersion>> GetVersionsAsync(int documentId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_kVersions.Where(v => v.DocumentId == documentId).OrderByDescending(v => v.VersionNo).ToList());
    }

    public Task<List<KnowledgeChunk>> GetChunksAsync(int versionId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_kChunks.Where(c => c.VersionId == versionId).OrderBy(c => c.Ordinal).Select(Joined).ToList());
    }

    public Task<KnowledgeDocumentVersion> AddVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var doc = Upsert(document);
            foreach (var old in _kVersions.Where(v => v.DocumentId == doc.DocumentId && v.Status == IngestionStatuses.Indexed)) old.Status = IngestionStatuses.Superseded;
            foreach (var old in _kChunks.Where(c => c.DocumentId == doc.DocumentId)) old.IsCurrent = false;
            var stored = new KnowledgeDocumentVersion
            {
                VersionId = _kVersions.Count + 1, DocumentId = doc.DocumentId, VersionNo = NextVersionNo(doc.DocumentId), ContentHash = version.ContentHash,
                FileName = version.FileName, SizeBytes = version.SizeBytes, Status = IngestionStatuses.Indexed, ChunkCount = chunks.Count, IngestedAt = version.IngestedAt,
            };
            _kVersions.Add(stored);
            foreach (var c in chunks)
            {
                _kChunks.Add(new KnowledgeChunk
                {
                    ChunkId = _kChunks.Count + 1, DocumentId = doc.DocumentId, VersionId = stored.VersionId, Ordinal = c.Ordinal, Section = c.Section,
                    PageNumber = c.PageNumber, Text = c.Text, ContentHash = c.ContentHash, TokenCount = c.TokenCount, InjectionFlag = c.InjectionFlag,
                    EmbeddingModel = c.Embedding is null ? null : c.EmbeddingModel, Embedding = c.Embedding, IsCurrent = true,
                });
            }
            doc.CurrentVersionId = stored.VersionId;
            doc.IsActive = true;
            return Task.FromResult(stored);
        }
    }

    public Task AddFailedVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var doc = Upsert(document);
            _kVersions.Add(new KnowledgeDocumentVersion
            {
                VersionId = _kVersions.Count + 1, DocumentId = doc.DocumentId, VersionNo = NextVersionNo(doc.DocumentId), ContentHash = version.ContentHash,
                FileName = version.FileName, SizeBytes = version.SizeBytes, Status = IngestionStatuses.Failed, Error = version.Error, IngestedAt = version.IngestedAt,
            });
        }
        return Task.CompletedTask;
    }

    private KnowledgeDocument Upsert(KnowledgeDocument d)
    {
        var existing = _kDocs.FirstOrDefault(x => x.DocKey == d.DocKey);
        if (existing is null)
        {
            existing = new KnowledgeDocument { DocumentId = _kDocs.Count + 1, DocKey = d.DocKey, CreatedAt = d.CreatedAt == default ? DateTime.UtcNow : d.CreatedAt };
            _kDocs.Add(existing);
        }
        else existing.UpdatedAt = DateTime.UtcNow;
        existing.Title = d.Title; existing.SourceType = d.SourceType; existing.Category = d.Category; existing.SourceUrl = d.SourceUrl;
        return existing;
    }

    private int NextVersionNo(int documentId) => _kVersions.Where(v => v.DocumentId == documentId).Select(v => v.VersionNo).DefaultIfEmpty(0).Max() + 1;

    public Task DeactivateAsync(int documentId, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_kDocs.FirstOrDefault(d => d.DocumentId == documentId) is { } d) { d.IsActive = false; d.UpdatedAt = DateTime.UtcNow; }
            foreach (var c in _kChunks.Where(c => c.DocumentId == documentId)) c.IsCurrent = false;
        }
        return Task.CompletedTask;
    }

    private IEnumerable<KnowledgeChunk> CurrentChunks(string? category, int? documentId) =>
        _kChunks.Where(c => c.IsCurrent
            && _kDocs.Any(d => d.DocumentId == c.DocumentId && d.IsActive && (category is null || d.Category == category))
            && (documentId is null || c.DocumentId == documentId));

    public Task<List<KnowledgeChunk>> GetCurrentChunksAsync(string? category = null, int? documentId = null, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(CurrentChunks(category, documentId).OrderBy(c => c.ChunkId).Select(Joined).ToList());
    }

    public Task<List<(KnowledgeChunk Chunk, double Similarity)>> VectorSearchAsync(float[] query, string embeddingModel, int take, string? category = null, int? documentId = null, CancellationToken ct = default)
    {
        lock (_gate)
        {
            return Task.FromResult(CurrentChunks(category, documentId)
                .Where(c => c.Embedding is not null && c.EmbeddingModel == embeddingModel)
                .Select(c => (Chunk: Joined(c), Similarity: VectorMath.Cosine(query, c.Embedding!)))
                .OrderByDescending(x => x.Similarity).ThenBy(x => x.Chunk.ChunkId)
                .Take(take)
                .ToList());
        }
    }

    public Task<List<KnowledgeChunk>> GetChunksMissingEmbeddingAsync(string embeddingModel, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(CurrentChunks(null, null).Where(c => c.Embedding is null || c.EmbeddingModel != embeddingModel).Select(Joined).ToList());
    }

    public Task SetEmbeddingsAsync(string embeddingModel, IReadOnlyList<(long ChunkId, float[] Embedding)> embeddings, CancellationToken ct = default)
    {
        lock (_gate)
        {
            foreach (var (id, vector) in embeddings)
                if (_kChunks.FirstOrDefault(c => c.ChunkId == id) is { } c) { c.Embedding = vector; c.EmbeddingModel = embeddingModel; }
        }
        return Task.CompletedTask;
    }

    private KnowledgeChunk Joined(KnowledgeChunk c)
    {
        var d = _kDocs.First(x => x.DocumentId == c.DocumentId);
        var v = _kVersions.First(x => x.VersionId == c.VersionId);
        return new KnowledgeChunk
        {
            ChunkId = c.ChunkId, DocumentId = c.DocumentId, VersionId = c.VersionId, Ordinal = c.Ordinal, Section = c.Section, PageNumber = c.PageNumber,
            Text = c.Text, ContentHash = c.ContentHash, TokenCount = c.TokenCount, InjectionFlag = c.InjectionFlag, EmbeddingModel = c.EmbeddingModel,
            Embedding = c.Embedding, IsCurrent = c.IsCurrent, DocKey = d.DocKey, DocumentTitle = d.Title, VersionNo = v.VersionNo, SourceUrl = d.SourceUrl, Category = d.Category,
        };
    }

    public Task<int> StartIngestionRunAsync(IngestionRun run, CancellationToken ct = default)
    {
        lock (_gate)
        {
            run.RunId = _kRuns.Count + 1;
            _kRuns.Add(run);
            return Task.FromResult(run.RunId);
        }
    }

    public Task FinishIngestionRunAsync(IngestionRun run, CancellationToken ct = default) => Task.CompletedTask; // the same object is stored

    public Task<List<IngestionRun>> GetIngestionRunsAsync(int take = 20, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_kRuns.OrderByDescending(r => r.RunId).Take(take).ToList());
    }
}
