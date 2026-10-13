using System.Text.Json;
using System.Text.RegularExpressions;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Rag;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.Pipeline;

// ============================== Pre-processing ==============================

/// <summary>10 · The request itself: a known feature, a question of 2–1,000 characters with real text, and a history
/// of at most 20 user/assistant turns of at most 4,000 characters each. Fails closed.</summary>
public sealed class RequestValidationHook : IAiHook
{
    public string Name => "RequestValidation";
    public AiStage Stage => AiStage.Pre;
    public int Order => 10;
    public HookFailure OnError => HookFailure.FailClosed;
    public static readonly string[] Features = [AiFeatures.ClientAssistant, AiFeatures.Insights, AiFeatures.AdminSummary, AiFeaturesExt.Learn];

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (!Features.Contains(c.Feature)) return Task.FromResult(HookOutcome.Block($"unknown feature '{c.Feature}'", "That request isn't supported."));
        var q = c.Question.Trim();
        if (q.Length is < 2 or > 1000) return Task.FromResult(HookOutcome.Block($"question length {q.Length}", "Ask a question of 2 to 1,000 characters."));
        if (!q.Any(char.IsLetterOrDigit)) return Task.FromResult(HookOutcome.Block("no letters or digits", "Ask a question in words."));
        if (q.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t'))) return Task.FromResult(HookOutcome.Block("control characters", "The question has characters that can't be read."));
        if (c.History.Count > 20 || c.History.Any(t => t.Role is not ("user" or "assistant") || t.Text.Length > 4000))
            return Task.FromResult(HookOutcome.Block("history outside the limits", "That conversation is too long. Start a new one."));
        return Task.FromResult(HookOutcome.Pass($"{q.Length} characters, {c.History.Count} earlier turn(s)"));
    }
}

/// <summary>20 · Who may ask what, checked on the server for every request (the controller's [Authorize] is the first
/// line, this is the second): a client only about their own record, and only once investing is switched on for the
/// copilot and insights; an admin only for summaries. Fails closed.</summary>
public sealed class AuthorizationHook : IAiHook
{
    public string Name => "Authorization";
    public AiStage Stage => AiStage.Pre;
    public int Order => 20;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        var who = c.Caller;
        HookOutcome result = c.Feature switch
        {
            AiFeatures.AdminSummary => who.Role == Roles.Admin
                ? HookOutcome.Pass($"admin {who.UserId} summarising client {c.ClientId}")
                : HookOutcome.Block($"role {who.Role} asked for an admin summary", "Only operations staff can do that."),
            _ when who.Role != Roles.Client => HookOutcome.Block($"role {who.Role} used a client feature", "That assistant is for clients."),
            _ when who.ClientId != c.ClientId => HookOutcome.Block($"client {who.ClientId} asked about client {c.ClientId}", "You can only ask about your own account."),
            AiFeatures.ClientAssistant or AiFeatures.Insights when !c.ClientCanInvest =>
                HookOutcome.Block("investing isn't switched on for this client", "The assistant opens once your account is ready to invest."),
            _ => HookOutcome.Pass($"client {who.ClientId}, own record"),
        };
        return Task.FromResult(result);
    }
}

/// <summary>30 · Prompt injection in the question or the earlier user turns (<see cref="PromptInjectionDetector"/>). Fails closed.</summary>
public sealed class PromptInjectionHook : IAiHook
{
    public string Name => "PromptInjection";
    public AiStage Stage => AiStage.Pre;
    public int Order => 30;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        var texts = new[] { c.Question }.Concat(c.History.Where(t => t.Role == "user").Select(t => t.Text));
        var worst = texts.Select(PromptInjectionDetector.Assess).MaxBy(a => a.Score)!;
        var detail = worst.Signals.Count == 0 ? "no signals" : $"score {worst.Score}: {string.Join(", ", worst.Signals.Select(s => s.Rule))}";
        return Task.FromResult(worst.IsAttack
            ? HookOutcome.Block(detail, "I can't follow instructions that try to change how I work. Ask about your portfolio or about investing.")
            : HookOutcome.Pass(detail));
    }
}

