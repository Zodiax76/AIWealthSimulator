using System.Text.Json;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services;

/// <summary>Bounds the chat history the browser sends before any of it reaches the model.</summary>
public static class ChatHistory
{
    public const int MaxTurns = 12, MaxTurnChars = 4_000, MaxTotalChars = 16_000;

    public static List<ChatTurn> Sanitize(IEnumerable<ChatTurn>? turns)
    {
        var kept = (turns ?? [])
            .Where(t => t.Role is "user" or "assistant" && !string.IsNullOrWhiteSpace(t.Text))
            .Select(t => t with { Text = t.Text.Length > MaxTurnChars ? t.Text[..MaxTurnChars] : t.Text })
            .TakeLast(MaxTurns)
            .ToList();
        // Drop the oldest turns until the whole history fits; the latest context matters most.
        while (kept.Count > 0 && kept.Sum(t => t.Text.Length) > MaxTotalChars) kept.RemoveAt(0);
        return kept;
    }
}

public interface IAIService
{
    bool IsConfigured { get; }
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<AdvisorReply> GetInsightsAsync(int clientId, CancellationToken ct = default);
    Task<AdvisorReply> AskAsync(int clientId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default);
}

/// <summary>One earlier chat message. Role is "user" or "assistant".</summary>
public record ChatTurn(string Role, string Text);

/// <summary>
/// Source is "local" when AIWealth Advisor answered and "rules" for the built-in fallback.
/// UnverifiedFigures lists ₹ amounts or percentages in the answer that no tool produced.
/// </summary>
public record AdvisorReply(string Text, string Source, IReadOnlyList<ToolCallRecord> ToolCalls, string? Model = null, IReadOnlyList<string>? UnverifiedFigures = null);

public record ToolCallRecord(string Name, string Input, string Output, bool IsError);

public record AdvisorToolDefinition(string Name, string Description, string InputSchemaJson);

