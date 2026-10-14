using System.Diagnostics;
using System.Text.Json;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Pipeline;
using AIWealthSimulator.Services.Rag;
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

/// <summary>
/// The AI features. Every call goes through the AI pipeline (Services/Pipeline): <paramref>caller</paramref> is who is
/// asking, taken from the signed-in user by the controller; when it is null (server code such as the evaluation) the
/// caller is taken to be the client themselves, or the admin for a summary.
/// </summary>
public interface IAIService
{
    bool IsConfigured { get; }
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
    Task<AdvisorReply> GetInsightsAsync(int clientId, int userId, CancellationToken ct = default, AiCaller? caller = null);
    Task<AdvisorReply> AskAsync(int clientId, int userId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default, AiCaller? caller = null);
    /// <summary>For admins: a summary of one client's onboarding and reports. Read-only; it can't change anything.</summary>
    Task<AdvisorReply> SummariseClientAsync(int clientId, int adminUserId, CancellationToken ct = default, AiCaller? caller = null);
    /// <summary>The learning assistant: an answer from the knowledge base whose every citation is checked, or an abstention.</summary>
    /// <summary>The learning assistant: a cited answer (<paramref name="mode"/> "ask"), a quiz question at a Bloom's
    /// <paramref name="level"/> ("quiz"), or one Socratic guiding question ("socratic", single-turn as the tutor was trained).</summary>
    Task<AdvisorReply> LearnAsync(int clientId, int userId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default, AiCaller? caller = null,
        string mode = Tutor.LearnModes.Ask, string? level = null);
}

/// <summary>One earlier chat message. Role is "user" or "assistant".</summary>
public record ChatTurn(string Role, string Text);

/// <summary>
/// Source is "local" when AIWealth Advisor answered and "rules" for the built-in mock mode.
/// UnverifiedFigures lists ₹ amounts or percentages in the answer that no tool produced.
/// </summary>
public record AdvisorReply(string Text, string Source, IReadOnlyList<ToolCallRecord> ToolCalls, string? Model = null, IReadOnlyList<string>? UnverifiedFigures = null,
    IReadOnlyList<CitationCheck>? Citations = null, Guid? TraceId = null, string? Outcome = null, string? Route = null, IReadOnlyList<string>? Notes = null,
    Tutor.QuizItem? Quiz = null);

public record ToolCallRecord(string Name, string Input, string Output, bool IsError);

public record AdvisorToolDefinition(string Name, string Description, string InputSchemaJson);

/// <summary>Extra facts the toolbox can report: the ledger and each scheme's returns from its NAV history.</summary>
public record AdvisorContext(IReadOnlyList<Transaction> Transactions, IReadOnlyDictionary<int, SchemeReturns> Returns, ReadinessResult? Onboarding = null);

public record SchemeReturns(string SchemeName, DateTime NavDate, decimal Nav, decimal? OneMonthPercent, decimal? SixMonthPercent, decimal? OneYearPercent, decimal? ThreeYearAnnualPercent);