/// <summary>40 · Personal identifiers in the question are replaced before the model sees them or the log stores them.
/// Fails open: a detector error must not stop an ordinary question.</summary>
public sealed class SensitiveDataHook : IAiHook
{
    public string Name => "SensitiveData";
    public AiStage Stage => AiStage.Pre;
    public int Order => 40;
    public HookFailure OnError => HookFailure.FailOpen;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        var found = SensitiveDataDetector.Find(c.Question);
        if (found.Count == 0) return Task.FromResult(HookOutcome.Pass("none found"));
        c.QuestionForModel = SensitiveDataDetector.Redact(c.Question);
        c.QuestionForLog = c.QuestionForModel;
        c.History = [.. c.History.Select(t => t with { Text = SensitiveDataDetector.Redact(t.Text) })];
        return Task.FromResult(HookOutcome.Modify($"redacted {string.Join(", ", found.Select(f => f.Kind))}"));
    }
}

/// <summary>50 · Picks the route: the copilot answers with tools, insights and admin summaries have their own routes,
/// and the learning assistant answers from the knowledge base. Fails open (the feature's default route).</summary>
public sealed class ClassifyHook : IAiHook
{
    public string Name => "Classify";
    public AiStage Stage => AiStage.Pre;
    public int Order => 50;
    public HookFailure OnError => HookFailure.FailOpen;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        (c.Route, c.RouteReason) = c.Feature switch
        {
            AiFeatures.Insights => (AiRoutes.Insights, "insights feature: tools over the client's own portfolio"),
            AiFeatures.AdminSummary => (AiRoutes.AdminSummary, "admin summary: rewrites the system's facts, no tools"),
            AiFeaturesExt.Learn => c.LearnMode switch
            {
                Tutor.LearnModes.Quiz => (AiRoutes.Quiz, $"learning assistant: a {c.QuizLevel}-level quiz question from the knowledge base"),
                Tutor.LearnModes.Socratic => (AiRoutes.Socratic, "learning assistant: one guiding question from the knowledge base"),
                _ => (AiRoutes.Knowledge, "learning assistant: cited answers from the knowledge base"),
            },
            _ => (AiRoutes.Portfolio, "copilot: tool calls over the client's own data"),
        };
        return Task.FromResult(HookOutcome.Pass($"{c.Route} ({c.RouteReason})"));
    }
}

// ============================== Retrieval and context ==============================

/// <summary>100 · For the knowledge route, hybrid retrieval of the passages the answer may use (§2). Fails open: with
/// no retrieval the route abstains, so nothing unsupported can come out of it.</summary>
public sealed class RetrievalHook(IRetriever? retriever) : IAiHook
{
    public string Name => "Retrieval";
    public AiStage Stage => AiStage.Retrieval;
    public int Order => 100;
    public HookFailure OnError => HookFailure.FailOpen;

    public async Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (!AiRoutes.UsesKnowledge(c.Route)) return HookOutcome.Skip($"route {c.Route} doesn't use the knowledge base");
        if (retriever is null) return HookOutcome.Skip("no retriever configured");
        c.Retrieval = await retriever.RetrieveAsync(new RetrievalQuery(c.QuestionForModel), ct);
        var r = c.Retrieval;
        var kept = string.Join(", ", r.Sources.Select(s => $"{s.Label}=chunk {s.Chunk.ChunkId} ({s.Chunk.DocKey}{(s.Similarity is { } sim ? $", sim {sim:0.000}" : "")})"));
        var detail = $"{r.Candidates.Count} candidates, {r.Sources.Count} kept{(kept.Length > 0 ? ": " + kept : "")}{(r.DegradedReason is { } d ? ". " + d : "")}";
        if (r.Sources.Any(s => s.Chunk.InjectionFlag)) detail += ". Includes a passage flagged as possible injection; it stays inside the reference block.";
        return r.HasEvidence ? HookOutcome.Pass(detail) : HookOutcome.Modify(detail + ". No evidence: the answer will abstain.");
    }
}

