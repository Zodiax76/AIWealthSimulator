using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

/// <summary>A fund for one slice of the model mix for the client's risk profile.</summary>
public record FundPick(string AssetClass, decimal TargetPercent, MutualFundScheme Fund, decimal? OneYearPercent, decimal? ThreeYearAnnualPercent, bool FitsProfile, string Reason);

/// <summary>One rebalancing move: a positive amount means buy, a negative amount means sell.</summary>
public record RebalanceMove(string AssetClass, decimal CurrentPercent, decimal TargetPercent, decimal Amount, MutualFundScheme? Instrument, string Reason);

public record SipSuggestion(int GoalId, string Goal, decimal CurrentSip, decimal? RequiredSip, double ProbabilityPercent, MutualFundScheme? TopUpFund, string Advice);

public record StockPick(MutualFundScheme Stock, decimal? OneYearPercent, decimal VolatilityPercent, int Shares, decimal Amount, string Reason);

public sealed class Suggestions
{
    public const string Disclaimer =
        "Educational suggestions from simple rules applied to synthetic data: your risk profile's model mix, cost, past synthetic returns and " +
        "the goal simulations. They are not investment advice, and past returns don't predict future ones.";

    public string? RiskProfile { get; init; }
    public decimal PortfolioValue { get; init; }
    public IReadOnlyList<AllocationSlice> ModelMix { get; init; } = [];
    public IReadOnlyList<FundPick> FundPicks { get; init; } = [];
    public IReadOnlyList<RebalanceMove> Rebalance { get; init; } = [];
    public string RebalanceNote { get; init; } = "";
    public IReadOnlyList<SipSuggestion> Sips { get; init; } = [];
    public decimal StockCeilingPercent { get; init; }
    public decimal StockValue { get; init; }
    public decimal StockBudget { get; init; }
    public IReadOnlyList<StockPick> StockPicks { get; init; } = [];
    public string StockNote { get; init; } = "";
}

/// <summary>
/// Works out the AI suggestions with fixed, explainable rules (never the language model, which only explains them):
/// <list type="number">
/// <item>Fund picks: for each asset class in the model mix for the risk profile, the cheapest well-performing fund whose
/// riskometer the profile allows (score = 3-year return a year, or 1-year, minus the expense ratio).</item>
/// <item>Rebalancing: any asset class more than 5 percentage points away from the model mix gets a buy or sell, in rupees.</item>
/// <item>SIP per goal: the monthly SIP the Monte Carlo simulation needs for an 80% chance, against the current one.</item>
/// <item>Stocks: only for Growth (up to 10% of the portfolio) and Aggressive (20%) profiles, whose riskometer allows
/// "Very High"; up to three companies from sectors not already held, ranked by 1-year return per unit of volatility.</item>
/// </list>
/// </summary>
public static class SuggestionEngine
{
    public const decimal RebalanceBand = 5;
    public const int MaxStockPicks = 3;

    public static decimal StockCeiling(string? profile) => profile switch
    {
        RiskProfiles.Aggressive => 20,
        RiskProfiles.Growth => 10,
        _ => 0,
    };