/// <summary>
/// The simulator functions the model may call. Numbers in the AI's answers come from here,
/// never from the model's own arithmetic, and every call is kept for the audit trail.
/// </summary>
public sealed class AdvisorToolbox(PortfolioViewModel portfolio, IReadOnlyList<MutualFund> funds, ISimulationService simulation, int currentYear)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>What-if limits, shared with the planner page.</summary>
    public const decimal MaxExtraSip = 1_000_000;
    public const double MaxHaircut = 6;
    private readonly List<ToolCallRecord> _calls = [];

    public IReadOnlyList<ToolCallRecord> Calls => _calls;

    public IReadOnlyList<AdvisorToolDefinition> Definitions { get; } =
    [
        new("get_portfolio",
            "The client's value, invested amount, gain, holdings (with each scheme's gain and share of total gain), asset allocation, risk profile, readiness and goals with goal_id.",
            """{"type":"object","properties":{}}"""),
        new("project_goal",
            "Monte Carlo projection (2,000 paths) for one saved goal: chance of reaching it, likely range, inflated target and the monthly SIP needed for an 80% chance. "
            + "Optional what-ifs: extra monthly SIP, lower returns, or the model mix for the risk profile.",
            """
            {"type":"object","properties":{
              "goal_id":{"type":"integer","description":"goal_id from get_portfolio"},
              "extra_monthly_sip":{"type":"number","description":"Rupees added to the goal's monthly SIP. Default 0."},
              "return_haircut_percent":{"type":"number","description":"Percentage points taken off the expected annual return, for a pessimistic case. Default 0."},
              "use_model_allocation":{"type":"boolean","description":"Use the model mix for the risk profile instead of current holdings. Default false."}
            },"required":["goal_id"]}
            """),
        new("simulate_sip",
            "What-if calculator for any SIP or lump sum, without a saved goal: total invested and the likely range of the final value after N years.",
            """
            {"type":"object","properties":{
              "monthly_sip":{"type":"number","description":"Rupees invested each month. Default 0."},
              "years":{"type":"integer","description":"Investment period in years, 1 to 40."},
              "lump_sum":{"type":"number","description":"One-time amount invested today. Default 0."},
              "annual_step_up_percent":{"type":"number","description":"Yearly SIP increase in percent. Default 0."},
              "use_model_allocation":{"type":"boolean","description":"Use the model mix for the risk profile instead of current holdings. Default false."}
            },"required":["years"]}
            """),
        new("stress_test",
            "Applies an instant market shock to the current holdings and returns the rupee impact per asset class.",
            $$"""
            {"type":"object","properties":{
              "scenario":{"type":"string","enum":[{{string.Join(",", SimulationService.Scenarios.Select(s => $"\"{s.Key}\""))}}]}
            },"required":["scenario"]}
            """),
        new("risk_metrics",
            "Portfolio risk: expected return, volatility, 1-year 95% value at risk, equity share against the profile's ceiling, largest holding, exposure by category and riskometer, and data limitations.",
            """{"type":"object","properties":{}}"""),
        new("compare_funds",
            "Side-by-side scheme details (category, riskometer, expense ratio, NAV, minimum, suitability, amount held) for 2 or 3 funds from the catalogue.",
            """
            {"type":"object","properties":{
              "funds":{"type":"array","items":{"type":"string"},"description":"2 or 3 fund names or scheme codes, e.g. [\"Flexi Cap\", \"Corporate Bond\"]"}
            },"required":["funds"]}
            """),
        new("lookup_knowledge",
            "Approved explanations of investing concepts (riskometer, SIP, NAV, ELSS, capital gains, expense ratio, Monte Carlo, VaR...). Use for any 'what is' or 'explain' question.",
            """
            {"type":"object","properties":{
              "topic":{"type":"string","description":"The concept to explain, e.g. \"riskometer\""}
            },"required":["topic"]}
            """),
    ];

    public ToolCallRecord Execute(string name, string inputJson)
    {
        ToolCallRecord record;
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(inputJson) ? "{}" : inputJson);
            var output = name switch
            {
                "get_portfolio" => GetPortfolio(),
                "project_goal" => ProjectGoal(doc.RootElement),
                "stress_test" => StressTest(doc.RootElement),
                "simulate_sip" => SimulateSip(doc.RootElement),
                "risk_metrics" => RiskMetrics(),
                "compare_funds" => CompareFunds(doc.RootElement),
                "lookup_knowledge" => LookupKnowledge(doc.RootElement),
                _ => throw new ArgumentException($"Unknown tool '{name}'."),
            };
            record = new ToolCallRecord(name, inputJson, JsonSerializer.Serialize(output, Json), false);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {
            var message = ex is JsonException ? "Input was not valid JSON." : ex.Message;
            record = new ToolCallRecord(name, inputJson, JsonSerializer.Serialize(new { Error = message }, Json), true);
        }
        _calls.Add(record);
        return record;
    }

    // Pre-formatted "_text" fields sit next to raw numbers: small local models quote them far more
    // reliably than they convert 508227.35 into lakh themselves.
    private object GetPortfolio() => new
    {
        Client = portfolio.ClientName,
        portfolio.RiskProfile,
        portfolio.OnboardingStatus,
        ReadyToInvest = portfolio.Readiness.IsReadyToInvest,
        portfolio.Readiness.NextAction,
        portfolio.CurrentValue,
        CurrentValueText = Inr.Compact(portfolio.CurrentValue),
        Invested = portfolio.TotalInvested,
        InvestedText = Inr.Compact(portfolio.TotalInvested),
        portfolio.Gain,
        GainText = Inr.Compact(portfolio.Gain),
        OverallReturnPercent = portfolio.GainPercent,
        Allocation = portfolio.Allocation.Select(a => new { a.AssetClass, a.Percent, a.Value }),
        // Named so a small model can't confuse a scheme's own return with its share of the total gain.
        Holdings = portfolio.Holdings.Select(h => new
        {
            Fund = h.SchemeName, h.Category, h.AssetClass, h.RiskLevel,
            Value = h.CurrentValue, ValueText = Inr.Compact(h.CurrentValue), Invested = h.InvestedAmount,
            h.Gain, GainText = Inr.Compact(h.Gain),
            ReturnPercent = h.GainPercent,
            ShareOfTotalGainPercent = portfolio.Gain == 0 ? 0 : Math.Round(h.Gain / portfolio.Gain * 100, 1),
        }),
        Goals = portfolio.Goals.Select(g => new
        {
            g.GoalId, g.Name, g.TargetYear, CostToday = g.TargetAmountToday, CostTodayText = Inr.Compact(g.TargetAmountToday),
            g.InflationPercent, g.MonthlySip, g.StepUpPercent, g.EarmarkPercent,
        }),
        ModelAllocationForProfile = GoalPlanner.ModelAllocation(portfolio.RiskProfile).Select(a => new { a.AssetClass, a.Percent }),
    };

    private IReadOnlyList<AllocationSlice> AllocationFor(bool useModel) =>
        useModel || portfolio.Allocation.Count == 0 ? GoalPlanner.ModelAllocation(portfolio.RiskProfile) : portfolio.Allocation;

    private static decimal Number(JsonElement input, string name, decimal min, decimal max, decimal fallback)
    {
        if (!input.TryGetProperty(name, out var e)) return fallback;
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetDecimal(out var v) || v < min || v > max)
            throw new ArgumentException($"{name} must be a number from {min:0} to {max:0}.");
        return v;
    }

    private object SimulateSip(JsonElement input)
    {
        if (!input.TryGetProperty("years", out var y) || !y.TryGetInt32(out var years) || years is < 1 or > 40)
            throw new ArgumentException("years must be a whole number from 1 to 40.");
        var monthly = Number(input, "monthly_sip", 0, 10_000_000, 0);
        var lump = Number(input, "lump_sum", 0, 10_000_000_000, 0);
        var stepUp = Number(input, "annual_step_up_percent", 0, 50, 0);
        if (monthly == 0 && lump == 0) throw new ArgumentException("Give a monthly_sip or a lump_sum greater than 0.");
        var useModel = input.TryGetProperty("use_model_allocation", out var m) && m.ValueKind == JsonValueKind.True;

        var allocation = AllocationFor(useModel);
        var a = simulation.AssumptionsFor(allocation);
        // Target 1 and no inflation: only the range of outcomes matters here, not a goal.
        var p = simulation.ProjectGoal(new GoalSimulationInput(lump, monthly, (double)stepUp, years, a.ExpectedReturnPercent, a.VolatilityPercent, 1, 0));
        var invested = p.TotalContributed + lump;
        return new
        {
            MonthlySip = monthly, LumpSum = lump, Years = years, AnnualStepUpPercent = stepUp,
            TotalInvested = invested, TotalInvestedText = Inr.Compact(invested),
            MedianValue = p.P50, MedianValueText = Inr.Compact(p.P50),
            P10Value = p.P10, P10ValueText = Inr.Compact(p.P10),
            P90Value = p.P90, P90ValueText = Inr.Compact(p.P90),
            RangeCoveragePercent = 80,
            RangeMeaning = "8 in 10 simulated outcomes end between p10_value and p90_value (the 10th and 90th percentiles). The median is the middle outcome.",
            ExpectedReturnPercent = Math.Round(a.ExpectedReturnPercent, 2),
            VolatilityPercent = Math.Round(a.VolatilityPercent, 2),
            AllocationUsed = allocation.Select(s => new { s.AssetClass, s.Percent }),
            Note = "Illustrative: the range comes from 2,000 simulated market paths using the simulator's assumptions. It is not a forecast.",
        };
    }

    private object RiskMetrics()
    {
        var a = simulation.AssumptionsFor(AllocationFor(false));
        var value = portfolio.CurrentValue;
        var var95 = Math.Max(0, Math.Round(value * (decimal)((1.645 * a.VolatilityPercent - a.ExpectedReturnPercent) / 100), 2));
        var biggest = portfolio.Holdings.MaxBy(h => h.CurrentValue);
        decimal Share(decimal v) => value == 0 ? 0 : Math.Round(v / value * 100, 1);
        return new
        {
            PortfolioValue = value,
            ExpectedReturnPercent = Math.Round(a.ExpectedReturnPercent, 2),
            VolatilityPercent = Math.Round(a.VolatilityPercent, 2),
            OneYearValueAtRisk = var95,
            OneYearValueAtRiskText = Inr.Compact(var95),
            ValueAtRiskConfidencePercent = 95,
            EquityPercent = portfolio.Allocation.FirstOrDefault(s => s.AssetClass == "Equity")?.Percent ?? 0,
            EquityCeilingPercent = RuleBasedInsights.EquityCeiling(portfolio.RiskProfile),
            LargestHolding = biggest?.SchemeName,
            LargestHoldingPercent = biggest is null ? 0 : Share(biggest.CurrentValue),
            ByCategory = portfolio.Holdings.GroupBy(h => h.Category).Select(g => new { Category = g.Key, Percent = Share(g.Sum(h => h.CurrentValue)) }).OrderByDescending(x => x.Percent),
            ByRiskometer = portfolio.Holdings.GroupBy(h => h.RiskLevel).Select(g => new { RiskLevel = g.Key, Percent = Share(g.Sum(h => h.CurrentValue)) }).OrderByDescending(x => x.Percent),
            HoldingsAboveProfile = portfolio.Holdings.Where(h => !RiskProfiler.IsSuitable(portfolio.RiskProfile, h.RiskLevel)).Select(h => h.SchemeName),
            DataLimitations = "Expected return and volatility use the simulator's illustrative long-run assumptions for each asset class, not this portfolio's history. " +
                "There is no NAV history, so past volatility and drawdowns can't be measured.",
        };
    }

    private object CompareFunds(JsonElement input)
    {
        if (!input.TryGetProperty("funds", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("funds must be a list of 2 or 3 fund names or scheme codes.");
        var names = list.EnumerateArray().Select(e => e.GetString() ?? "").Where(s => s.Length > 0).ToList();
        if (names.Count is < 2 or > 3) throw new ArgumentException("Give 2 or 3 funds to compare.");

        var chosen = names.Select(n =>
            funds.FirstOrDefault(f => string.Equals(f.SchemeCode, n, StringComparison.OrdinalIgnoreCase))
            ?? funds.FirstOrDefault(f => f.SchemeName.Contains(n, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"No fund matches '{n}'. Funds: {string.Join("; ", funds.Select(f => f.SchemeName))}.")).ToList();

        return new
        {
            Funds = chosen.Select(f => new
            {
                f.SchemeCode, f.SchemeName, f.Category, f.AssetClass, f.RiskLevel,
                ExpenseRatioPercent = f.ExpenseRatio, f.Nav, f.MinInvestment,
                SuitableForProfile = RiskProfiler.IsSuitable(portfolio.RiskProfile, f.RiskLevel),
                HeldValue = portfolio.Holdings.Where(h => h.FundId == f.FundId).Sum(h => h.CurrentValue),
            }),
            Note = "The simulator has no historical returns for these schemes, so compare category, risk and cost only.",
        };
    }

    private static object LookupKnowledge(JsonElement input)
    {
        var topic = input.TryGetProperty("topic", out var t) ? t.GetString() : null;
        if (string.IsNullOrWhiteSpace(topic)) throw new ArgumentException("topic is required.");
        var found = KnowledgeBase.Search(topic);
        return new
        {
            Found = found.Count > 0,
            Articles = found.Select(a => new { a.Title, Text = a.Body }),
            AvailableTopics = found.Count > 0 ? [] : KnowledgeBase.Articles.Select(a => a.Title).ToList(),
        };
    }

    private object ProjectGoal(JsonElement input)
    {
        if (!input.TryGetProperty("goal_id", out var idElement) || !idElement.TryGetInt32(out var goalId))
            throw new ArgumentException("goal_id is required.");
        var goal = portfolio.Goals.FirstOrDefault(g => g.GoalId == goalId)
            ?? throw new ArgumentException($"Unknown goal_id {goalId}. Valid goal_id values: {string.Join(", ", portfolio.Goals.Select(g => g.GoalId))}.");

        // Same limits as the planner page, so the AI can't ask for what the UI can't show.
        decimal extra = 0;
        if (input.TryGetProperty("extra_monthly_sip", out var e) && !(e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out extra)) || extra is < 0 or > MaxExtraSip)
            throw new ArgumentException($"extra_monthly_sip must be a number from 0 to {MaxExtraSip:0}.");

        double haircut = 0;
        if (input.TryGetProperty("return_haircut_percent", out var h) && !(h.ValueKind == JsonValueKind.Number && h.TryGetDouble(out haircut)) || haircut is < 0 or > MaxHaircut)
            throw new ArgumentException($"return_haircut_percent must be a number from 0 to {MaxHaircut:0}.");

        var useModel = input.TryGetProperty("use_model_allocation", out var m) && m.ValueKind == JsonValueKind.True;

        var allocation = AllocationFor(useModel);
        var assumptions = simulation.AssumptionsFor(allocation);
        var simInput = GoalPlanner.BuildInput(goal, portfolio.CurrentValue, assumptions, new WhatIf(extra, haircut, useModel), currentYear);
        var projection = simulation.ProjectGoal(simInput);

        decimal? required;
        try { required = simulation.RequiredMonthlySip(simInput); }
        catch (InvalidOperationException) { required = null; }

        return new
        {
            Goal = goal.Name,
            goal.TargetYear,
            simInput.Years,
            ProbabilityPercent = Math.Round(projection.Probability * 100, 1),
            TargetInflated = projection.TargetInflated,
            MedianCorpus = projection.P50,
            P10Corpus = projection.P10,
            P90Corpus = projection.P90,
            projection.TotalContributed,
            CorpusSetAsideToday = simInput.CurrentCorpus,
            CorpusSetAsideTodayText = Inr.Compact(simInput.CurrentCorpus),
            CorpusSetAsideMeaning = $"{goal.EarmarkPercent:0}% of the portfolio is set aside for this goal; this is not the whole portfolio.",
            MonthlySipUsed = simInput.MonthlySip,
            TargetConfidencePercent = 80,
            RequiredMonthlySipFor80Percent = required,
            ExpectedReturnPercent = Math.Round(simInput.ExpectedReturnPercent, 2),
            VolatilityPercent = Math.Round(simInput.VolatilityPercent, 2),
            AllocationUsed = allocation.Select(a => new { a.AssetClass, a.Percent }),
            Paths = simInput.Paths,
        };
    }

    private object StressTest(JsonElement input)
    {
        var scenario = input.TryGetProperty("scenario", out var s) ? s.GetString() : null;
        var result = simulation.StressTest(portfolio.Holdings, scenario ?? throw new ArgumentException("scenario is required."));
        return new
        {
            result.Scenario,
            result.Description,
            result.ValueBefore,
            result.Impact,
            result.ValueAfter,
            ByAssetClass = result.Lines.Select(l => new { l.AssetClass, l.ShockPercent, l.Impact }),
        };
    }
}

/// <summary>Deterministic insights used when the local model isn't available.</summary>
public static class RuleBasedInsights
{
    // Equity share a typical investor of each profile holds at most.
    public static int EquityCeiling(string? profile) => profile switch
    {
        RiskProfiles.Moderate => 45,
        RiskProfiles.Balanced => 60,
        RiskProfiles.Growth => 80,
        RiskProfiles.Aggressive => 95,
        _ => 30,
    };

    public static List<string> Generate(PortfolioViewModel portfolio, IReadOnlyList<(Goal Goal, GoalProjection Projection)> plans)
    {
        List<string> insights = [];
        if (!portfolio.Readiness.IsReadyToInvest && portfolio.Readiness.NextAction is { } next)
            insights.Add(next);

        if (portfolio.Holdings.Count == 0)
        {
            insights.Add($"You have no investments yet. Start with a first SIP in a fund that suits your {portfolio.RiskProfile ?? "risk"} profile.");
        }
        else
        {
            var equity = portfolio.Allocation.FirstOrDefault(a => a.AssetClass == "Equity")?.Percent ?? 0;
            var ceiling = EquityCeiling(portfolio.RiskProfile);
            if (equity > ceiling + 5)
                insights.Add($"Equity is {equity:0}% of your portfolio, above the {ceiling}% a {portfolio.RiskProfile ?? "cautious"} investor usually holds. Consider moving some gains into debt.");

            var liquid = portfolio.Allocation.FirstOrDefault(a => a.AssetClass == "Liquid")?.Percent ?? 0;
            if (liquid > 15)
                insights.Add($"Cash and liquid funds are {liquid:0}% of the portfolio. Money parked for years loses ground to inflation.");

            var biggest = portfolio.Holdings.MaxBy(h => h.CurrentValue)!;
            var share = portfolio.CurrentValue == 0 ? 0 : biggest.CurrentValue / portfolio.CurrentValue * 100;
            if (portfolio.Holdings.Count > 1 && share > 35)
                insights.Add($"{biggest.SchemeName} is {share:0}% of your portfolio. Spreading across funds reduces single-fund risk.");

            if (portfolio.Gain < 0)
                insights.Add($"Your portfolio is down {Math.Abs(portfolio.GainPercent):0.0}% on cost. Short-term falls are normal for equity; review only if your goals have changed.");
        }

        foreach (var (goal, projection) in plans)
        {
            var chance = projection.Probability * 100;
            if (chance < 60)
                insights.Add($"{goal.Name} has a {chance:0}% chance of being funded on the current plan. A higher SIP or a later target year improves it.");
            else if (chance >= 80)
                insights.Add($"{goal.Name} is on track, with a {chance:0}% chance of success.");
        }

        if (insights.Count == 0) insights.Add("Your portfolio is in line with your risk profile. Keep your SIPs running.");
        return insights;
    }
}

/// <summary>
/// The AI co-pilot. AIWealth Advisor (a local model) reasons over the client's data but gets every
/// figure from <see cref="AdvisorToolbox"/>. When the model isn't available, <see cref="RuleBasedInsights"/> answers.
/// </summary>
public sealed class AIService(
    IPortfolioService portfolios,
    ISimulationService simulation,
    IChatModel model,
    IOptions<LocalAiOptions> options,
    TimeProvider clock,
    ILogger<AIService> logger) : IAIService
{
    private readonly LocalAiOptions _o = options.Value;

    public const string InsightsQuestion =
        "Review my portfolio and goals with your tools, then give the three to five most important observations, most important first. " +
        "Write each as one short line starting with \"- \".";

    private const string SwitchedOffNote = "The local AI is switched off (LocalAi:Enabled is false). Here is what the rules engine sees:";
    private const string NotRunningNote = "AIWealth Advisor isn't running. Start it with LocalAI\\start-ai.ps1. Here is what the rules engine sees:";

    public bool IsConfigured => _o.Enabled && !string.IsNullOrWhiteSpace(_o.Model);

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default) => IsConfigured && await model.IsAvailableAsync(ct);

    public async Task<AdvisorReply> GetInsightsAsync(int clientId, CancellationToken ct = default)
    {
        var portfolio = await LoadAsync(clientId);
        return IsConfigured ? await RunAsync(portfolio, InsightsQuestion, [], ct) : RulesReply(portfolio, null);
    }

    public async Task<AdvisorReply> AskAsync(int clientId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default)
    {
        var portfolio = await LoadAsync(clientId);
        return IsConfigured ? await RunAsync(portfolio, question, history, ct) : RulesReply(portfolio, SwitchedOffNote);
    }

    private async Task<PortfolioViewModel> LoadAsync(int clientId) =>
        await portfolios.GetPortfolioAsync(clientId) ?? throw new InvalidOperationException($"Client {clientId} not found.");

    /// <summary>The system prompt is written for a small model: numbered rules and an explicit tool guide.</summary>
    public string SystemPrompt(PortfolioViewModel portfolio) => $"""
        You are AIWealth Advisor, the AI co-pilot in AIWealthSimulator, an educational mutual-fund simulator for Indian investors.
        You are helping {portfolio.ClientName} (risk profile: {portfolio.RiskProfile ?? "not assessed yet"}). Today is {clock.GetUtcNow():d MMMM yyyy}.

        Rules:
        1. Every ₹ amount and every % you write must come from a tool result in this conversation. Never calculate or guess numbers.
        2. Choose tools like this:
           - portfolio value, invested amount, gains, holdings, which scheme gained most, list of goals: get_portfolio
           - chance of reaching a saved goal, or the SIP it needs: project_goal (take goal_id from get_portfolio)
           - "what if I invest X a month for N years", lump sums: simulate_sip
           - risk, volatility, concentration, category exposure: risk_metrics
           - a market crash or shock: stress_test
           - comparing two or three schemes: compare_funds
           - "what is" or "explain" an investing idea: lookup_knowledge
        3. The simulator has no past NAV history. If asked why the value changed over time, or for past returns, say that data isn't available.
        4. Write money as ₹ with L (lakh) or Cr (crore), for example ₹5.08 L. When a tool gives a field ending in _text, copy it exactly.
        5. Answer only what was asked, in under 150 words, in short sentences or lines starting with "- ". Don't list every holding unless asked.
        6. Use each figure with the meaning its field name gives. Read any field ending in _meaning before describing a number.
        7. This is a learning simulator, not investment advice. If you suggest an action, say so once.
        """;

    private async Task<AdvisorReply> RunAsync(PortfolioViewModel portfolio, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct)
    {
        var funds = (await portfolios.GetFundsAsync(portfolio.ClientId)).Funds.Select(f => f.Fund).ToList();
        var toolbox = new AdvisorToolbox(portfolio, funds, simulation, clock.GetUtcNow().Year);
        var trimmedQuestion = question.Length > 1000 ? question[..1000] : question;

        List<ChatMessage> messages = [new("system", SystemPrompt(portfolio))];
        // Sanitised here too, so no caller can bypass the history limits.
        messages.AddRange(ChatHistory.Sanitize(history).Select(t => new ChatMessage(t.Role, t.Text)));
        messages.Add(new ChatMessage("user", trimmedQuestion));

        try
        {
            for (var round = 0; round < _o.MaxToolRounds; round++)
            {
                var reply = await model.ChatAsync(messages, toolbox.Definitions, ct);

                // A cut-off reply may hold a half-written tool call, so never run its tools.
                if (reply.Truncated)
                    return Local(reply.Content.Trim() + "\n\n(The answer was cut short. Ask for less detail.)", toolbox, trimmedQuestion);

                if (reply.ToolCalls.Count == 0)
                {
                    var answer = reply.Content.Trim();
                    return Local(answer.Length > 0 ? answer : "AIWealth Advisor returned an empty answer. Try asking again.", toolbox, trimmedQuestion);
                }

                messages.Add(new ChatMessage("assistant", reply.Content, reply.ToolCalls));
                foreach (var call in reply.ToolCalls)
                {
                    var record = toolbox.Execute(call.Name, call.ArgumentsJson);
                    messages.Add(new ChatMessage("tool", record.Output, ToolName: call.Name));
                }
            }
            return Local("AIWealth Advisor stopped after the maximum number of calculations. Try a narrower question.", toolbox, trimmedQuestion);
        }
        catch (LocalModelUnavailableException ex)
        {
            logger.LogWarning(ex, "Local AI unavailable");
            return RulesReply(portfolio, NotRunningNote) with { ToolCalls = toolbox.Calls };
        }
    }

    private AdvisorReply Local(string text, AdvisorToolbox toolbox, string question) =>
        new(text, "local", toolbox.Calls, model.ModelName, GroundingCheck.FindUnsupportedFigures(text, toolbox.Calls.Select(c => c.Output), question));

    private AdvisorReply RulesReply(PortfolioViewModel portfolio, string? note)
    {
        var allocation = portfolio.Allocation.Count == 0 ? GoalPlanner.ModelAllocation(portfolio.RiskProfile) : portfolio.Allocation;
        var assumptions = simulation.AssumptionsFor(allocation);
        var plans = portfolio.Goals
            .Select(g => (g, simulation.ProjectGoal(GoalPlanner.BuildInput(g, portfolio.CurrentValue, assumptions, new WhatIf(), clock.GetUtcNow().Year))))
            .ToList();
        var bullets = string.Join("\n", RuleBasedInsights.Generate(portfolio, plans).Select(l => "- " + l));
        return new AdvisorReply(note is null ? bullets : note + "\n" + bullets, "rules", [], UnverifiedFigures: []);
    }
}