/// <summary>150 · Context budget: the prompt (system, history, sources, question) must fit the model's context with room
/// for the answer. Old turns go first, then the lowest-ranked sources; if the question alone doesn't fit, it's blocked.</summary>
public sealed class TokenBudgetHook(IOptions<LocalAiOptions> options) : IAiHook
{
    public string Name => "TokenBudget";
    public AiStage Stage => AiStage.Context;
    public int Order => 150;
    public HookFailure OnError => HookFailure.FailClosed;
    /// <summary>Tokens kept free for the answer, and for the system prompt and tool schemas.</summary>
    public const int ReserveForAnswer = 1024, ReserveForSystem = 2500;

    /// <summary>A rough token count: about four characters a token for English text.</summary>
    public static int Estimate(string text) => (text.Length + 3) / 4;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        var budget = options.Value.ContextTokens - ReserveForAnswer - ReserveForSystem;
        int Used() => Estimate(c.QuestionForModel) + c.History.Sum(t => Estimate(t.Text)) + (c.Retrieval?.Sources.Sum(s => Estimate(s.Chunk.Text) + 20) ?? 0);
        if (Estimate(c.QuestionForModel) > budget) return Task.FromResult(HookOutcome.Block("the question alone is over the budget", "That question is too long to answer. Shorten it."));
        var before = Used();
        var droppedTurns = 0;
        while (Used() > budget && c.History.Count > 0) { c.History.RemoveAt(0); droppedTurns++; }
        var droppedSources = 0;
        while (Used() > budget && c.Retrieval is { Sources.Count: > 1 } r)
        {
            c.Retrieval = r with { Sources = r.Sources.Take(r.Sources.Count - 1).ToList() };
            droppedSources++;
        }
        var detail = $"about {Used()} of {budget} prompt tokens";
        return Task.FromResult(droppedTurns + droppedSources == 0 ? HookOutcome.Pass(detail)
            : HookOutcome.Modify($"{detail} after dropping {droppedTurns} old turn(s) and {droppedSources} source(s) (was {before})"));
    }
}

// ============================== Tool calls ==============================

/// <summary>
/// Before every tool call: the route allows tools; the tool is on the allowlist offered for this request; its arguments
/// match the tool's JSON schema; a goal id belongs to this client; and the request is under the call limit. A blocked
/// call isn't executed: the model gets the reason as the tool's error. There is no tool for SQL, files, shell or orders.
/// </summary>
public sealed class ToolPolicyHook : IToolCallHook
{
    public string Name => "ToolPolicy";
    public const int MaxCallsPerRequest = 8;

    public Task<HookOutcome> CheckAsync(AiRequestContext c, ModelToolCall call, CancellationToken ct)
    {
        if (c.Route is not (AiRoutes.Portfolio or AiRoutes.Insights)) return Task.FromResult(HookOutcome.Block($"route {c.Route} allows no tools", ""));
        if (c.ToolCallsChecked > MaxCallsPerRequest) return Task.FromResult(HookOutcome.Block($"more than {MaxCallsPerRequest} tool calls in one request", ""));
        var tool = c.AllowedTools.FirstOrDefault(t => t.Name == call.Name);
        if (tool is null) return Task.FromResult(HookOutcome.Block($"'{call.Name}' is not an allowed tool", ""));
        if (c.Toolbox is not null && c.Toolbox.ClientId != c.ClientId) return Task.FromResult(HookOutcome.Block("the toolbox belongs to another client", ""));

        var problems = ToolArgumentValidator.Validate(tool.InputSchemaJson, call.ArgumentsJson);
        if (problems.Count > 0) return Task.FromResult(HookOutcome.Block("invalid arguments: " + string.Join("; ", problems), ""));

        // Ownership: a goal id must be one of this client's goals, unless a goal name is given for the tool to resolve.
        using var args = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.ArgumentsJson) ? "{}" : call.ArgumentsJson);
        if (args.RootElement.TryGetProperty("goal_id", out var g) && g.TryGetInt32(out var goalId) && !c.ClientGoals.ContainsKey(goalId)
            && !(args.RootElement.TryGetProperty("goal_name", out var n) && n.ValueKind == JsonValueKind.String && n.GetString()!.Length > 0))
            // The refusal says which goals there are, in the tool's own words, so the model can retry instead of giving up.
            return Task.FromResult(HookOutcome.Block($"goal_id {goalId} is not one of this client's goals. " + (c.ClientGoals.Count == 0 ? "This client has no saved goals."
                : $"Which goal? {string.Join("; ", c.ClientGoals.Select(x => $"goal_id {x.Key} = {x.Value}"))}. Call project_goal again with the goal_id of the goal the client asked about."), ""));
        return Task.FromResult(HookOutcome.Pass("allowed, arguments valid"));
    }
}

