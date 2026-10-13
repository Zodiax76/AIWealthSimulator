using System.Diagnostics;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Rag;

namespace AIWealthSimulator.Services.Pipeline;

/// <summary>The stages of an AI request, in the order they run.</summary>
public enum AiStage { Pre, Retrieval, Context, Generation, Tool, Post, Fallback }

/// <summary>What a hook does when it throws: block the request (anything that guards access) or record and go on.</summary>
public enum HookFailure { FailClosed, FailOpen }

public enum HookResultKind { Passed, Modified, Blocked, Skipped }

/// <summary>A hook's verdict. <see cref="UserMessage"/> is what the person sees when the request is blocked.</summary>
public record HookOutcome(HookResultKind Kind, string Detail, string? UserMessage = null)
{
    public static HookOutcome Pass(string detail = "ok") => new(HookResultKind.Passed, detail);
    public static HookOutcome Modify(string detail) => new(HookResultKind.Modified, detail);
    public static HookOutcome Skip(string reason) => new(HookResultKind.Skipped, reason);
    public static HookOutcome Block(string detail, string userMessage) => new(HookResultKind.Blocked, detail, userMessage);
}

/// <summary>
/// One step of the AI request lifecycle. A hook reads and may change the <see cref="AiRequestContext"/>; it has a stage
/// and an order (hooks run by stage, then order), and says what happens if it throws.
/// </summary>
public interface IAiHook
{
    string Name { get; }
    AiStage Stage { get; }
    int Order { get; }
    HookFailure OnError { get; }
    Task<HookOutcome> RunAsync(AiRequestContext context, CancellationToken ct);
}

/// <summary>A check run before every tool call the model asks for. A block stops that call: the model gets the reason
/// as the tool's error, and nothing is executed.</summary>
public interface IToolCallHook
{
    string Name { get; }
    Task<HookOutcome> CheckAsync(AiRequestContext context, ModelToolCall call, CancellationToken ct);
}

/// <summary>Who is asking. Built from the signed-in user's claims by the controller; never from the request body.</summary>
public record AiCaller(int UserId, string Role, int? ClientId);

public static class AiFeaturesExt
{
    /// <summary>The client learning assistant: cited answers, quiz questions and Socratic tutoring from the knowledge base.</summary>
    public const string Learn = "Learn";
}

public static class AiRoutes
{
    public const string Portfolio = "portfolio", Insights = "insights", AdminSummary = "admin-summary", Knowledge = "knowledge",
        Quiz = "quiz", Socratic = "socratic";

    /// <summary>The learning assistant's routes, which work only from passages retrieved from the knowledge base.</summary>
    public static bool UsesKnowledge(string? route) => route is Knowledge or Quiz or Socratic;
}

/// <summary>Everything about one AI request as it moves through the pipeline. Hooks read and write it; the trace records it.</summary>
public sealed class AiRequestContext
{
    public Guid TraceId { get; } = Guid.NewGuid();
    public required string Feature { get; init; }
    public required AiCaller Caller { get; init; }
    /// <summary>The client the request is about (the copilot's own client, or the client an admin is summarising).</summary>
    public int ClientId { get; init; }
    public bool ClientCanInvest { get; init; }
    public required string Question { get; init; }
    public List<ChatTurn> History { get; set; } = [];
    /// <summary>The learning assistant's mode (<see cref="Tutor.LearnModes"/>) and, for a quiz, the Bloom's level asked for.</summary>
    public string LearnMode { get; init; } = Tutor.LearnModes.Ask;
    public string QuizLevel { get; init; } = "understand";

    /// <summary>The question as the model gets it (identifiers redacted) and as it is stored.</summary>
    public string QuestionForModel { get; set; } = "";
    public string QuestionForLog { get; set; } = "";
    public string? Route { get; set; }
    public string? RouteReason { get; set; }

    public RetrievalResult? Retrieval { get; set; }
    public IReadOnlyList<AdvisorToolDefinition> AllowedTools { get; set; } = [];
    public AdvisorToolbox? Toolbox { get; set; }
    public int ToolCallsChecked { get; set; }
    /// <summary>This client's goals (id → name), for the tool policy's ownership check and its message to the model.</summary>
    public Dictionary<int, string> ClientGoals { get; set; } = [];

    /// <summary>What generation produced: the model's raw text (JSON for cited answers), its source and model.</summary>
    public string? RawOutput { get; set; }
    public string Source { get; set; } = "local";      // local, rules, extractive
    public string? ModelName { get; set; }
    public CitedReply? Cited { get; set; }
    public CitationValidation? Validation { get; set; }
    public Tutor.QuizItem? Quiz { get; set; }
    public List<string> UnverifiedFigures { get; set; } = [];

