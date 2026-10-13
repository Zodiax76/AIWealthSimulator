using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace AIWealthSimulator.Services.AiLab;

/// <summary>A model the project's Ollama has installed, and whether it is loaded now.</summary>
public record ServedModel(string Name, long SizeBytes, string? Family, string? ParameterSize, string? Quantization, string? Digest, DateTime? ModifiedAt, bool Loaded, string? Processor);

/// <summary>Reads what the project's own Ollama (LocalAi:BaseUrl, port 11535) has installed (/api/tags) and loaded
/// (/api/ps). Never another Ollama on the PC.</summary>
public sealed class OllamaStatus(HttpClient http)
{
    public async Task<(bool Up, List<ServedModel> Models)> GetAsync(CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var tags = await http.GetFromJsonAsync<JsonObject>("api/tags", timeout.Token);
            var ps = await http.GetFromJsonAsync<JsonObject>("api/ps", timeout.Token);
            var loaded = (ps?["models"] as JsonArray ?? []).ToDictionary(m => (string)m!["name"]!, m => (long?)m!["size_vram"] > 0 ? "GPU" : "CPU");
            var models = (tags?["models"] as JsonArray ?? []).Select(m => new ServedModel(
                (string)m!["name"]!, (long?)m["size"] ?? 0, (string?)m["details"]?["family"], (string?)m["details"]?["parameter_size"],
                (string?)m["details"]?["quantization_level"], ((string?)m["digest"])?[..12], (DateTime?)m["modified_at"],
                loaded.ContainsKey((string)m["name"]!), loaded.GetValueOrDefault((string)m["name"]!))).OrderBy(m => m.Name).ToList();
            return (true, models);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            return (false, []);
        }
    }
}
