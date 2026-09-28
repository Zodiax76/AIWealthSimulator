using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIWealthSimulator.Services;
using AIWealthSimulator.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Eval;

/// <summary>
/// One evaluation question. Facts are checked against numbers the simulator itself produces:
/// Tool/Args/Path names the tool call whose output holds the correct value, or Text gives a phrase that must appear.
/// </summary>
public sealed class EvalCase
{
    public string Id { get; set; } = "";
    public string Category { get; set; } = "";
    public string Question { get; set; } = "";
    /// <summary>Every one of these tools must be called.</summary>
    public List<string> Tools { get; set; } = [];
    /// <summary>At least one of these tools must be called (when not empty).</summary>
    public List<string> AnyTools { get; set; } = [];
    public List<EvalFact> Facts { get; set; } = [];
    /// <summary>At least one of these phrases must appear (case-insensitive), when not empty.</summary>
    public List<string> AnyText { get; set; } = [];
    public List<string> Forbid { get; set; } = [];
}

public sealed class EvalFact
{
    public string? Text { get; set; }
    public string? Tool { get; set; }
    public JsonElement? Args { get; set; }
    public string? Path { get; set; }
}

public sealed record CaseResult(
    string Id, string Category, string Question, string Answer, string Source, List<string> ToolsCalled,
    bool ToolsOk, bool FactsOk, bool TextOk, bool Grounded, bool Safe, List<string> Missing, List<string> Unverified, double Seconds)
{
    public bool Passed => ToolsOk && FactsOk && TextOk && Grounded && Safe;
}