/// <summary>
/// The simulator functions the model may call. Numbers in the AI's answers come from here,
/// never from the model's own arithmetic, and every call is kept for the audit trail.
/// No tool can change data: the AI reads and explains, it never buys, sells or approves.
/// </summary>
public sealed class AdvisorToolbox(PortfolioViewModel portfolio, IReadOnlyList<MutualFundScheme> funds, ISimulationService simulation, int currentYear, AdvisorContext? context = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>What-if limits, shared with the planner page.</summary>
    public const decimal MaxExtraSip = 1_000_000;
    public const double MaxHaircut = 6;
    private readonly List<ToolCallRecord> _calls = [];

    public IReadOnlyList<ToolCallRecord> Calls => _calls;
    /// <summary>The client whose data these tools read: the AI pipeline checks it before every call.</summary>
    public int ClientId => portfolio.ClientId;

    public IReadOnlyList<AdvisorToolDefinition> Definitions { get; } =
    [
        new("get_portfolio",
            "The client's current value, invested amount (cost of units held), unrealised gain, realised gain from redemptions, holdings (with each scheme's gain and share of total gain), " +
            "asset allocation, SIP plans, risk profile, onboarding status and goals with goal_id.",
            """{"type":"object","properties":{}}"""),
        new("get_transactions",
            "The client's simulated transactions, newest first: purchases, SIP instalments and redemptions with amount, units, NAV and realised gain, plus totals.",
            """
            {"type":"object","properties":{
              "type":{"type":"string","enum":["Purchase","SIP","Redemption"],"description":"Only this kind of transaction. Optional."},
              "limit":{"type":"integer","description":"How many to return, 1 to 50. Default 15."}
            }}
            """),
        new("scheme_performance",
            "Point-to-point returns from each scheme's synthetic NAV history (1 month, 6 months, 1 year, 3 years a year). Use to explain why a holding's value changed.",
            """
            {"type":"object","properties":{
              "fund":{"type":"string","description":"A fund name or scheme code. Leave out for every scheme the client holds."}
            }}
            """),
        new("get_onboarding_status",
            "The client's onboarding status, the seven steps done or pending, sections needing changes with the admin's remarks, and the next action.",
            """{"type":"object","properties":{}}"""),
        new("sip_calculator",
            "Deterministic SIP calculator with a return the client assumes (no randomness): total invested, final value and gain, year by year. " +
            "Use when the client gives an assumed yearly return.",
            """
            {"type":"object","properties":{
              "monthly_sip":{"type":"number","description":"Rupees each month."},
              "years":{"type":"integer","description":"1 to 40."},
              "annual_return_percent":{"type":"number","description":"The assumed yearly return, -10 to 30."},
              "annual_step_up_percent":{"type":"number","description":"Yearly SIP increase in percent. Default 0."},
              "lump_sum":{"type":"number","description":"One-time amount invested today. Default 0."}
            },"required":["monthly_sip","years","annual_return_percent"]}
            """),
        new("project_goal",
            "Monte Carlo projection (2,000 paths) for one saved goal: chance of reaching it, likely range, inflated target and the monthly SIP needed for an 80% chance. "
            + "Optional what-ifs: extra monthly SIP, lower returns, or the model mix for the risk profile.",
            """
            {"type":"object","properties":{
              "goal_id":{"type":"integer","description":"goal_id from get_portfolio"},
              "goal_name":{"type":"string","description":"Words from the goal's name as the client said them, such as \"retirement\" or \"daughter's engineering\". Use it when you don't have the goal_id."},
              "extra_monthly_sip":{"type":"number","description":"Rupees added to the goal's monthly SIP. Default 0."},
              "return_haircut_percent":{"type":"number","description":"Percentage points taken off the expected annual return, for a pessimistic case. Default 0."},
              "use_model_allocation":{"type":"boolean","description":"Use the model mix for the risk profile instead of current holdings. Default false."}
            },"required":[]}
            """),
        new("simulate_sip",
            "What-if simulator for any SIP or lump sum without a saved goal, using the simulator's own return assumptions: total invested and the likely range of the final value after N years.",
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
            "Side-by-side scheme details (category, riskometer, expense ratio, NAV, minimum, suitability, amount held, 1-year return) for 2 or 3 schemes from the catalogue.",
            """
            {"type":"object","properties":{
              "funds":{"type":"array","items":{"type":"string"},"description":"2 or 3 fund names or scheme codes, e.g. [\"Flexi Cap\", \"Corporate Bond\"]"}
            },"required":["funds"]}
            """),
        new("lookup_knowledge",
            "Approved explanations of investing concepts (riskometer, SIP, NAV, ELSS, capital gains, realised gains, client types, Monte Carlo, VaR...). Use for any 'what is' or 'explain' question.",
            """
            {"type":"object","properties":{
              "topic":{"type":"string","description":"The concept to explain, e.g. \"riskometer\""}
            },"required":["topic"]}
            """),
        new("get_suggestions",
            "The simulator's rule-based suggestions for this client: a fund for each asset class of the model mix for their risk profile, " +
            "rebalancing buys and sells in rupees, the monthly SIP each goal needs for an 80% chance, and (Growth and Aggressive profiles only) " +
            "up to three direct stocks with share counts. Use for \"what should I buy/invest in\", \"which fund or stock suits me\", \"should I rebalance\".",
            """{"type":"object","properties":{}}"""),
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
                "get_transactions" => GetTransactions(doc.RootElement),
                "scheme_performance" => SchemePerformance(doc.RootElement),
                "get_onboarding_status" => GetOnboardingStatus(),
                "sip_calculator" => SipCalculator(doc.RootElement),
                "project_goal" => ProjectGoal(doc.RootElement),
                "stress_test" => StressTest(doc.RootElement),
                "simulate_sip" => SimulateSip(doc.RootElement),
                "risk_metrics" => RiskMetrics(),
                "compare_funds" => CompareFunds(doc.RootElement),
                "lookup_knowledge" => LookupKnowledge(doc.RootElement),
                "get_suggestions" => GetSuggestions(),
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
        ClientType = ClientTypes.Label(portfolio.ClientType),
        portfolio.RiskProfile,
        OnboardingStatus = OnboardingStatuses.Label(portfolio.OnboardingStatus),
        ReadyToInvest = portfolio.Readiness.IsReadyToInvest,
        portfolio.Readiness.NextAction,
        portfolio.CurrentValue,
        CurrentValueText = Inr.Compact(portfolio.CurrentValue),
        Invested = portfolio.TotalInvested,
        InvestedText = Inr.Compact(portfolio.TotalInvested),
        InvestedMeaning = "What the units still held cost (average cost). Money already redeemed is not included.",
        UnrealisedGain = portfolio.Gain,
        UnrealisedGainText = Inr.Compact(portfolio.Gain),
        OverallReturnPercent = portfolio.GainPercent,
        RealisedGain = portfolio.RealizedGain,
        RealisedGainText = Inr.Compact(portfolio.RealizedGain),
        NavDate = portfolio.NavDate?.ToString("dd MMM yyyy"),
        Allocation = portfolio.Allocation.Select(a => new { a.AssetClass, a.Percent, a.Value }),
        // Named so a small model can't confuse a scheme's own return with its share of the total gain.
        Holdings = portfolio.Holdings.Select(h => new
        {
            Fund = h.SchemeName, h.Category, h.AssetClass, h.RiskLevel, h.Units, h.Nav,
            Value = h.CurrentValue, ValueText = Inr.Compact(h.CurrentValue), Invested = h.InvestedAmount,
            h.Gain, GainText = Inr.Compact(h.Gain),
            ReturnPercent = h.GainPercent,
            ShareOfTotalGainPercent = portfolio.Gain == 0 ? 0 : Math.Round(h.Gain / portfolio.Gain * 100, 1),
        }),
        SipPlans = portfolio.SipPlans.Select(p => new
        {
            Fund = p.SchemeName, p.MonthlyAmount, MonthlyAmountText = Inr.Format(p.MonthlyAmount), p.DayOfMonth, p.Status,
            NextInstalment = p.NextInstalmentDate.ToString("dd MMM yyyy"), p.InstalmentsPaid, p.TotalInvested,
        }),
        Goals = portfolio.Goals.Select(g => new
        {
            g.GoalId, g.Name, g.TargetYear, CostToday = g.TargetAmountToday, CostTodayText = Inr.Compact(g.TargetAmountToday),
            g.InflationPercent, g.MonthlySip, g.StepUpPercent, g.EarmarkPercent,
        }),
        ModelAllocationForProfile = GoalPlanner.ModelAllocation(portfolio.RiskProfile).Select(a => new { a.AssetClass, a.Percent }),
    };

    private object GetTransactions(JsonElement input)
    {
        var all = context?.Transactions ?? portfolio.RecentTransactions;
        string? type = input.TryGetProperty("type", out var t) ? t.GetString() : null;
        if (type is not null && !TransactionTypes.All.Contains(type)) throw new ArgumentException("type must be Purchase, SIP or Redemption.");
        var limit = input.TryGetProperty("limit", out var l) && l.TryGetInt32(out var n) ? Math.Clamp(n, 1, 50) : 15;
        var chosen = all.Where(x => type is null || x.TransactionType == type).ToList();
        var bought = chosen.Where(x => x.TransactionType != TransactionTypes.Redemption).Sum(x => x.Amount);
        var redeemed = chosen.Where(x => x.TransactionType == TransactionTypes.Redemption).Sum(x => x.Amount);
        return new
        {
            Count = chosen.Count,
            TotalBought = bought, TotalBoughtText = Inr.Compact(bought),
            TotalRedeemed = redeemed, TotalRedeemedText = Inr.Compact(redeemed),
            RealisedGain = chosen.Sum(x => x.RealizedGain ?? 0),
            Transactions = chosen.Take(limit).Select(x => new
            {
                Date = x.TransactionDate.ToString("dd MMM yyyy"), Fund = x.SchemeName, Type = x.TransactionType,
                x.Amount, AmountText = Inr.Format(x.Amount), x.Units, x.Nav, x.RealizedGain,
            }),
        };
    }

    private object SchemePerformance(JsonElement input)
    {
        var returns = context?.Returns ?? new Dictionary<int, SchemeReturns>();
        var name = input.TryGetProperty("fund", out var f) ? f.GetString() : null;
        IEnumerable<int> ids;
        if (string.IsNullOrWhiteSpace(name)) ids = portfolio.Holdings.Select(h => h.SchemeId);
        else
        {
            var fund = funds.FirstOrDefault(x => string.Equals(x.SchemeCode, name, StringComparison.OrdinalIgnoreCase))
                ?? funds.FirstOrDefault(x => x.SchemeName.Contains(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"No fund matches '{name}'. Funds: {string.Join("; ", funds.Select(x => x.SchemeName))}.");
            ids = [fund.SchemeId];
        }
        return new
        {
            Schemes = ids.Where(returns.ContainsKey).Select(id => returns[id]).Select(r => new
            {
                Fund = r.SchemeName, NavDate = r.NavDate.ToString("dd MMM yyyy"), r.Nav,
                OneMonthReturnPercent = r.OneMonthPercent, SixMonthReturnPercent = r.SixMonthPercent,
                OneYearReturnPercent = r.OneYearPercent, ThreeYearReturnPercentAYear = r.ThreeYearAnnualPercent,
            }),
            Note = "Returns come from the simulator's synthetic NAV history, not real market data. Past returns don't predict future ones.",
        };
    }

    private object GetOnboardingStatus()
    {
        var r = context?.Onboarding ?? portfolio.Readiness;
        return new
        {
            Status = OnboardingStatuses.Label(portfolio.OnboardingStatus),
            ReadyToInvest = r.IsReadyToInvest,
            CompletePercent = r.Score,
            r.NextAction,
            Sections = r.Sections.Where(s => s.Applies).Select(s => new
            {
                Section = s.Label, Complete = s.IsComplete, Missing = s.MissingItems,
                Review = ReviewStatuses.Label(s.Review.ReviewStatus), AdminRemarks = s.Review.ReviewRemarks,
                AwaitingYourConfirmation = s.Review.AwaitingClientConfirmation,
            }),
        };
    }

    private static object SipCalculator(JsonElement input)
    {
        var result = ScenarioCalculator.Calculate(new ScenarioInput
        {
            MonthlySip = Number(input, "monthly_sip", 100, 10_000_000, 0),
            Years = input.TryGetProperty("years", out var y) && y.TryGetInt32(out var years) && years is >= 1 and <= 40
                ? years : throw new ArgumentException("years must be a whole number from 1 to 40."),
            AnnualReturnPercent = Number(input, "annual_return_percent", -10, 30, 12),
            StepUpPercent = Number(input, "annual_step_up_percent", 0, 25, 0),
            LumpSum = Number(input, "lump_sum", 0, 100_000_000, 0),
        });
        return new
        {
            result.Input.MonthlySip, result.Input.Years, AssumedAnnualReturnPercent = result.Input.AnnualReturnPercent,
            TotalInvested = result.TotalInvested, TotalInvestedText = Inr.Compact(result.TotalInvested),
            FinalValue = result.FinalValue, FinalValueText = Inr.Compact(result.FinalValue),
            Gain = result.Gain, GainText = Inr.Compact(result.Gain),
            YearByYear = result.Years.Where(x => x.Year == 1 || x.Year % 5 == 0 || x.Year == result.Input.Years)
                .Select(x => new { x.Year, x.InvestedToDate, x.Value, ValueText = Inr.Compact(x.Value) }),
            Note = ScenarioResult.Disclaimer,
        };
    }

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
            DataLimitations = "Expected return and volatility use the simulator's illustrative long-run assumptions for each asset class. " +
                "The NAV history is synthetic, so use scheme_performance for past returns and treat them as practice data.",
        };
    }

    private object CompareFunds(JsonElement input)
    {
        if (!input.TryGetProperty("funds", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("funds must be a list of 2 or 3 fund names or scheme codes.");
        var names = list.EnumerateArray().Select(e => e.GetString() ?? "").Where(s => s.Length > 0).ToList();
        if (names.Count is < 2 or > 3) throw new ArgumentException("Give 2 or 3 funds to compare.");

        var chosen = names.Select(n => ResolveFund(n, funds)).ToList();

        return new
        {
            Funds = chosen.Select(f => new
            {
                f.SchemeCode, f.SchemeName, f.Category, f.AssetClass, f.RiskLevel,
                ExpenseRatioPercent = f.ExpenseRatio, f.Nav, f.MinInvestment,
                SuitableForProfile = RiskProfiler.IsSuitable(portfolio.RiskProfile, f.RiskLevel),
                HeldValue = portfolio.Holdings.Where(h => h.SchemeId == f.SchemeId).Sum(h => h.CurrentValue),
                OneYearReturnPercent = context?.Returns.GetValueOrDefault(f.SchemeId)?.OneYearPercent,
            }),
            Note = "Returns come from synthetic NAV history. Compare category, risk and cost first; past returns don't predict future ones.",
        };
    }

    /// <summary>
    /// The scheme a name means, deterministically: a scheme code; the exact name (with or without its plan suffix);
    /// a piece of exactly one scheme's name; or else the words of the name (generic words such as "fund", "the", "of"
    /// left out) all found in exactly one scheme's name or category, so "ELSS fund" is the Tax Saver (ELSS) Fund and
    /// "Gold fund of fund" the Gold ETF Fund of Fund. A name that fits several schemes is refused with the candidates,
    /// never guessed; one that fits none is refused with the catalogue.
    /// </summary>
    private static MutualFundScheme ResolveFund(string name, IReadOnlyList<MutualFundScheme> funds)
    {
        var n = name.Trim();
        static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        if (funds.FirstOrDefault(f => Same(f.SchemeCode, n)) is { } byCode) return byCode;
        if (funds.Where(f => Same(f.SchemeName, n) || Same(f.SchemeName.Split(" - ")[0], n)).ToList() is [var exact]) return exact;
        if (funds.Where(f => f.SchemeName.Contains(n, StringComparison.OrdinalIgnoreCase)).ToList() is [var piece]) return piece;

        var asked = FundWords(n);
        var fits = asked.Count == 0 ? [] : funds.Where(f => FundVocabulary(f).IsSupersetOf(asked)).ToList();
        return fits switch
        {
            [var only] => only,
            [] => throw new ArgumentException($"No fund matches '{name}'. Funds: {string.Join("; ", funds.Select(f => f.SchemeName))}."),
            _ => throw new ArgumentException($"'{name}' fits more than one fund: {string.Join("; ", fits.Select(f => f.SchemeName))}. Use the fuller name."),
        };
    }

    private static readonly HashSet<string> GenericFundWords = ["fund", "funds", "the", "a", "an", "of", "and", "scheme", "schemes", "direct", "growth", "plan", "mutual", "mf"];

    /// <summary>Lower-case words and numbers of a name, without the generic words.</summary>
    private static List<string> FundWords(string text) =>
        [.. System.Text.RegularExpressions.Regex.Split(text.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length > 0 && !GenericFundWords.Contains(w)).Distinct()];

    /// <summary>A scheme's name and category words, plus each pair of neighbouring words joined ("mid cap" also as "midcap").</summary>
    private static HashSet<string> FundVocabulary(MutualFundScheme f)
    {
        var words = new HashSet<string>();
        foreach (var part in new[] { f.SchemeName, f.Category })
        {
            var w = FundWords(part ?? "");
            words.UnionWith(w);
            for (var i = 0; i + 1 < w.Count; i++) words.Add(w[i] + w[i + 1]);
        }
        return words;
    }

    private object GetSuggestions()
    {
        var s = SuggestionEngine.Build(portfolio, funds, context?.Returns ?? new Dictionary<int, SchemeReturns>(), simulation, currentYear);
        return new
        {
            s.RiskProfile,
            PortfolioValue = s.PortfolioValue, PortfolioValueText = Inr.Compact(s.PortfolioValue),
            ModelMix = s.ModelMix.Select(m => new { m.AssetClass, m.Percent }),
            FundPicks = s.FundPicks.Select(p => new
            {
                p.AssetClass, TargetPercent = p.TargetPercent, Fund = p.Fund.SchemeName, Riskometer = p.Fund.RiskLevel, ExpenseRatioPercent = p.Fund.ExpenseRatio,
                OneYearReturnPercent = p.OneYearPercent, ThreeYearReturnPercentAYear = p.ThreeYearAnnualPercent, p.FitsProfile, p.Reason,
            }),
            Rebalance = s.Rebalance.Select(m => new
            {
                m.AssetClass, m.CurrentPercent, m.TargetPercent, Action = m.Amount > 0 ? "buy" : "sell",
                Amount = Math.Abs(m.Amount), AmountText = Inr.Format(Math.Abs(m.Amount)), Instrument = m.Instrument?.SchemeName, m.Reason,
            }),
            RebalanceNote = s.RebalanceNote,
            SipPerGoal = s.Sips.Select(g => new
            {
                g.Goal, CurrentSip = g.CurrentSip, CurrentSipText = Inr.Format(g.CurrentSip), RequiredSipFor80Percent = g.RequiredSip,
                RequiredSipText = g.RequiredSip is { } r ? Inr.Format(r) : null, ChancePercentNow = g.ProbabilityPercent, TopUpFund = g.TopUpFund?.SchemeName, g.Advice,
            }),
            Stocks = new
            {
                CeilingPercentOfPortfolio = s.StockCeilingPercent, HeldValue = s.StockValue, Budget = s.StockBudget, BudgetText = Inr.Format(s.StockBudget),
                Picks = s.StockPicks.Select(p => new
                {
                    Company = p.Stock.SchemeName, Sector = p.Stock.Category, Price = p.Stock.Nav, OneYearReturnPercent = p.OneYearPercent,
                    VolatilityPercent = p.VolatilityPercent, p.Shares, p.Amount, AmountText = Inr.Format(p.Amount), p.Reason,
                }),
                Note = s.StockNote,
            },
            Disclaimer = Suggestions.Disclaimer,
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

    /// <summary>
    /// The goal a project_goal call means: its goal_id if that is real, otherwise the one goal whose name shares words
    /// with goal_name, otherwise the client's only goal. Small models often guess an id instead of reading it from
    /// get_portfolio, so a wrong id is not the end of the call.
    /// </summary>
    private Goal FindGoal(JsonElement input)
    {
        if (input.TryGetProperty("goal_id", out var idElement) && idElement.TryGetInt32(out var goalId)
            && portfolio.Goals.FirstOrDefault(g => g.GoalId == goalId) is { } byId)
            return byId;

        if (input.TryGetProperty("goal_name", out var nameElement) && nameElement.ValueKind == JsonValueKind.String)
        {
            var asked = Words(nameElement.GetString());
            var scored = portfolio.Goals.Select(g => (Goal: g, Score: Words(g.Name).Count(w => asked.Any(a => a.StartsWith(w) || w.StartsWith(a)))))
                                        .Where(x => x.Score > 0).OrderByDescending(x => x.Score).ToList();
            if (scored.Count == 1 || scored.Count > 1 && scored[0].Score > scored[1].Score) return scored[0].Goal;
        }

        if (portfolio.Goals.Count == 1 && !input.TryGetProperty("goal_id", out _)) return portfolio.Goals[0];

        throw new ArgumentException(portfolio.Goals.Count == 0
            ? "This client has no saved goals."
            : $"Which goal? {string.Join("; ", portfolio.Goals.Select(g => $"goal_id {g.GoalId} = {g.Name}"))}. "
              + "Call project_goal again with the goal_id of the goal the client asked about.");

        // Lower-case words of four letters or more, without "'s", so "retirement" meets "Retire" and "daughter's" meets "Daughter".
        static List<string> Words(string? text) =>
            [.. System.Text.RegularExpressions.Regex.Split((text ?? "").ToLowerInvariant().Replace("'s", ""), "[^a-z]+")
                .Where(w => w.Length >= 4 && w is not ("goal" or "goals" or "plan" or "fund"))];
    }

    private object ProjectGoal(JsonElement input)
    {
        var goal = FindGoal(input);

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
            TargetInflatedText = Inr.Compact(projection.TargetInflated),
            MedianCorpus = projection.P50,
            MedianCorpusText = Inr.Compact(projection.P50),
            P10Corpus = projection.P10,
            P10CorpusText = Inr.Compact(projection.P10),
            P90Corpus = projection.P90,
            P90CorpusText = Inr.Compact(projection.P90),
            projection.TotalContributed,
            TotalContributedText = Inr.Compact(projection.TotalContributed),
            CorpusSetAsideToday = simInput.CurrentCorpus,
            CorpusSetAsideTodayText = Inr.Compact(simInput.CurrentCorpus),
            CorpusSetAsideMeaning = $"{goal.EarmarkPercent:0}% of the portfolio is set aside for this goal; this is not the whole portfolio.",
            MonthlySipUsed = simInput.MonthlySip,
            MonthlySipUsedText = Inr.Compact(simInput.MonthlySip),
            TargetConfidencePercent = 80,
            RequiredMonthlySipFor80Percent = required,
            RequiredMonthlySipFor80PercentText = required is { } r ? Inr.Compact(r) : null,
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

/// <summary>Deterministic insights for mock mode, used when the local model isn't available.</summary>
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
            if (portfolio.Readiness.IsReadyToInvest)
                insights.Add($"You have no investments yet. Start with a first SIP in a scheme that suits your {portfolio.RiskProfile ?? "risk"} profile.");
        }
        else
        {
            insights.Add($"Your portfolio is worth {Inr.Compact(portfolio.CurrentValue)} against {Inr.Compact(portfolio.TotalInvested)} invested, " +
                         $"an unrealised {(portfolio.Gain >= 0 ? "gain" : "loss")} of {Inr.Compact(Math.Abs(portfolio.Gain))} ({portfolio.GainPercent:0.0}%).");
            if (portfolio.RealizedGain != 0)
                insights.Add($"Redemptions so far have booked a realised {(portfolio.RealizedGain >= 0 ? "gain" : "loss")} of {Inr.Compact(Math.Abs(portfolio.RealizedGain))}.");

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
                insights.Add($"{biggest.SchemeName} is {share:0}% of your portfolio. Spreading across schemes reduces single-scheme risk.");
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

    /// <summary>A deterministic onboarding summary for admins, built only from the saved record.</summary>
    public static string SummariseOnboarding(ClientProfile p, ReadinessResult r, IReadOnlyList<VerificationEvent> history)
    {
        var lines = new List<string>
        {
            $"{p.Client.FullName} ({p.Client.DemoUcc}), {ClientTypes.Label(p.Client.ClientType)} client, is '{OnboardingStatuses.Label(p.Onboarding.Status)}' with {r.Score}% of applicable sections complete.",
        };
        var incomplete = r.Sections.Where(s => s.Applies && !s.IsComplete).ToList();
        if (incomplete.Count > 0) lines.Add("Incomplete: " + string.Join("; ", incomplete.Select(s => $"{s.Label} ({string.Join(", ", s.MissingItems)})")) + ".");
        var changes = r.Sections.Where(s => s.Applies && s.Review.ReviewStatus == ReviewStatuses.ChangesRequired).ToList();
        if (changes.Count > 0) lines.Add("Changes requested: " + string.Join("; ", changes.Select(s => $"{s.Label}: {s.Review.ReviewRemarks}")) + ".");
        var awaiting = r.Sections.Where(s => s.Applies && s.Review.AwaitingClientConfirmation).Select(s => s.Label).ToList();
        if (awaiting.Count > 0) lines.Add("Waiting for the client to confirm assisted changes to: " + string.Join(", ", awaiting) + ".");
        var verified = r.Sections.Count(s => s.Applies && s.Review.ReviewStatus == ReviewStatuses.Verified);
        lines.Add($"{verified} of {r.Sections.Count(s => s.Applies)} applicable sections are verified.");
        var unmet = r.Unmet.Select(c => c.Label).ToList();
        lines.Add(unmet.Count == 0 ? "Every readiness check passes." : "Readiness checks not yet met: " + string.Join(", ", unmet) + ".");
        if (history.Count > 0) lines.Add($"Last activity: {Ui.HistoryLabel(history[0])} on {Ui.When(history[0].CreatedAt)} by {history[0].ActorName}.");
        return string.Join("\n", lines.Select(l => "- " + l));
    }

    /// <summary>The client report in a few lines (brief §14: "client report summaries"), from the server's own figures.</summary>
    public static string SummariseInvestments(PortfolioViewModel p, IReadOnlyList<Transaction> transactions)
    {
        var lines = new List<string>();
        if (p.Holdings.Count == 0) lines.Add("Portfolio: no investments yet.");
        else
        {
            lines.Add($"Portfolio: {Inr.Compact(p.CurrentValue)} across {p.Holdings.Count} schemes, against {Inr.Compact(p.TotalInvested)} invested " +
                      $"(unrealised {(p.Gain < 0 ? "loss" : "gain")} {Inr.Compact(Math.Abs(p.Gain))}, {Math.Abs(p.GainPercent):0.##}%).");
            if (p.RealizedGain != 0) lines.Add($"Realised {(p.RealizedGain < 0 ? "loss" : "gain")} from redemptions: {Inr.Compact(Math.Abs(p.RealizedGain))}.");
            var biggest = p.Holdings.MaxBy(h => h.CurrentValue)!;
            lines.Add($"Largest holding: {biggest.SchemeName}, {Inr.Compact(biggest.CurrentValue)}.");
        }
        var active = p.SipPlans.Where(s => s.Status == SipStatuses.Active).ToList();
        lines.Add(active.Count == 0 ? "No active SIPs." : $"{active.Count} active SIP{(active.Count == 1 ? "" : "s")} totalling {Inr.Format(active.Sum(s => s.MonthlyAmount))} a month.");
        if (transactions.Count > 0)
            lines.Add($"{transactions.Count} transactions, the latest on {Ui.Day(transactions[0].TransactionDate)} ({transactions[0].TransactionType}, {Inr.Format(transactions[0].Amount)}).");
        return string.Join("\n", lines.Select(l => "- " + l));
    }
}

/// <summary>
/// The AI co-pilot. AIWealth Advisor (a local model) reasons over the client's data but gets every figure from
/// <see cref="AdvisorToolbox"/>. When the model isn't running, mock mode (<see cref="RuleBasedInsights"/>) answers.
/// Every request is written to AIAnalysisLogs.
/// </summary>
public sealed class AIService(
    IPortfolioService portfolios,
    IInvestmentRepository investments,
    IClientRepository clients,
    IOnboardingRepository onboarding,
    IAiLogRepository aiLog,
    ISimulationService simulation,
    IChatModel model,
    IOptions<LocalAiOptions> options,
    TimeProvider clock,
    ILogger<AIService> logger,
    IAiPipeline? pipeline = null) : IAIService
{
    private readonly LocalAiOptions _o = options.Value;
    /// <summary>Without an injected pipeline (tests, the evaluation) the standard hooks run without a retriever or trace store.</summary>
    private readonly IAiPipeline _pipeline = pipeline ?? AiPipelineDefaults.Create(null, null, options, clock);

    public const string InsightsQuestion =
        "Review my portfolio and goals with your tools, then give the three to five most important observations, most important first. " +
        "Write each as one short line starting with \"- \".";

    private const string SwitchedOffNote = "Mock mode: the local AI is switched off (LocalAi:Enabled is false), so these are rule-based observations:";
    private const string NotRunningNote = "Mock mode: AIWealth Advisor isn't running (start it with LocalAI\\start-ai.ps1), so these are rule-based observations:";
    private const string SwitchedOffAnswerNote = "Mock mode: the local AI is switched off (LocalAi:Enabled is false), so this answer comes from the simulator's rules.";
    private const string NotRunningAnswerNote = "Mock mode: AIWealth Advisor isn't running (start it with LocalAI\\start-ai.ps1), so this answer comes from the simulator's rules.";
    private const string FailedChecksNote = "The assistant's answer didn't pass the checks, so this answer comes from the simulator's rules.";

    public bool IsConfigured => _o.Enabled && !string.IsNullOrWhiteSpace(_o.Model);

    public async Task<bool> IsAvailableAsync(CancellationToken ct = default) => IsConfigured && await model.IsAvailableAsync(ct);

    public async Task<AdvisorReply> GetInsightsAsync(int clientId, int userId, CancellationToken ct = default, AiCaller? caller = null)
    {
        var watch = Stopwatch.StartNew();
        var portfolio = await LoadAsync(clientId);
        var c = await ToolContextAsync(AiFeatures.Insights, portfolio, caller ?? new AiCaller(userId, Roles.Client, clientId), InsightsQuestion, [], ct);
        await _pipeline.RunAsync(c,
            async (ctx, t) =>
            {
                if (!IsConfigured) { RulesNotesInto(ctx, portfolio, SwitchedOffNote); return; }
                await ToolLoopAsync(ctx, portfolio, t, onUnavailable: () => { RulesNotesInto(ctx, portfolio, NotRunningNote); return Task.CompletedTask; });
            },
            (ctx, _) => { RulesNotesInto(ctx, portfolio, FailedChecksNote.Replace("this answer comes", "these notes come")); return Task.CompletedTask; }, ct);
        var reply = ToReply(c);
        await LogAsync(AiFeatures.Insights, userId, clientId, null, reply, watch);
        return reply;
    }

    public async Task<AdvisorReply> AskAsync(int clientId, int userId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default, AiCaller? caller = null)
    {
        var watch = Stopwatch.StartNew();
        var portfolio = await LoadAsync(clientId);
        var c = await ToolContextAsync(AiFeatures.ClientAssistant, portfolio, caller ?? new AiCaller(userId, Roles.Client, clientId), question, history, ct);
        await _pipeline.RunAsync(c,
            async (ctx, t) =>
            {
                if (!IsConfigured) { await RulesAnswerIntoAsync(ctx, portfolio, SwitchedOffAnswerNote, t); return; }
                await ToolLoopAsync(ctx, portfolio, t, onUnavailable: () => RulesAnswerIntoAsync(ctx, portfolio, NotRunningAnswerNote, t));
            },
            (ctx, t) => RulesAnswerIntoAsync(ctx, portfolio, FailedChecksNote, t), ct);
        var reply = ToReply(c);
        await LogAsync(AiFeatures.ClientAssistant, userId, clientId, c.QuestionForLog, reply, watch);
        return reply;
    }

    public async Task<AdvisorReply> SummariseClientAsync(int clientId, int adminUserId, CancellationToken ct = default, AiCaller? caller = null)
    {
        var watch = Stopwatch.StartNew();
        var profile = await clients.GetProfileAsync(clientId) ?? throw new InvalidOperationException($"Client {clientId} not found.");
        var c = new AiRequestContext
        {
            Feature = AiFeatures.AdminSummary, Caller = caller ?? new AiCaller(adminUserId, Roles.Admin, null), ClientId = clientId,
            Question = "Summarise this client's onboarding.",
        };
        string summary = "";
        await _pipeline.RunAsync(c,
            async (ctx, t) =>
            {
                var readiness = ReadinessService.Evaluate(profile, IndiaTime.Today(clock));
                var history = await onboarding.GetHistoryAsync(clientId);
                summary = RuleBasedInsights.SummariseOnboarding(profile, readiness, history);
                // Once a client can invest (or still holds units after being sent back to review), the summary covers the report too.
                if (profile.Onboarding.Status == OnboardingStatuses.InvestmentReady || await investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: 1), t) is { Count: > 0 })
                {
                    var portfolio = await LoadAsync(clientId);
                    var transactions = await investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: 500), t);
                    summary += "\n" + RuleBasedInsights.SummariseInvestments(portfolio, transactions);
                }
                ctx.RawOutput = summary;   // the facts the briefing may use; the numeric grounding hook checks against them
                if (!IsConfigured) { ctx.Answer = summary; ctx.Source = "rules"; return; }
                // The model only rewrites the facts below into a short briefing. It gets no tools, so it can't change anything.
                List<ChatMessage> messages =
                [
                    new("system", """
                        You write short briefings for an operations admin in an educational mutual-fund simulator.
                        Rules: use only the facts given; don't add numbers; never say the client is approved or verified unless the facts say so;
                        you can't approve anything, so end with the next action the admin should take. At most 120 words, as lines starting with "- ".
                        """),
                    new("user", "Summarise this client's onboarding and investments for me. Facts from the system:\n" + summary),
                ];
                try
                {
                    var answer = await model.ChatAsync(messages, [], t);
                    ctx.Answer = answer.Content.Trim().Length > 0 ? answer.Content.Trim() : summary;
                    ctx.Source = "local";
                    ctx.ModelName = model.ModelName;
                }
                catch (LocalModelUnavailableException ex)
                {
                    logger.LogWarning(ex, "Local AI unavailable for an admin summary");
                    ctx.Answer = summary;
                    ctx.Source = "rules";
                }
            },
            (ctx, _) => { ctx.Answer = summary; ctx.Source = "rules"; ctx.UnverifiedFigures = []; return Task.CompletedTask; }, ct);
        var reply = ToReply(c) with
        {
            ToolCalls = c.Source == "local" ? [new ToolCallRecord("get_onboarding_record", "{}", summary, false)] : [],
        };
        await LogAsync(AiFeatures.AdminSummary, adminUserId, clientId, "Summarise this client's onboarding.", reply, watch);
        return reply;
    }

    public async Task<AdvisorReply> LearnAsync(int clientId, int userId, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct = default, AiCaller? caller = null,
        string mode = Tutor.LearnModes.Ask, string? level = null)
    {
        mode = Tutor.LearnModes.All.Contains(mode) ? mode : Tutor.LearnModes.Ask;
        var c = new AiRequestContext
        {
            Feature = AiFeaturesExt.Learn, Caller = caller ?? new AiCaller(userId, Roles.Client, clientId), ClientId = clientId,
            Question = question, LearnMode = mode, QuizLevel = Tutor.TutorPrompts.Levels.Contains(level) ? level! : "understand",
            // Quizzes and tutoring are single-turn, as the tutor was trained; only cited answers see the conversation.
            History = mode == Tutor.LearnModes.Ask ? [.. ChatHistory.Sanitize(history)] : [],
        };
        if (mode != Tutor.LearnModes.Ask)
        {
            await _pipeline.RunAsync(c, GenerateTutorAsync,
                (ctx, _) =>
                {
                    ctx.Quiz = null;
                    ctx.Answer = ctx.Route == AiRoutes.Quiz
                        ? "I couldn't write a quiz question I could check against the knowledge base. Try another topic, or ask about it instead."
                        : "I couldn't form a guiding question I could check. Try rephrasing, or switch to Ask for a cited answer.";
                    return Task.CompletedTask;
                }, ct);
            return ToReply(c);
        }
        await _pipeline.RunAsync(c, GenerateCitedAsync,
            (ctx, _) =>
            {
                // A reply whose citations can't be checked is never shown; say why instead of guessing.
                ctx.Answer = GroundedAnswers.AbstainText + " I found passages, but couldn't write an answer that I could check against them.";
                ctx.Validation = null;
                return Task.CompletedTask;
            }, ct);
        return ToReply(c);   // logged in the trace (AiTraces); AIAnalysisLogs keeps the three original features
    }

    /// <summary>Generation for the knowledge route: no evidence means an abstention without calling the model; otherwise
    /// the tutor (or main) model answers in the cited JSON schema; with no model, the extractive answer.</summary>
    private async Task GenerateCitedAsync(AiRequestContext c, CancellationToken ct)
    {
        var sources = c.Retrieval?.Sources ?? [];
        if (sources.Count == 0)
        {
            c.RawOutput = JsonSerializer.Serialize(new CitedReply { Abstain = true, Missing = c.Retrieval?.DegradedReason ?? "No passage in the knowledge base matched the question." });
            c.Source = "pipeline";
            return;
        }
        if (IsConfigured)
        {
            var useModel = await TutorModelAsync(c, ct);
            try
            {
                var reply = await model.ChatAsync(GroundedAnswers.Messages(c.QuestionForModel, sources), [], new ChatRequestOptions(Model: useModel, JsonSchema: GroundedAnswers.JsonSchema), ct);
                c.RawOutput = reply.Content;
                c.Source = "local";
                c.ModelName = useModel;
                return;
            }
            catch (LocalModelUnavailableException ex)
            {
                logger.LogWarning(ex, "Local AI unavailable for a cited answer; using the extractive answer");
            }
        }
        c.RawOutput = JsonSerializer.Serialize(GroundedAnswers.Extractive(c.QuestionForModel, sources));
        c.Source = "extractive";
        c.Notes.Add("The language model isn't running, so the answer quotes the best-matching passages word for word.");
    }

    /// <summary>Generation for quizzes and tutoring: the tutor's trained prompts (Services/Tutor/TutorPrompts.cs) over the
    /// retrieved passages. No evidence, or no model, means no quiz or question is invented.</summary>
    private async Task GenerateTutorAsync(AiRequestContext c, CancellationToken ct)
    {
        var sources = c.Retrieval?.Sources ?? [];
        if (sources.Count == 0)
        {
            Withhold(c, GroundedAnswers.AbstainText + " " + (c.Retrieval?.DegradedReason ?? "No passage in the knowledge base matched that topic."), needsModel: false);
            return;
        }
        if (!IsConfigured)
        {
            Withhold(c, "The local AI is switched off, so I can't write that now.", needsModel: true);
            return;
        }
        var useModel = await TutorModelAsync(c, ct);
        var quiz = c.Route == AiRoutes.Quiz;
        var request = quiz ? $"Write one {c.QuizLevel}-level multiple-choice question about {c.QuestionForModel.Trim().TrimEnd('?', '.')}." : $"Learner: {c.QuestionForModel.Trim()}";
        IReadOnlyList<ChatMessage> messages = [new("system", quiz ? Tutor.TutorPrompts.Quiz : Tutor.TutorPrompts.Socratic), new("user", Tutor.TutorPrompts.SourcesBlock(sources, request))];
        try
        {
            var reply = await model.ChatAsync(messages, [], new ChatRequestOptions(Model: useModel, JsonSchema: quiz ? Tutor.TutorPrompts.QuizJsonSchema : null), ct);
            c.RawOutput = reply.Content;
            c.Answer = quiz ? "" : reply.Content.Trim();
            c.Source = "local";
            c.ModelName = useModel;
        }
        catch (LocalModelUnavailableException ex)
        {
            logger.LogWarning(ex, "Local AI unavailable for a quiz or tutoring reply");
            Withhold(c, "The local AI isn't running, so I can't write that now.", needsModel: true);
        }
    }

    private static void Withhold(AiRequestContext c, string answer, bool needsModel)
    {
        c.Outcome = AiOutcomes.Abstained;
        c.Source = "pipeline";
        c.Answer = answer;
        if (needsModel) c.Notes.Add("A quiz or a guiding question needs the language model; Ask mode still quotes the passages.");
    }

    /// <summary>The model for a learning-assistant request: for Socratic tutoring the Socratic model when one is set and
    /// installed; otherwise the tutor model when it's set and installed; otherwise the main model. Each fallback is noted.</summary>
    private async Task<string> TutorModelAsync(AiRequestContext c, CancellationToken ct)
    {
        if (c.Route == AiRoutes.Socratic && !string.IsNullOrWhiteSpace(_o.SocraticModel))
        {
            if (await model.IsModelAvailableAsync(_o.SocraticModel, ct)) return _o.SocraticModel;
            c.Notes.Add($"The Socratic model {_o.SocraticModel} isn't installed, so the tutor model answered.");
        }
        if (string.IsNullOrWhiteSpace(_o.TutorModel)) return _o.Model;
        if (await model.IsModelAvailableAsync(_o.TutorModel, ct)) return _o.TutorModel;
        c.Notes.Add($"The tutor model {_o.TutorModel} isn't installed, so {_o.Model} answered.");
        return _o.Model;
    }

    private async Task<PortfolioViewModel> LoadAsync(int clientId) =>
        await portfolios.GetPortfolioAsync(clientId) ?? throw new InvalidOperationException($"Client {clientId} not found.");

    private async Task<AiRequestContext> ToolContextAsync(string feature, PortfolioViewModel portfolio, AiCaller caller, string question, IReadOnlyList<ChatTurn> history, CancellationToken ct)
    {
        var toolbox = await ToolboxAsync(portfolio, ct);
        return new AiRequestContext
        {
            Feature = feature, Caller = caller, ClientId = portfolio.ClientId,
            ClientCanInvest = portfolio.OnboardingStatus == OnboardingStatuses.InvestmentReady,
            Question = question, History = [.. ChatHistory.Sanitize(history)],
            Toolbox = toolbox, AllowedTools = toolbox.Definitions, ClientGoals = portfolio.Goals.ToDictionary(g => g.GoalId, g => g.Name),
        };
    }

    /// <summary>The system prompt is written for a small model: numbered rules and an explicit tool guide.</summary>
    public string SystemPrompt(PortfolioViewModel portfolio) => $"""
        You are AIWealth Advisor, the AI assistant in AI Wealth Simulator, an educational mutual-fund simulator for Indian investors.
        You are helping {portfolio.ClientName} (risk profile: {portfolio.RiskProfile ?? "not assessed yet"}). Today is {clock.GetUtcNow():d MMMM yyyy}.

        Rules:
        1. Every ₹ amount and every % you write must come from a tool result in this conversation. Never calculate or guess numbers.
        2. Choose tools like this:
           - portfolio value, invested amount, gains, holdings, SIP plans, which scheme gained most, list of goals: get_portfolio
           - past transactions, purchases, redemptions, what was bought when: get_transactions
           - why a holding's value changed, past returns of a scheme: scheme_performance
           - onboarding, "is anything pending", what to do next: get_onboarding_status
           - "what if I invest X a month for N years at Y% return" (the client gives a return): sip_calculator
           - "what if I invest X a month for N years" (no return given): simulate_sip
           - chance of reaching a saved goal, or the SIP it needs: project_goal (goal_id from get_portfolio, or goal_name with the client's words for the goal)
           - risk, volatility, concentration, category exposure: risk_metrics
           - a market crash or shock: stress_test
           - comparing two or three schemes: compare_funds
           - "what is" or "explain" an investing idea: lookup_knowledge
           - "what should I buy or invest in", "which fund or stock suits me", "should I rebalance", "how much SIP should I do": get_suggestions
        3. All NAVs and returns are synthetic demo data. Say so when you quote a past return.
        4. Write money as ₹ with L (lakh) or Cr (crore), for example ₹5.08 L. When a tool gives a field ending in _text, copy it exactly.
        5. Answer only what was asked, in under 150 words, in short sentences or lines starting with "- ". Don't list every holding unless asked.
        6. Use each figure with the meaning its field name gives. Read any field ending in _meaning before describing a number.
        7. This is a learning simulator, not investment advice, and you can't place orders or change anything. If you suggest an action, say so once.
        """;

    private async Task<AdvisorToolbox> ToolboxAsync(PortfolioViewModel portfolio, CancellationToken ct)
    {
        var funds = await investments.GetSchemesAsync(ct: ct);
        var context = await BuildContextAsync(investments, portfolio.ClientId, funds, ct);
        return new AdvisorToolbox(portfolio, funds, simulation, IndiaTime.Today(clock).Year, context);
    }

    /// <summary>
    /// Mock mode for a question: <see cref="RulesAssistant"/> answers it from the same tools the model would use; if it
    /// can't tell what was asked, the general portfolio notes and a list of what it can answer.
    /// </summary>
    private Task RulesAnswerIntoAsync(AiRequestContext c, PortfolioViewModel portfolio, string note, CancellationToken ct)
    {
        var toolbox = c.Toolbox!;
        var trimmed = c.QuestionForModel.Length > 1000 ? c.QuestionForModel[..1000] : c.QuestionForModel;
        c.Source = "rules";
        c.ModelName = null;
        if (RulesAssistant.Answer(toolbox, portfolio, trimmed) is { } answer)
        {
            c.Answer = note + "\n" + answer;
            return Task.CompletedTask;
        }
        RulesNotesInto(c, portfolio, note.Replace("this answer comes", "these notes come"));
        c.Answer += "\n\n" + RulesAssistant.WhatICanAnswer;
        return Task.CompletedTask;
    }

    private void RulesNotesInto(AiRequestContext c, PortfolioViewModel portfolio, string? note)
    {
        var reply = RulesReply(portfolio, note);
        c.Answer = reply.Text;
        c.Source = "rules";
        c.ModelName = null;
    }

    /// <summary>The model's tool loop. Before each tool call the pipeline's tool hooks decide whether it may run; a
    /// blocked call isn't executed and the model gets the reason as the tool's error.</summary>
    private async Task ToolLoopAsync(AiRequestContext c, PortfolioViewModel portfolio, CancellationToken ct, Func<Task> onUnavailable)
    {
        var toolbox = c.Toolbox!;
        List<ChatMessage> messages = [new("system", SystemPrompt(portfolio))];
        messages.AddRange(c.History.Select(t => new ChatMessage(t.Role, t.Text)));
        messages.Add(new ChatMessage("user", c.QuestionForModel.Length > 1000 ? c.QuestionForModel[..1000] : c.QuestionForModel));
        c.Source = "local";
        c.ModelName = model.ModelName;
        try
        {
            for (var round = 0; round < _o.MaxToolRounds; round++)
            {
                var reply = await model.ChatAsync(messages, c.AllowedTools, ct);

                // A cut-off reply may hold a half-written tool call, so never run its tools.
                if (reply.Truncated) { c.Answer = reply.Content.Trim() + "\n\n(The answer was cut short. Ask for less detail.)"; return; }

                if (reply.ToolCalls.Count == 0)
                {
                    // An empty reply stays empty: the OutputSchema hook blocks it and the fallback answers from the rules.
                    c.Answer = reply.Content.Trim();
                    return;
                }

                messages.Add(new ChatMessage("assistant", reply.Content, reply.ToolCalls));
                foreach (var call in reply.ToolCalls)
                {
                    var (allowed, reason) = await _pipeline.CheckToolAsync(c, call, ct);
                    var output = allowed ? toolbox.Execute(call.Name, call.ArgumentsJson).Output
                                         : JsonSerializer.Serialize(new { error = "This call was refused by the tool policy: " + reason });
                    messages.Add(new ChatMessage("tool", output, ToolName: call.Name));
                }
            }
            c.Answer = "AIWealth Advisor stopped after the maximum number of calculations. Try a narrower question.";
        }
        catch (LocalModelUnavailableException ex)
        {
            logger.LogWarning(ex, "Local AI unavailable");
            await onUnavailable();
        }
    }

    /// <summary>The reply the browser gets, built from what the pipeline did.</summary>
    private static AdvisorReply ToReply(AiRequestContext c) => new(
        c.Answer, c.Source, c.Toolbox?.Calls ?? [], c.Source == "local" ? c.ModelName : null, c.UnverifiedFigures,
        c.Validation is { Accepted: true } v ? [.. v.Citations.Where(x => x.Valid).GroupBy(x => x.Label).Select(g => g.First())]
            : c.Route is AiRoutes.Quiz or AiRoutes.Socratic && c.Outcome == AiOutcomes.Answered && c.Retrieval is { } r
                ? Tutor.Tutoring.Sources(r.Sources, c.Quiz is { } q ? q.Options[q.AnswerIndex] + " " + q.Explanation : c.Answer + " " + c.QuestionForModel)
                : null,
        c.TraceId, c.Outcome, c.Route, c.Notes.Count > 0 ? c.Notes : null, c.Outcome == AiOutcomes.Answered ? c.Quiz : null);

    /// <summary>The ledger and each scheme's returns, worked out from the NAV history for the tools.</summary>
    public static async Task<AdvisorContext> BuildContextAsync(IInvestmentRepository investments, int clientId, IReadOnlyList<MutualFundScheme> funds, CancellationToken ct = default)
    {
        var transactions = await investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: 200), ct);
        return new AdvisorContext(transactions, await PortfolioService.ReturnsAsync(investments, funds, ct));
    }

    private AdvisorReply RulesReply(PortfolioViewModel portfolio, string? note)
    {
        var allocation = portfolio.Allocation.Count == 0 ? GoalPlanner.ModelAllocation(portfolio.RiskProfile) : portfolio.Allocation;
        var assumptions = simulation.AssumptionsFor(allocation);
        var year = IndiaTime.Today(clock).Year;
        var plans = portfolio.Goals
            .Select(g => (g, simulation.ProjectGoal(GoalPlanner.BuildInput(g, portfolio.CurrentValue, assumptions, new WhatIf(), year))))
            .ToList();
        var bullets = string.Join("\n", RuleBasedInsights.Generate(portfolio, plans).Select(l => "- " + l));
        return new AdvisorReply(note is null ? bullets : note + "\n" + bullets, "rules", [], UnverifiedFigures: []);
    }

    private async Task LogAsync(string feature, int userId, int clientId, string? question, AdvisorReply reply, Stopwatch watch)
    {
        try
        {
            await aiLog.AddAsync(new AiLogEntry
            {
                UserId = userId, ClientId = clientId, Feature = feature,
                Mode = reply.Source == "local" ? AiModes.LocalModel : AiModes.Mock, ModelName = reply.Model,
                Question = question, Answer = reply.Text, ToolsUsed = string.Join(",", reply.ToolCalls.Select(c => c.Name).Distinct()),
                UnverifiedFigures = reply.UnverifiedFigures?.Count ?? 0, DurationMs = (int)watch.ElapsedMilliseconds,
                CreatedAt = clock.GetUtcNow().UtcDateTime,
            });
        }
        catch (Exception ex)
        {
            // The answer matters more than its log line; never fail the reply because logging failed.
            logger.LogWarning(ex, "Could not write the AI log");
        }
    }
}
