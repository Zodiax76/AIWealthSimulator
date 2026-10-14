using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services;

/// <summary>Settings for AIWealth Advisor, the private local model (see LocalAI/README.md).</summary>
public class LocalAiOptions
{
    public const string Section = "LocalAi";
    public bool Enabled { get; set; } = true;
    /// <summary>AIWealth Advisor's own Ollama instance: port 11535, never another project's.</summary>
    public string BaseUrl { get; set; } = "http://127.0.0.1:11535";
    public string Model { get; set; } = "aiwealth-advisor:7b";
    public int MaxToolRounds { get; set; } = 5;
    public int TimeoutSeconds { get; set; } = 300;
    public double Temperature { get; set; } = 0.2;
    public int ContextTokens { get; set; } = 8192;
    public string KeepAlive { get; set; } = "30m";
    /// <summary>The model for the learning assistant's cited answers (the fine-tuned tutor once it exists). Empty: the
    /// main model. If it isn't installed, the main model answers and the reply says so.</summary>
    public string? TutorModel { get; set; }
    /// <summary>A different model for Socratic tutoring only, when it tutors better than <see cref="TutorModel"/> (the
    /// fine-tuned tutor gave answers away more often than its base). Empty: the tutor model. If it isn't installed, the
    /// tutor model answers and the reply says so.</summary>
    public string? SocraticModel { get; set; }
}

/// <summary>One chat message. Role is system, user, assistant or tool.</summary>
public record ChatMessage(string Role, string Content, IReadOnlyList<ModelToolCall>? ToolCalls = null, string? ToolName = null);

public record ModelToolCall(string Name, string ArgumentsJson);

public record ChatModelReply(string Content, IReadOnlyList<ModelToolCall> ToolCalls, bool Truncated);

/// <summary>Per-request settings: another model on the same Ollama, a JSON schema the reply must follow (Ollama's
/// structured output, "format"), or a different temperature.</summary>
public record ChatRequestOptions(string? Model = null, string? JsonSchema = null, double? Temperature = null);

public interface IChatModel
{
    string ModelName { get; }
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<ChatModelReply> ChatAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AdvisorToolDefinition> tools, CancellationToken ct = default);

    /// <summary>A chat with per-request options. Implementations that can't honour them answer as the plain call does.</summary>
    Task<ChatModelReply> ChatAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AdvisorToolDefinition> tools, ChatRequestOptions options, CancellationToken ct = default) =>
        ChatAsync(messages, tools, ct);

    /// <summary>Whether a given model is installed (for example the fine-tuned tutor). Defaults to the main model's check.</summary>
    Task<bool> IsModelAvailableAsync(string model, CancellationToken ct = default) => model == ModelName ? IsAvailableAsync(ct) : Task.FromResult(false);
}

/// <summary>The local model couldn't be reached, isn't installed, or returned something unusable.</summary>
public class LocalModelUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Talks to AIWealth Advisor through Ollama's /api/chat endpoint (non-streaming, with tools).
/// The HttpClient's base address is the private instance from <see cref="LocalAiOptions.BaseUrl"/>.
/// </summary>
public sealed partial class OllamaChatModel(HttpClient http, IOptions<LocalAiOptions> options) : IChatModel
{
    private readonly LocalAiOptions _o = options.Value;

    public string ModelName => _o.Model;

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => IsModelAvailableAsync(_o.Model, ct);