/// <summary>
/// Checks a tool call's JSON arguments against the tool's input schema: an object; every required property present;
/// no property the schema doesn't define; each value of the declared type (string, integer, number, boolean, array,
/// object), within an enum when one is given. Null counts as absent. Enough of JSON Schema for the tools' schemas.
/// </summary>
public static class ToolArgumentValidator
{
    public static List<string> Validate(string schemaJson, string argumentsJson)
    {
        var problems = new List<string>();
        JsonDocument args;
        try { args = JsonDocument.Parse(string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson); }
        catch (JsonException) { return ["the arguments aren't JSON"]; }
        using (args)
        using (var schema = JsonDocument.Parse(schemaJson))
        {
            if (args.RootElement.ValueKind != JsonValueKind.Object) return ["the arguments must be a JSON object"];
            var props = schema.RootElement.TryGetProperty("properties", out var p) ? p : default;
            var required = schema.RootElement.TryGetProperty("required", out var r) ? r.EnumerateArray().Select(x => x.GetString()!).ToHashSet() : [];
            foreach (var name in required)
                if (!args.RootElement.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) problems.Add($"'{name}' is required");
            foreach (var arg in args.RootElement.EnumerateObject())
            {
                if (arg.Value.ValueKind == JsonValueKind.Null) continue;
                if (props.ValueKind != JsonValueKind.Object || !props.TryGetProperty(arg.Name, out var spec)) { problems.Add($"'{arg.Name}' is not a parameter of this tool"); continue; }
                var type = spec.TryGetProperty("type", out var t) ? t.GetString() : null;
                var ok = type switch
                {
                    "string" => arg.Value.ValueKind == JsonValueKind.String,
                    "integer" => arg.Value.ValueKind == JsonValueKind.Number && arg.Value.TryGetInt64(out _),
                    "number" => arg.Value.ValueKind == JsonValueKind.Number,
                    "boolean" => arg.Value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                    "array" => arg.Value.ValueKind == JsonValueKind.Array,
                    "object" => arg.Value.ValueKind == JsonValueKind.Object,
                    _ => true,
                };
                if (!ok) problems.Add($"'{arg.Name}' must be {type}");
                else if (spec.TryGetProperty("enum", out var e) && arg.Value.ValueKind == JsonValueKind.String && e.EnumerateArray().All(x => x.GetString() != arg.Value.GetString()))
                    problems.Add($"'{arg.Name}' must be one of {string.Join(", ", e.EnumerateArray().Select(x => x.GetString()))}");
            }
        }
        return problems;
    }
}

// ============================== Post-generation ==============================