    /// <summary>The text the person will see. Set by generation, changed by post hooks or the fallback.</summary>
    public string Answer { get; set; } = "";
    public string Outcome { get; set; } = AiOutcomes.Answered;
    public string? BlockedBy { get; set; }
    public string? BlockedReason { get; set; }
    public List<string> Notes { get; } = [];
    public List<AiTraceStage> Stages { get; } = [];

    internal void Record(AiStage stage, string hook, HookResultKind outcome, long ms, string? detail) =>
        Stages.Add(new AiTraceStage
        {
            Ordinal = Stages.Count + 1, Stage = stage.ToString(), HookName = hook,
            Outcome = outcome switch { HookResultKind.Passed => "Passed", HookResultKind.Modified => "Modified", HookResultKind.Blocked => "Blocked", _ => "Skipped" },
            DurationMs = (int)Math.Min(int.MaxValue, ms), Detail = detail,
        });
}

public interface IAiPipeline
{
    /// <summary>Runs a request: pre-processing, retrieval and context hooks, then <paramref name="generate"/>, then the
    /// post-generation hooks; if one blocks, <paramref name="fallback"/> writes a safe answer. The trace is stored.</summary>
    Task<AiRequestContext> RunAsync(AiRequestContext context, Func<AiRequestContext, CancellationToken, Task> generate,
        Func<AiRequestContext, CancellationToken, Task> fallback, CancellationToken ct = default);

    /// <summary>Checks one tool call against the tool hooks, recording the result. True when the call may run.</summary>
    Task<(bool Allowed, string Reason)> CheckToolAsync(AiRequestContext context, ModelToolCall call, CancellationToken ct = default);
}

