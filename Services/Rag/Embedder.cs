using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.Rag;

/// <summary>Retrieval and ingestion settings (section "Rag" in appsettings.json).</summary>
public class RagOptions
{
    public const string Section = "Rag";
    /// <summary>Embedding model on the project's own Ollama (port 11535). Chosen by measurement: docs/ai-platform/02-STAGE2-DESIGN.md §7.</summary>
    public string EmbeddingModel { get; set; } = "nomic-embed-text";
    /// <summary>Must match the model and the VECTOR(n) column in 06_AiPlatform.sql.</summary>
    public int Dimensions { get; set; } = 768;
    /// <summary>nomic-embed-text is trained with these task prefixes; other models use none.</summary>
    public string QueryPrefix { get; set; } = "search_query: ";
    public string DocumentPrefix { get; set; } = "search_document: ";
    public string KnowledgeFolder { get; set; } = "KnowledgeBase";
    public bool IngestOnStartup { get; set; } = true;
    public int ChunkWords { get; set; } = 220;
    public int OverlapWords { get; set; } = 40;
    /// <summary>Candidates taken from each of the vector and BM25 searches before fusion.</summary>
    public int CandidatePool { get; set; } = 20;
    /// <summary>Chunks placed in the prompt.</summary>
    public int TopK { get; set; } = 4;
    /// <summary>Cosine similarity below which a vector hit is not evidence. 0.65 was chosen on the RAG dev split
    /// (docs/ai-eval/rag-retrieval.md); 0.55 let every unanswerable test question through.</summary>
    public double MinSimilarity { get; set; } = 0.65;
    /// <summary>Reciprocal rank fusion constant (the usual 60).</summary>
    public int RrfK { get; set; } = 60;
    /// <summary>Maximal marginal relevance trade-off: 1 = relevance only, 0 = diversity only.</summary>
    public double MmrLambda { get; set; } = 0.7;
    /// <summary>Characters of source text allowed in one prompt.</summary>
    public int MaxContextChars { get; set; } = 6000;
}

public interface IEmbedder
{
    string ModelName { get; }
    int Dimensions { get; }
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<float[]> EmbedQueryAsync(string text, CancellationToken ct = default);
    Task<List<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}

/// <summary>The embedding model isn't running or answered with something unusable. Retrieval falls back to BM25.</summary>
public class EmbeddingUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Embeddings from the project's Ollama (/api/embed). Vectors are L2-normalised so a dot product is the cosine.</summary>
public sealed class OllamaEmbedder(HttpClient http, IOptions<RagOptions> options) : IEmbedder
{
    private readonly RagOptions _o = options.Value;
    private const int Batch = 16;

    public string ModelName => _o.EmbeddingModel;
    public int Dimensions => _o.Dimensions;

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var tags = await http.GetFromJsonAsync<JsonObject>("api/tags", timeout.Token);
            return tags?["models"] is JsonArray models && models.Any(m => ((string?)m?["name"])?.Split(':')[0] == _o.EmbeddingModel.Split(':')[0]);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or NotSupportedException)
        {
            return false;
        }
    }

    public async Task<float[]> EmbedQueryAsync(string text, CancellationToken ct = default) =>
        (await EmbedAsync([_o.QueryPrefix + text], ct))[0];

    public async Task<List<float[]>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        var all = new List<float[]>(texts.Count);
        for (var i = 0; i < texts.Count; i += Batch)
            all.AddRange(await EmbedAsync([.. texts.Skip(i).Take(Batch).Select(t => _o.DocumentPrefix + t)], ct));
        return all;
    }

    private async Task<List<float[]>> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("api/embed", new { model = _o.EmbeddingModel, input = inputs, keep_alive = "30m" }, ct);
        }
        catch (HttpRequestException ex) { throw new EmbeddingUnavailableException($"The embedding model could not be reached: {ex.Message}", ex); }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) { throw new EmbeddingUnavailableException("The embedding model took too long.", ex); }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode) throw new EmbeddingUnavailableException($"The embedding model returned {(int)response.StatusCode}.");
            var vectors = (JsonNode.Parse(body)?["embeddings"] as JsonArray)?.Select(v => (v as JsonArray)!.Select(x => (float)x!).ToArray()).ToList();
            if (vectors is null || vectors.Count != inputs.Count || vectors.Any(v => v.Length != _o.Dimensions))
                throw new EmbeddingUnavailableException($"The embedding model returned the wrong number or size of vectors (expected {_o.Dimensions} dimensions).");
            return [.. vectors.Select(VectorMath.Normalise)];
        }
    }
}

public static class VectorMath
{
    public static float[] Normalise(float[] v)
    {
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        return norm == 0 ? v : [.. v.Select(x => x / norm)];
    }

    /// <summary>Cosine similarity of two vectors (normalised or not).</summary>
    public static double Cosine(float[] a, float[] b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return na == 0 || nb == 0 ? 0 : dot / Math.Sqrt(na * nb);
    }

    /// <summary>The vector as SQL Server's VECTOR literal: a JSON array of floats.</summary>
    public static string ToSqlLiteral(float[] v) => "[" + string.Join(',', v.Select(x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture))) + "]";
}