    public static Suggestions Build(PortfolioViewModel portfolio, IReadOnlyList<MutualFundScheme> catalogue, IReadOnlyDictionary<int, SchemeReturns> returns,
        ISimulationService simulation, int currentYear)
    {
        var profile = portfolio.RiskProfile;
        var model = GoalPlanner.ModelAllocation(profile).Where(s => s.Percent > 0).ToList();
        var funds = catalogue.Where(s => !s.IsStock && s.IsActive).ToList();
        var total = portfolio.CurrentValue;

        var picks = profile is null ? [] : model.Select(slice => PickFund(slice, funds, returns, profile)).OfType<FundPick>().ToList();
        MutualFundScheme? PickFor(string assetClass) => picks.FirstOrDefault(p => p.AssetClass == assetClass)?.Fund;

        // ---- rebalancing ----
        List<RebalanceMove> moves = [];
        string rebalanceNote;
        if (profile is null) rebalanceNote = "Take the risk questionnaire first: the suggestions follow the model mix for your risk profile.";
        else if (total <= 0) rebalanceNote = "You have no investments yet, so there is nothing to rebalance. Start with the fund picks above.";
        else
        {
            var current = portfolio.Holdings.GroupBy(h => h.AssetClass).ToDictionary(g => g.Key, g => g.Sum(h => h.CurrentValue));
            foreach (var assetClass in model.Select(s => s.AssetClass).Union(current.Keys))
            {
                var target = model.FirstOrDefault(s => s.AssetClass == assetClass)?.Percent ?? 0;
                var now = Math.Round(current.GetValueOrDefault(assetClass) / total * 100, 1);
                var gap = target - now;
                if (Math.Abs(gap) < RebalanceBand) continue;
                var amount = Math.Round(gap / 100 * total / 100, 0) * 100;   // to the nearest ₹100
                if (amount == 0) continue;
                var instrument = amount > 0
                    ? PickFor(assetClass)
                    : funds.Concat(catalogue.Where(s => s.IsStock)).FirstOrDefault(s => s.SchemeId == portfolio.Holdings.Where(h => h.AssetClass == assetClass).MaxBy(h => h.CurrentValue)?.SchemeId);
                moves.Add(new RebalanceMove(assetClass, now, target, amount, instrument, amount > 0
                    ? $"{assetClass} is {now:0.#}% of your portfolio against {target:0.#}% in the {profile} model mix."
                    : $"{assetClass} is {now:0.#}% of your portfolio, above the {target:0.#}% in the {profile} model mix."));
            }
            var net = moves.Sum(m => m.Amount);
            rebalanceNote = moves.Count == 0
                ? $"Every asset class is within {RebalanceBand:0} percentage points of the {profile} model mix, so no rebalancing is needed."
                : $"Moves that bring each asset class back within {RebalanceBand:0} points of the {profile} model mix. " +
                  (net > 0 ? $"Together they need {Inr.Format(net)} of new money. " : net < 0 ? $"Together they free {Inr.Format(-net)} to keep or reinvest. " : "") +
                  "Selling can mean tax and exit loads in real life.";
        }

        // ---- SIP per goal ----
        var allocation = portfolio.Allocation.Count == 0 ? GoalPlanner.ModelAllocation(profile) : portfolio.Allocation;
        var assumptions = simulation.AssumptionsFor(allocation);
        var topUpFund = PickFor("Equity") is { } eq && RiskProfiler.IsSuitable(profile, eq.RiskLevel) ? eq : PickFor("Hybrid") ?? PickFor("Equity");
        var sips = portfolio.Goals.Select(goal =>
        {
            var input = GoalPlanner.BuildInput(goal, total, assumptions, new WhatIf(), currentYear);
            var chance = Math.Round(simulation.ProjectGoal(input).Probability * 100, 1);
            decimal? required;
            try { required = Math.Ceiling(simulation.RequiredMonthlySip(input) / 500) * 500; }
            catch (InvalidOperationException) { required = null; }
            var advice = required is null
                ? $"No SIP within the simulator's range reaches an 80% chance by {goal.TargetYear}. A later target year or a smaller target would."
                : required > goal.MonthlySip
                    ? $"Raise the SIP from {Inr.Format(goal.MonthlySip)} to about {Inr.Format(required.Value)} a month (+{Inr.Format(required.Value - goal.MonthlySip)}) for an 80% chance, up from {chance:0.#}% now."
                    : $"On track: the current {Inr.Format(goal.MonthlySip)} a month already gives a {chance:0.#}% chance; about {Inr.Format(required.Value)} would still give 80%.";
            return new SipSuggestion(goal.GoalId, goal.Name, goal.MonthlySip, required, chance, required > goal.MonthlySip ? topUpFund : null, advice);
        }).ToList();

        // ---- stocks ----
        var ceiling = StockCeiling(profile);
        var stockValue = portfolio.Holdings.Where(h => h.IsStock).Sum(h => h.CurrentValue);
        var budget = Math.Max(0, Math.Round(total * ceiling / 100 - stockValue, 0));
        List<StockPick> stockPicks = [];
        string stockNote;
        if (ceiling == 0)
            stockNote = profile is null
                ? "Take the risk questionnaire first. Direct shares only suit Growth and Aggressive profiles."
                : $"Direct shares don't suit a {profile} profile: their riskometer is Very High, above your profile's limit, and one company can fall much further than a fund. The diversified funds above cover your equity share instead.";
        else if (total <= 0)
            stockNote = $"A {profile} profile can hold up to {ceiling:0}% of the portfolio in direct shares. Build the fund portfolio first; the budget grows with it.";
        else if (budget < 1000)
            stockNote = $"You already hold {Inr.Format(stockValue)} in shares, close to the {ceiling:0}% limit for a {profile} profile, so no more are suggested.";
        else
        {
            var heldSectors = portfolio.Holdings.Where(h => h.IsStock).Select(h => h.Category).ToHashSet();
            // Only companies that rose over the past year, best return for the risk first, one per new sector.
            var candidates = catalogue.Where(s => s.IsStock && s.IsActive && !heldSectors.Contains(s.Category))
                .Select(s => (Stock: s, OneYear: returns.GetValueOrDefault(s.SchemeId)?.OneYearPercent))
                .Where(x => x.OneYear is > 0 && x.Stock.Nav > 0)
                .OrderByDescending(x => x.OneYear!.Value / Math.Max(1, x.Stock.SimulatedVolatilityPercent))
                .DistinctBy(x => x.Stock.Category)
                .Take(MaxStockPicks)
                .ToList();
            var each = candidates.Count == 0 ? 0 : budget / candidates.Count;   // fewer picks share the whole budget
            stockPicks = candidates
                .Select(x => (x.Stock, x.OneYear, Shares: (int)Math.Floor(each / x.Stock.Nav)))
                .Where(x => x.Shares >= 1)
                .Take(MaxStockPicks)
                .Select(x => new StockPick(x.Stock, x.OneYear, x.Stock.SimulatedVolatilityPercent, x.Shares, Math.Round(x.Shares * x.Stock.Nav, 2),
                    $"{x.OneYear:0.#}% over the past year for a {x.Stock.SimulatedVolatilityPercent:0}% volatility: among the best return for its risk, and {x.Stock.Category} isn't in your portfolio yet."))
                .ToList();
            stockNote = $"A {profile} profile can hold up to {ceiling:0}% of the portfolio ({Inr.Format(Math.Round(total * ceiling / 100, 0))}) in direct shares; " +
                        $"you hold {Inr.Format(stockValue)}, leaving {Inr.Format(budget)}, split across companies in different sectors.";
        }

        return new Suggestions
        {
            RiskProfile = profile, PortfolioValue = total, ModelMix = model, FundPicks = picks, Rebalance = moves, RebalanceNote = rebalanceNote,
            Sips = sips, StockCeilingPercent = ceiling, StockValue = stockValue, StockBudget = budget, StockPicks = stockPicks, StockNote = stockNote,
        };
    }