/// <summary>
/// The AI request lifecycle (docs/ai-platform/02-STAGE2-DESIGN.md §3):
/// request → validation → pre-processing guardrails → retrieval → context → generation (with a check before each tool
/// call) → post-generation validation → answer, or a safe fallback. Every hook's outcome, timing and detail becomes a
/// stage of the request's trace, which is stored for the AI Laboratory. The pipeline stops at the first blocking hook.
/// </summary>
public sealed class AiPipeline(IEnumerable<IAiHook> hooks, IEnumerable<IToolCallHook> toolHooks, IAiTraceRepository? traces,
    TimeProvider clock, ILogger<AiPipeline> logger) : IAiPipeline
{
    private readonly List<IAiHook> _hooks = [.. hooks.OrderBy(h => h.Stage).ThenBy(h => h.Order)];
    private readonly List<IToolCallHook> _toolHooks = [.. toolHooks];

    public IReadOnlyList<IAiHook> Hooks => _hooks;

    public async Task<AiRequestContext> RunAsync(AiRequestContext context, Func<AiRequestContext, CancellationToken, Task> generate,
        Func<AiRequestContext, CancellationToken, Task> fallback, CancellationToken ct = default)
    {
        var total = Stopwatch.StartNew();
        if (context.QuestionForModel.Length == 0) context.QuestionForModel = context.Question;
        if (context.QuestionForLog.Length == 0) context.QuestionForLog = context.Question;
        try
        {
            // Pre-processing, retrieval and context: a block here ends the request with the hook's message.
            foreach (var hook in _hooks.Where(h => h.Stage < AiStage.Generation))
            {
                var outcome = await RunHookAsync(hook, context, ct);
                if (outcome.Kind == HookResultKind.Blocked)
                {
                    context.Outcome = AiOutcomes.Blocked;
                    context.BlockedBy = hook.Name;
                    context.BlockedReason = outcome.Detail;
                    context.Answer = outcome.UserMessage ?? "That request can't be answered.";
                    context.Source = "pipeline";
                    return context;
                }
            }

            // Generation (the model, or the rule-based mode), timed as its own stage.
            var g = Stopwatch.StartNew();
            await generate(context, ct);
            context.Record(AiStage.Generation, "Generate", HookResultKind.Passed, g.ElapsedMilliseconds,
                $"source {context.Source}{(context.ModelName is { } m ? $", model {m}" : "")}, {context.Toolbox?.Calls.Count ?? 0} tool call(s)");

            // Post-generation: the first block sends the request to the fallback.
            foreach (var hook in _hooks.Where(h => h.Stage == AiStage.Post))
            {
                if (context.Outcome == AiOutcomes.Abstained && hook is not IRunsOnAbstention) { context.Record(hook.Stage, hook.Name, HookResultKind.Skipped, 0, "the answer is an abstention"); continue; }
                var outcome = await RunHookAsync(hook, context, ct);
                if (outcome.Kind == HookResultKind.Blocked)
                {
                    context.BlockedBy = hook.Name;
                    context.BlockedReason = outcome.Detail;
                    var f = Stopwatch.StartNew();
                    await fallback(context, ct);
                    if (context.Outcome == AiOutcomes.Answered) context.Outcome = AiOutcomes.Fallback;
                    context.Record(AiStage.Fallback, "Fallback", HookResultKind.Modified, f.ElapsedMilliseconds, $"{hook.Name} blocked the answer: {outcome.Detail}");
                    break;
                }
            }
            return context;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "AI pipeline error ({Feature})", context.Feature);
            context.Outcome = AiOutcomes.Error;
            context.Answer = "Something went wrong while answering. Try again.";
            context.Record(AiStage.Fallback, "Error", HookResultKind.Blocked, 0, ex.GetType().Name);
            return context;
        }
        finally
        {
            await SaveAsync(context, (int)total.ElapsedMilliseconds);
        }
    }

    private async Task<HookOutcome> RunHookAsync(IAiHook hook, AiRequestContext context, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        HookOutcome outcome;
        try
        {
            outcome = await hook.RunAsync(context, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "AI hook {Hook} failed", hook.Name);
            outcome = hook.OnError == HookFailure.FailClosed
                ? HookOutcome.Block($"the hook failed ({ex.GetType().Name}), so the request was stopped", "The request couldn't be checked, so it wasn't answered. Try again.")
                : HookOutcome.Skip($"the hook failed ({ex.GetType().Name}) and was skipped");
        }
        context.Record(hook.Stage, hook.Name, outcome.Kind, watch.ElapsedMilliseconds, outcome.Detail);
        return outcome;
    }

    public async Task<(bool Allowed, string Reason)> CheckToolAsync(AiRequestContext context, ModelToolCall call, CancellationToken ct = default)
    {
        context.ToolCallsChecked++;
        foreach (var hook in _toolHooks)
        {
            var watch = Stopwatch.StartNew();
            HookOutcome outcome;
            try { outcome = await hook.CheckAsync(context, call, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                outcome = HookOutcome.Block($"the tool check failed ({ex.GetType().Name})", "");   // a guard that fails closes
            }
            context.Record(AiStage.Tool, hook.Name, outcome.Kind, watch.ElapsedMilliseconds, $"{call.Name}: {outcome.Detail}");
            if (outcome.Kind == HookResultKind.Blocked) return (false, outcome.Detail);
        }
        return (true, "allowed");
    }

    private async Task SaveAsync(AiRequestContext c, int ms)
    {
        if (traces is null) return;
        try
        {
            await traces.AddAsync(new AiTrace
            {
                TraceId = c.TraceId, UserId = c.Caller.UserId, ClientId = c.ClientId == 0 ? null : c.ClientId, Feature = c.Feature, Route = c.Route,
                Outcome = c.Outcome, ModelName = c.ModelName, Question = c.QuestionForLog, Answer = c.Answer, DurationMs = ms,
                CreatedAt = clock.GetUtcNow().UtcDateTime, Stages = c.Stages,
            });
        }
        catch (Exception ex)
        {
            // The answer matters more than its trace; a failed write is logged, not shown.
            logger.LogWarning(ex, "Could not store the AI trace");
        }
    }
}

/// <summary>Marks a post-generation hook that also checks abstentions (most skip them: there is nothing to check).</summary>
public interface IRunsOnAbstention;

/// <summary>The standard hooks in their order, for DI and for code that builds an AIService by hand.</summary>
public static class AiPipelineDefaults
{
    public static IEnumerable<IAiHook> Hooks(IRetriever? retriever, Microsoft.Extensions.Options.IOptions<LocalAiOptions> options) =>
    [
        new RequestValidationHook(), new AuthorizationHook(), new PromptInjectionHook(), new SensitiveDataHook(), new ClassifyHook(),
        new RetrievalHook(retriever), new TokenBudgetHook(options),
        new OutputSchemaHook(), new CitationValidationHook(), new NumericGroundingHook(), new SensitiveOutputHook(), new ResponsePolicyHook(),
    ];

    public static AiPipeline Create(IRetriever? retriever, IAiTraceRepository? traces, Microsoft.Extensions.Options.IOptions<LocalAiOptions> options, TimeProvider clock) =>
        new(Hooks(retriever, options), [new ToolPolicyHook()], traces, clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<AiPipeline>.Instance);
}
