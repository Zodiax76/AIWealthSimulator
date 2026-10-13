using System.Diagnostics;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.Rag;

/// <summary>How a query should be searched. Null filters mean the whole current corpus. <paramref name="MinSimilarity"/>
/// overrides the configured relevance floor; <paramref name="ApplyRelevanceFloor"/> = false measures pure ranking
/// (the evaluation's ablation only; the app always applies the floor).</summary>
public record RetrievalQuery(string Text, string? Category = null, int? DocumentId = null, int? TopK = null, RetrievalMode Mode = RetrievalMode.Hybrid,
    double? MinSimilarity = null, bool ApplyRelevanceFloor = true);

/// <summary>Which searches run. The evaluation compares them; the app uses Hybrid with MMR.</summary>
public enum RetrievalMode { Hybrid, VectorOnly, Bm25Only, HybridNoMmr }

/// <summary>One candidate chunk and every score it got, for the trace and the AI Laboratory.</summary>
public record RetrievalCandidate(
    KnowledgeChunk Chunk, double? Similarity, int? VectorRank, double? Bm25, int? Bm25Rank, double Fused, bool Selected, string Reason);

/// <summary>A selected chunk as the model sees it: [S1], [S2] … in the order they are given.</summary>
public record RetrievedSource(string Label, KnowledgeChunk Chunk, double? Similarity)
{
    /// <summary>Where the passage came from, as a citation shows it.</summary>
    public string Locator => string.Join(", ", new[]
    {
        $"{Chunk.DocumentTitle} (v{Chunk.VersionNo})",
        Chunk.Section,
        Chunk.PageNumber is { } p ? $"page {p}" : null,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public record RetrievalResult(
    string Query, RetrievalMode Mode, bool VectorSearchUsed, string? DegradedReason,
    IReadOnlyList<RetrievalCandidate> Candidates, IReadOnlyList<RetrievedSource> Sources, long ElapsedMs)
{
    public bool HasEvidence => Sources.Count > 0;
}

public interface IRetriever
{
    Task<RetrievalResult> RetrieveAsync(RetrievalQuery query, CancellationToken ct = default);
}

/// <summary>
/// Hybrid retrieval over the current chunks:
/// 1. vector search in SQL Server (VECTOR_DISTANCE, cosine) or the demo store;
/// 2. BM25 over the same chunks;
/// 3. reciprocal rank fusion of the two lists: score = Σ 1 / (k + rank);
/// 4. a relevance floor: a chunk is evidence only if its cosine similarity reaches MinSimilarity, or, when vectors are
///    unavailable, if BM25 ranks it in the top three with a meaningful score;
/// 5. maximal marginal relevance, so near-duplicate overlapping windows don't fill the prompt;
/// 6. a character budget for the prompt.
/// If the embedding model is down, it degrades to BM25 alone and says so in the result.
/// </summary>
public sealed class Retriever(IKnowledgeRepository knowledge, IEmbedder embedder, IOptions<RagOptions> options, ILogger<Retriever> logger) : IRetriever
{
    private readonly RagOptions _o = options.Value;
    /// <summary>BM25 score a chunk needs to count as evidence when there is no vector similarity to go by.</summary>
    public const double MinBm25Evidence = 4.0;

    public async Task<RetrievalResult> RetrieveAsync(RetrievalQuery query, CancellationToken ct = default)
    {
        var watch = Stopwatch.StartNew();
        var text = query.Text.Trim();
        var topK = Math.Clamp(query.TopK ?? _o.TopK, 1, 10);
        var corpus = await knowledge.GetCurrentChunksAsync(query.Category, query.DocumentId, ct);
        if (corpus.Count == 0 || text.Length == 0)
            return new RetrievalResult(text, query.Mode, false, corpus.Count == 0 ? "The knowledge base has no indexed documents." : null, [], [], watch.ElapsedMilliseconds);

        // 1. Vector search.
        List<(KnowledgeChunk Chunk, double Similarity)> vector = [];
        string? degraded = null;
        float[]? queryVector = null;
        if (query.Mode != RetrievalMode.Bm25Only)
        {
            try
            {
                queryVector = await embedder.EmbedQueryAsync(text, ct);
                vector = await knowledge.VectorSearchAsync(queryVector, embedder.ModelName, _o.CandidatePool, query.Category, query.DocumentId, ct);
            }
            catch (EmbeddingUnavailableException ex)
            {
                logger.LogWarning(ex, "Embeddings unavailable; retrieval falls back to BM25");
                degraded = "The embedding model isn't available, so only keyword (BM25) search was used.";
            }
        }

        // 2. BM25.
        List<(long Id, double Score)> lexical = [];
        if (query.Mode != RetrievalMode.VectorOnly)
            lexical = new Bm25Index(corpus.Select(c => (c.ChunkId, $"{c.DocumentTitle} {c.Section} {c.Text}"))).Search(text, _o.CandidatePool);

        // 3. Fusion.
        var byId = corpus.ToDictionary(c => c.ChunkId);
        var vecRank = vector.Select((v, i) => (v.Chunk.ChunkId, Rank: i + 1, v.Similarity)).ToDictionary(x => x.ChunkId);
        var bmRank = lexical.Select((b, i) => (b.Id, Rank: i + 1, b.Score)).ToDictionary(x => x.Id);
        var ids = vecRank.Keys.Union(bmRank.Keys).Where(byId.ContainsKey).ToList();
        var scored = ids.Select(id =>
        {
            var v = vecRank.TryGetValue(id, out var vr) ? vr : default;
            var b = bmRank.TryGetValue(id, out var br) ? br : default;
            var fused = (v.Rank > 0 ? 1.0 / (_o.RrfK + v.Rank) : 0) + (b.Rank > 0 ? 1.0 / (_o.RrfK + b.Rank) : 0);
            return (Chunk: byId[id], Sim: v.Rank > 0 ? v.Similarity : (double?)null, VRank: v.Rank > 0 ? v.Rank : (int?)null,
                    Bm: b.Rank > 0 ? b.Score : (double?)null, BRank: b.Rank > 0 ? b.Rank : (int?)null, Fused: fused);
        }).OrderByDescending(x => x.Fused).ThenBy(x => x.Chunk.ChunkId).ToList();

        // 4. Relevance floor.
        var vectorsUsed = vector.Count > 0;
        var floor = query.MinSimilarity ?? _o.MinSimilarity;
        bool IsEvidence((KnowledgeChunk Chunk, double? Sim, int? VRank, double? Bm, int? BRank, double Fused) x) =>
            !query.ApplyRelevanceFloor
            || (x.Sim is { } s ? s >= floor : !vectorsUsed && x.BRank is <= 3 && x.Bm >= MinBm25Evidence);
        var evidence = scored.Where(IsEvidence).ToList();

        // 5. MMR (skipped in HybridNoMmr for the evaluation's ablation) and 6. the character budget.
        var selected = new List<KnowledgeChunk>();
        var reasons = new Dictionary<long, string>();
        var pool = new List<(KnowledgeChunk Chunk, double? Sim, int? VRank, double? Bm, int? BRank, double Fused)>(evidence);
        var maxFused = evidence.Count > 0 ? evidence.Max(e => e.Fused) : 1;
        var chars = 0;
        while (pool.Count > 0 && selected.Count < topK)
        {
            var next = query.Mode is RetrievalMode.HybridNoMmr || queryVector is null || selected.Count == 0
                ? pool[0]
                : pool.MaxBy(p => _o.MmrLambda * (p.Fused / maxFused)
                                  - (1 - _o.MmrLambda) * selected.Max(s => Similarity(p.Chunk, s)));
            pool.Remove(next);
            if (selected.Any(s => s.ContentHash == next.Chunk.ContentHash)) { reasons[next.Chunk.ChunkId] = "duplicate text"; continue; }
            if (chars + next.Chunk.Text.Length > _o.MaxContextChars && selected.Count > 0) { reasons[next.Chunk.ChunkId] = "over the prompt budget"; continue; }
            selected.Add(next.Chunk);
            chars += next.Chunk.Text.Length;
            reasons[next.Chunk.ChunkId] = $"selected as S{selected.Count}";
        }

        var candidates = scored.Select(x => new RetrievalCandidate(x.Chunk, x.Sim, x.VRank, x.Bm, x.BRank, Math.Round(x.Fused, 5),
            selected.Contains(x.Chunk),
            reasons.GetValueOrDefault(x.Chunk.ChunkId) ?? (IsEvidence(x) ? $"not in the top {topK} after diversity" : vectorsUsed ? $"similarity below {floor}" : "BM25 score too low"))).ToList();
        var sources = selected.Select((c, i) => new RetrievedSource($"S{i + 1}", c, vecRank.TryGetValue(c.ChunkId, out var vr) ? vr.Similarity : null)).ToList();
        return new RetrievalResult(text, query.Mode, vectorsUsed, degraded, candidates, sources, watch.ElapsedMilliseconds);
    }

    /// <summary>Similarity between two chunks for MMR: cosine of their embeddings, or word overlap when one has none.</summary>
    private static double Similarity(KnowledgeChunk a, KnowledgeChunk b)
    {
        if (a.Embedding is { } ea && b.Embedding is { } eb && ea.Length == eb.Length) return VectorMath.Cosine(ea, eb);
        var wa = Bm25Index.Tokenize(a.Text).ToHashSet();
        var wb = Bm25Index.Tokenize(b.Text).ToHashSet();
        return wa.Count + wb.Count == 0 ? 0 : 2.0 * wa.Intersect(wb).Count() / (wa.Count + wb.Count);
    }
}