    public static bool HasLockIn(MutualFundScheme f) =>
        f.ExitLoad.Contains("lock-in", StringComparison.OrdinalIgnoreCase) || f.Category == "ELSS" || f.SchemeName.Contains("ELSS", StringComparison.Ordinal);

    private static FundPick? PickFund(AllocationSlice slice, List<MutualFundScheme> funds, IReadOnlyDictionary<int, SchemeReturns> returns, string profile)
    {
        // A lock-in fund (ELSS) is a tax product, not an everyday pick: money in it can't be taken out for three years.
        var inClass = funds.Where(f => f.AssetClass == slice.AssetClass && !HasLockIn(f)).ToList();
        if (inClass.Count == 0) return null;
        var suitable = inClass.Where(f => RiskProfiler.IsSuitable(profile, f.RiskLevel)).ToList();
        // When nothing in the class fits the profile, the least risky fund is shown, and it says so.
        var candidates = suitable.Count > 0 ? suitable : inClass.GroupBy(f => Array.IndexOf(RiskLevels.Ordered, f.RiskLevel)).MinBy(g => g.Key)!.ToList();
        var best = candidates
            .Select(f => (Fund: f, R: returns.GetValueOrDefault(f.SchemeId)))
            .OrderByDescending(x => (x.R?.ThreeYearAnnualPercent ?? x.R?.OneYearPercent ?? 0) - x.Fund.ExpenseRatio)
            .ThenBy(x => x.Fund.ExpenseRatio)
            .First();
        var fits = suitable.Count > 0;
        var track = best.R?.ThreeYearAnnualPercent is { } three ? $"{three:0.#}% a year over 3 years" : best.R?.OneYearPercent is { } one ? $"{one:0.#}% over the past year" : "no return history yet";
        var reason = $"Best return after costs in {slice.AssetClass} ({track}, synthetic) with a {best.Fund.ExpenseRatio:0.00}% expense ratio. " +
                     (fits ? $"Its riskometer ({best.Fund.RiskLevel}) fits a {profile} profile."
                           : $"Its riskometer ({best.Fund.RiskLevel}) is above a {profile} profile's limit, as is every {slice.AssetClass} fund here, so buying it needs the risk tick.");
        return new FundPick(slice.AssetClass, slice.Percent, best.Fund, best.R?.OneYearPercent, best.R?.ThreeYearAnnualPercent, fits, reason);
    }
}