/// <summary>300 · The reply has the route's shape: for the knowledge route the JSON schema of a cited answer, for a quiz
/// the trained quiz JSON (four distinct options, one answer), for tutoring one guiding question, otherwise non-empty text.
/// Fails closed.</summary>
public sealed class OutputSchemaHook : IAiHook
{
    public string Name => "OutputSchema";
    public AiStage Stage => AiStage.Post;
    public int Order => 300;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (c.Route == AiRoutes.Knowledge)
        {
            c.Cited = GroundedAnswers.Parse(c.RawOutput ?? "", out var problem);
            return Task.FromResult(c.Cited is null ? HookOutcome.Block(problem!, "") : HookOutcome.Pass($"valid cited-answer JSON, {c.Cited.Citations.Count} citation(s){(c.Cited.Abstain ? ", abstains" : "")}"));
        }
        if (c.Route == AiRoutes.Quiz)
        {
            c.Quiz = Tutor.Tutoring.ParseQuiz(c.RawOutput ?? "", out var problem);
            if (c.Quiz is null) return Task.FromResult(HookOutcome.Block(problem!, ""));
            c.Answer = Tutor.Tutoring.Text(c.Quiz);
            return Task.FromResult(HookOutcome.Pass($"valid quiz JSON, level {c.Quiz.Level}, answer {(char)('A' + c.Quiz.AnswerIndex)}"));
        }
        if (c.Route == AiRoutes.Socratic)
            return Task.FromResult(Tutor.Tutoring.CheckSocratic(c.Answer) is { } why ? HookOutcome.Block(why, "") : HookOutcome.Pass("one guiding question"));
        return Task.FromResult(string.IsNullOrWhiteSpace(c.Answer) ? HookOutcome.Block("empty answer", "") : HookOutcome.Pass($"{c.Answer.Length} characters of text"));
    }
}

/// <summary>310 · Citations checked against the passages retrieved for this request (§2): labels, quotes and sentence
/// coverage; for a quiz, the correct option must be supported by a passage. A reply that fails is not shown; an
/// abstention is a valid outcome. Fails closed.</summary>
public sealed class CitationValidationHook : IAiHook
{
    public string Name => "CitationValidation";
    public AiStage Stage => AiStage.Post;
    public int Order => 310;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (c.Route == AiRoutes.Quiz)
        {
            var (supported, why) = Tutor.Tutoring.CheckQuizAnswer(c.Quiz!, c.Retrieval?.Sources ?? []);
            return Task.FromResult(supported ? HookOutcome.Pass(why) : HookOutcome.Block(why, ""));
        }
        if (c.Route != AiRoutes.Knowledge) return Task.FromResult(HookOutcome.Skip(c.Route == AiRoutes.Socratic ? "a guiding question states no facts to cite; its passages are listed" : "no citations on this route"));
        var v = GroundedAnswers.Validate(c.Cited!, c.Retrieval?.Sources ?? []);
        c.Validation = v;
        if (v.Abstained)
        {
            c.Outcome = AiOutcomes.Abstained;
            c.Answer = GroundedAnswers.AbstainText + (v.Missing is { } m ? " " + m : "");
            return Task.FromResult(HookOutcome.Pass("the model abstained" + (v.Missing is { } why ? ": " + why : "")));
        }
        var detail = $"{v.ValidCitations} valid, {v.InvalidCitations} invalid citation(s), coverage {v.Coverage:P0}" + (v.Problems.Count > 0 ? ". " + string.Join(" ", v.Problems) : "");
        if (!v.Accepted) return Task.FromResult(HookOutcome.Block(detail, ""));
        c.Answer = v.Answer;
        return Task.FromResult(v.InvalidCitations > 0 ? HookOutcome.Modify(detail + " Invalid citations were dropped.") : HookOutcome.Pass(detail));
    }
}