    public async Task<bool> IsModelAvailableAsync(string model, CancellationToken ct = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            var tags = await http.GetFromJsonAsync<JsonObject>("api/tags", timeout.Token);
            return tags?["models"] is JsonArray models && models.Any(m => (string?)m?["name"] == model);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return false;
        }
    }

    public Task<ChatModelReply> ChatAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AdvisorToolDefinition> tools, CancellationToken ct = default) =>
        ChatAsync(messages, tools, new ChatRequestOptions(), ct);

    public async Task<ChatModelReply> ChatAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AdvisorToolDefinition> tools, ChatRequestOptions options, CancellationToken ct = default)
    {
        var body = new JsonObject
        {
            ["model"] = options.Model ?? _o.Model,
            ["stream"] = false,
            ["keep_alive"] = _o.KeepAlive,
            ["options"] = new JsonObject { ["temperature"] = options.Temperature ?? _o.Temperature, ["num_ctx"] = _o.ContextTokens },
            ["messages"] = new JsonArray([.. messages.Select(ToJson)]),
        };
        if (tools.Count > 0) body["tools"] = new JsonArray([.. tools.Select(ToJson)]);
        // Structured output: Ollama constrains decoding to this JSON schema.
        if (options.JsonSchema is { } schema) body["format"] = JsonNode.Parse(schema);

        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync("api/chat", body, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new LocalModelUnavailableException($"AIWealth Advisor could not be reached at {http.BaseAddress}: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new LocalModelUnavailableException("AIWealth Advisor took too long to answer.", ex);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
                throw new LocalModelUnavailableException($"AIWealth Advisor returned {(int)response.StatusCode}: {Truncate(text, 300)}");

            JsonNode? root;
            try { root = JsonNode.Parse(text); }
            catch (JsonException ex) { throw new LocalModelUnavailableException("AIWealth Advisor returned an unreadable response.", ex); }

            var message = root?["message"];
            var content = (string?)message?["content"] ?? "";
            var calls = (message?["tool_calls"] as JsonArray ?? [])
                .Select(c => c?["function"])
                .Where(f => f?["name"] is not null)
                .Select(f => new ModelToolCall((string)f!["name"]!, ArgumentsJson(f["arguments"])))
                .ToList();

            // Small models sometimes write the tool call as text instead of using the tool-call field.
            if (calls.Count == 0 && TryParseTextToolCall(content, tools) is { } recovered)
            {
                calls.Add(recovered);
                content = "";
            }

            return new ChatModelReply(content, calls, (string?)root?["done_reason"] == "length");
        }
    }

    private static JsonObject ToJson(ChatMessage m)
    {
        var json = new JsonObject { ["role"] = m.Role, ["content"] = m.Content };
        if (m.ToolCalls is { Count: > 0 })
            json["tool_calls"] = new JsonArray([.. m.ToolCalls.Select(c => (JsonNode)new JsonObject
            {
                ["function"] = new JsonObject { ["name"] = c.Name, ["arguments"] = ParseObject(c.ArgumentsJson) },
            })]);
        if (m.ToolName is not null) json["tool_name"] = m.ToolName;
        return json;
    }

    private static JsonObject ToJson(AdvisorToolDefinition t) => new()
    {
        ["type"] = "function",
        ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = JsonNode.Parse(t.InputSchemaJson) },
    };

    private static string ArgumentsJson(JsonNode? args) => args switch
    {
        null => "{}",
        JsonValue v when v.TryGetValue<string>(out var s) => s, // some models send arguments as a JSON string
        _ => args.ToJsonString(),
    };

    private static JsonObject ParseObject(string json)
    {
        try { return JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json) as JsonObject ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Recovers {"name": ..., "arguments"|"parameters": {...}} written in the text, optionally inside
    /// &lt;tool_call&gt; tags or a code fence. Only names of offered tools count.</summary>
    private static ModelToolCall? TryParseTextToolCall(string content, IReadOnlyList<AdvisorToolDefinition> tools)
    {
        var candidate = TextToolCall().Match(content) is { Success: true } m ? m.Groups["json"].Value : content.Trim();
        if (!candidate.StartsWith('{')) return null;
        try
        {
            var node = JsonNode.Parse(candidate) as JsonObject;
            var name = (string?)node?["name"];
            if (name is null || tools.All(t => t.Name != name)) return null;
            return new ModelToolCall(name, ArgumentsJson(node!["arguments"] ?? node["parameters"]));
        }
        catch (JsonException) { return null; }
    }

    [GeneratedRegex(@"(?:<tool_call>|```(?:json)?)\s*(?<json>\{.*\})\s*(?:</tool_call>|```)", RegexOptions.Singleline)]
    private static partial Regex TextToolCall();

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