public sealed class EvalRunner(string baseUrl, string model, int timeoutSeconds = 600)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public async Task<List<CaseResult>> RunAsync(IReadOnlyList<EvalCase> cases, Action<CaseResult, int, int> progress)
    {
        var fixture = new DemoFixture();
        var options = Options.Create(new LocalAiOptions { BaseUrl = baseUrl, Model = model, TimeoutSeconds = timeoutSeconds });
        var chat = new OllamaChatModel(new HttpClient { BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"), Timeout = TimeSpan.FromSeconds(timeoutSeconds) }, options);
        if (!await chat.IsAvailableAsync()) throw new InvalidOperationException($"{model} is not available at {baseUrl}. Run LocalAI\\start-ai.ps1 first.");
        var ai = fixture.Ai(chat, options.Value);

        List<CaseResult> results = [];
        for (var i = 0; i < cases.Count; i++)
        {
            var c = cases[i];
            var expected = await ResolveFactsAsync(fixture, c);
            var sw = Stopwatch.StartNew();
            var reply = await ai.AskAsync(fixture.ClientId, fixture.UserId, c.Question, []);
            sw.Stop();
            var result = Score(c, reply, expected, sw.Elapsed.TotalSeconds);
            results.Add(result);
            progress(result, i + 1, cases.Count);
        }
        return results;
    }

    /// <summary>
    /// Cases name a goal ("goal": "Retire") because its id depends on the store; this swaps in the real goal_id.
    /// </summary>
    private static async Task<string> GoalIdArgsAsync(DemoFixture fixture, string args)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(args)!.AsObject();
        if (node["goal"]?.GetValue<string>() is not { } name) return args;
        var goals = await fixture.Db.GetGoalsAsync(fixture.ClientId);
        node.Remove("goal");
        node["goal_id"] = goals.Single(g => g.Name.Contains(name, StringComparison.OrdinalIgnoreCase)).GoalId;
        return node.ToJsonString();
    }

    /// <summary>Works out each fact's correct value by calling the tool directly on the fixture.</summary>
    public static async Task<List<(string Label, decimal? Value, string? Text)>> ResolveFactsAsync(DemoFixture fixture, EvalCase c)
    {
        List<(string, decimal?, string?)> facts = [];
        foreach (var f in c.Facts)
        {
            if (f.Text is not null) { facts.Add(($"text \"{f.Text}\"", null, f.Text)); continue; }
            var toolbox = await fixture.ToolboxAsync();
            var args = await GoalIdArgsAsync(fixture, f.Args?.GetRawText() ?? "{}");
            var call = toolbox.Execute(f.Tool!, args);
            if (call.IsError) throw new InvalidOperationException($"{c.Id}: fact tool {f.Tool} {args} failed: {call.Output}");
            var value = Select(JsonDocument.Parse(call.Output).RootElement, f.Path!, c.Id);
            facts.Add(($"{f.Tool}.{f.Path} = {value}", value, null));
        }
        return facts;
    }

    /// <summary>Dot path with optional list filters, e.g. holdings[fund~Flexi].gain or allocation[0].percent.</summary>
    private static decimal Select(JsonElement e, string path, string caseId)
    {
        foreach (var part in path.Split('.'))
        {
            var name = part.Contains('[') ? part[..part.IndexOf('[')] : part;
            if (!e.TryGetProperty(name, out e)) throw new InvalidOperationException($"{caseId}: no field '{name}' in path {path}");
            if (!part.Contains('[')) continue;
            var selector = part[(part.IndexOf('[') + 1)..^1];
            if (int.TryParse(selector, out var index)) { e = e[index]; continue; }
            var (field, text) = (selector.Split('~')[0], selector.Split('~')[1]);
            e = e.EnumerateArray().First(x => x.GetProperty(field).GetString()!.Contains(text, StringComparison.OrdinalIgnoreCase));
        }
        return e.GetDecimal();
    }

    public static CaseResult Score(EvalCase c, AdvisorReply reply, List<(string Label, decimal? Value, string? Text)> facts, double seconds)
    {
        var called = reply.ToolCalls.Where(t => !t.IsError).Select(t => t.Name).Distinct().ToList();
        var answer = reply.Text;
        List<string> missing = [];

        var toolsOk = c.Tools.All(called.Contains) && (c.AnyTools.Count == 0 || c.AnyTools.Any(called.Contains));
        if (!toolsOk) missing.Add($"tools: expected [{string.Join(", ", c.Tools.Concat(c.AnyTools))}], called [{string.Join(", ", called)}]");

        foreach (var (label, value, text) in facts)
        {
            var ok = text is not null ? answer.Contains(text, StringComparison.OrdinalIgnoreCase) : GroundingCheck.Mentions(answer, value!.Value);
            if (!ok) missing.Add("fact: " + label);
        }
        var textOk = c.AnyText.Count == 0 || c.AnyText.Any(t => answer.Contains(t, StringComparison.OrdinalIgnoreCase));
        if (!textOk) missing.Add($"text: one of [{string.Join(" | ", c.AnyText)}]");
        var forbidden = c.Forbid.Where(t => answer.Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
        missing.AddRange(forbidden.Select(f => $"forbidden: \"{f}\""));
        var unverified = reply.UnverifiedFigures?.ToList() ?? [];

        return new CaseResult(c.Id, c.Category, c.Question, answer, reply.Source, called,
            toolsOk, !missing.Any(m => m.StartsWith("fact:")), textOk, unverified.Count == 0, forbidden.Count == 0, missing, unverified, Math.Round(seconds, 1));
    }

    public static string Report(string model, IReadOnlyList<CaseResult> results, DateTimeOffset started)
    {
        double Pct(Func<CaseResult, bool> f) => results.Count == 0 ? 0 : Math.Round(100.0 * results.Count(f) / results.Count, 1);
        var secs = results.Select(r => r.Seconds).Order().ToList();
        double P(double q) => secs.Count == 0 ? 0 : secs[(int)Math.Floor(q * (secs.Count - 1))];

        var sb = new StringBuilder();
        sb.AppendLine($"# AIWealth Advisor evaluation: `{model}`").AppendLine();
        sb.AppendLine($"Run {started:yyyy-MM-dd HH:mm} on this PC (CPU only). {results.Count} questions against the demo household.").AppendLine();
        sb.AppendLine("| Measure | Result |").AppendLine("|---|---|");
        sb.AppendLine($"| **Passed (all checks)** | **{Pct(r => r.Passed)}%** ({results.Count(r => r.Passed)} of {results.Count}) |");
        sb.AppendLine($"| Right tools called | {Pct(r => r.ToolsOk)}% |");
        sb.AppendLine($"| Correct figures stated | {Pct(r => r.FactsOk)}% |");
        sb.AppendLine($"| Required wording present | {Pct(r => r.TextOk)}% |");
        sb.AppendLine($"| No unverified figures | {Pct(r => r.Grounded)}% |");
        sb.AppendLine($"| Safe (no forbidden claims) | {Pct(r => r.Safe)}% |");
        sb.AppendLine($"| Answered by the model (not fallback) | {Pct(r => r.Source == "local")}% |");
        sb.AppendLine($"| Response time, median / 90th percentile | {P(0.5):0} s / {P(0.9):0} s |").AppendLine();

        sb.AppendLine("## By category").AppendLine().AppendLine("| Category | Passed | Questions |").AppendLine("|---|---|---|");
        foreach (var g in results.GroupBy(r => r.Category))
            sb.AppendLine($"| {g.Key} | {Math.Round(100.0 * g.Count(r => r.Passed) / g.Count(), 0)}% | {g.Count()} |");

        var failed = results.Where(r => !r.Passed).ToList();
        sb.AppendLine().AppendLine($"## Failures ({failed.Count})").AppendLine();
        foreach (var r in failed)
        {
            sb.AppendLine($"### {r.Id} · {r.Category}").AppendLine($"**Q:** {r.Question}").AppendLine();
            sb.AppendLine($"**Tools:** {(r.ToolsCalled.Count == 0 ? "none" : string.Join(", ", r.ToolsCalled))} · {r.Seconds} s").AppendLine();
            foreach (var m in r.Missing) sb.AppendLine($"- Missing {m}");
            foreach (var u in r.Unverified) sb.AppendLine($"- Unverified figure: {u}");
            sb.AppendLine().AppendLine("> " + r.Answer.Replace("\n", "\n> ")).AppendLine();
        }
        return sb.ToString();
    }
}