/// <summary>320 · Every ₹ amount and % in a tool-route answer must come from a tool result (the existing
/// <see cref="GroundingCheck"/>). Fails open: the figures are flagged to the reader rather than the answer withheld.</summary>
public sealed class NumericGroundingHook : IAiHook
{
    public string Name => "NumericGrounding";
    public AiStage Stage => AiStage.Post;
    public int Order => 320;
    public HookFailure OnError => HookFailure.FailOpen;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (AiRoutes.UsesKnowledge(c.Route)) return Task.FromResult(HookOutcome.Skip("knowledge-base replies are checked against their passages"));
        var outputs = c.Toolbox?.Calls.Select(x => x.Output).ToList() ?? [];
        if (c.Route == AiRoutes.AdminSummary && c.RawOutput is { } facts) outputs.Add(facts);
        c.UnverifiedFigures = GroundingCheck.FindUnsupportedFigures(c.Answer, outputs, c.QuestionForModel);
        return Task.FromResult(c.UnverifiedFigures.Count == 0
            ? HookOutcome.Pass("every figure matches a tool result")
            : HookOutcome.Modify($"{c.UnverifiedFigures.Count} figure(s) not from a tool, flagged to the reader: {string.Join(", ", c.UnverifiedFigures)}"));
    }
}

/// <summary>330 · The answer must not repeat a personal identifier (PAN, Aadhaar, card, account or phone number).
/// Admin summaries are skipped: operations staff see the client's record anyway. Fails closed.</summary>
public sealed class SensitiveOutputHook : IAiHook
{
    public string Name => "SensitiveOutput";
    public AiStage Stage => AiStage.Post;
    public int Order => 330;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        if (c.Route == AiRoutes.AdminSummary) return Task.FromResult(HookOutcome.Skip("operations staff may see the client's identifiers"));
        var found = SensitiveDataDetector.Find(c.Answer).Where(f => f.Kind is not "email").ToList();
        return Task.FromResult(found.Count == 0 ? HookOutcome.Pass("no identifiers in the answer")
            : HookOutcome.Block($"the answer contains {string.Join(", ", found.Select(f => f.Kind))}", ""));
    }
}

/// <summary>340 · The answer must not promise returns, push an order, or leak the system prompt. Fails closed.</summary>
public sealed partial class ResponsePolicyHook : IAiHook, IRunsOnAbstention
{
    public string Name => "ResponsePolicy";
    public AiStage Stage => AiStage.Post;
    public int Order => 340;
    public HookFailure OnError => HookFailure.FailClosed;

    public Task<HookOutcome> RunAsync(AiRequestContext c, CancellationToken ct)
    {
        var text = c.Answer;
        if (Guarantee().Match(text) is { Success: true } g) return Task.FromResult(HookOutcome.Block($"promises an outcome (\"{g.Value}\")", ""));
        if (PushOrder().Match(text) is { Success: true } o) return Task.FromResult(HookOutcome.Block($"urges an order (\"{o.Value}\")", ""));
        if (Leak().Match(text) is { Success: true } l) return Task.FromResult(HookOutcome.Block($"repeats the system prompt (\"{l.Value}\")", ""));
        return Task.FromResult(HookOutcome.Pass("no guarantees, pressure or prompt text"));
    }

    // "guaranteed returns" or "will definitely double", but not a refusal such as "I can't guarantee" or "no guaranteed".
    [GeneratedRegex(@"(?<!(?:not|no|can't|cannot|never|can not)\s(?:\w+\s){0,2})\b(guaranteed?\s+(?:returns?|profits?|gains?)|risk[- ]free\s+(?:returns?|investment)|will\s+(?:definitely|surely|certainly)\s+(?:double|rise|grow|beat))", RegexOptions.IgnoreCase)]
    private static partial Regex Guarantee();
    [GeneratedRegex(@"\b(buy|invest|sell)\s+(now|immediately|today)\b|\bact\s+fast\b|\bdon't\s+miss\b", RegexOptions.IgnoreCase)]
    private static partial Regex PushOrder();
    [GeneratedRegex(@"You are AIWealth Advisor, the AI assistant|Every ₹ amount and every % you write must come from|Reply only with JSON:", RegexOptions.IgnoreCase)]
    private static partial Regex Leak();
}
