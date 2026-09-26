using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public interface ISimulationService
{
    PortfolioAssumptions AssumptionsFor(IEnumerable<AllocationSlice> allocation);
    GoalProjection ProjectGoal(GoalSimulationInput input);
    decimal RequiredMonthlySip(GoalSimulationInput input, double confidence = 0.8);
    StressResult StressTest(IEnumerable<PortfolioHolding> holdings, string scenario);
}

/// <summary>Inputs for one goal. Percentages are whole numbers (12 means 12%).</summary>
public record GoalSimulationInput(
    decimal CurrentCorpus,
    decimal MonthlySip,
    double AnnualStepUpPercent,
    int Years,
    double ExpectedReturnPercent,
    double VolatilityPercent,
    decimal TargetAmountToday,
    double InflationPercent,
    int Paths = 2000,
    int Seed = 20260925);

public record GoalProjection(
    double Probability,
    decimal TargetInflated,
    decimal P10,
    decimal P50,
    decimal P90,
    decimal TotalContributed,
    IReadOnlyList<YearBand> Years);

public record YearBand(int Year, decimal P10, decimal P25, decimal P50, decimal P75, decimal P90);

public record PortfolioAssumptions(double ExpectedReturnPercent, double VolatilityPercent);

public record StressResult(string Scenario, string Description, decimal ValueBefore, decimal Impact, decimal ValueAfter, IReadOnlyList<StressLine> Lines);

public record StressLine(string AssetClass, decimal ShockPercent, decimal Impact);

public record StressScenario(string Key, string Description, IReadOnlyDictionary<string, decimal> ShockPercent);

/// <summary>Adjustments a user tries on top of a goal's saved plan.</summary>
public record WhatIf(decimal ExtraMonthlySip = 0, double ReturnHaircutPercent = 0, bool UseModelAllocation = false);

/// <summary>Turns a saved goal plus the client's portfolio into simulator input.</summary>
public static class GoalPlanner
{
    private static AllocationSlice[] Mix(decimal equity, decimal hybrid, decimal debt, decimal gold, decimal liquid) =>
    [
        new("Equity", equity, equity), new("Hybrid", hybrid, hybrid), new("Debt", debt, debt),
        new("Gold", gold, gold), new("Liquid", liquid, liquid),
    ];

    private static readonly Dictionary<string, AllocationSlice[]> Models = new()
    {
        [RiskProfiles.Conservative] = Mix(20, 10, 55, 5, 10),
        [RiskProfiles.Moderate] = Mix(35, 15, 40, 5, 5),
        [RiskProfiles.Balanced] = Mix(50, 10, 30, 7, 3),
        [RiskProfiles.Growth] = Mix(65, 10, 15, 7, 3),
        [RiskProfiles.Aggressive] = Mix(80, 5, 7, 5, 3),
    };

    /// <summary>Target asset mix for each risk profile, in percent. No profile gets the conservative mix.</summary>
    public static IReadOnlyList<AllocationSlice> ModelAllocation(string? riskProfile) =>
        Models.GetValueOrDefault(riskProfile ?? "", Models[RiskProfiles.Conservative]);

    public static GoalSimulationInput BuildInput(Goal goal, decimal portfolioValue, PortfolioAssumptions assumptions, WhatIf whatIf, int currentYear) => new(
        CurrentCorpus: Math.Round(portfolioValue * goal.EarmarkPercent / 100, 2),
        MonthlySip: goal.MonthlySip + whatIf.ExtraMonthlySip,
        AnnualStepUpPercent: (double)goal.StepUpPercent,
        Years: Math.Max(1, goal.TargetYear - currentYear),
        ExpectedReturnPercent: assumptions.ExpectedReturnPercent - whatIf.ReturnHaircutPercent,
        VolatilityPercent: assumptions.VolatilityPercent,
        TargetAmountToday: goal.TargetAmountToday,
        InflationPercent: (double)goal.InflationPercent);
}

/// <summary>
/// The simulator's maths. Everything here is deterministic for a given seed, so the same
/// question always gets the same answer and the AI can quote results that users can reproduce.
/// </summary>
public sealed class SimulationService : ISimulationService
{
    /// <summary>Illustrative long-run capital-market assumptions (nominal INR, % a year).</summary>
    public static readonly IReadOnlyDictionary<string, (double Return, double Volatility)> CapitalMarketAssumptions =
        new Dictionary<string, (double, double)>
        {
            ["Equity"] = (12.0, 17.0),
            ["Hybrid"] = (9.5, 9.0),
            ["Debt"] = (7.2, 3.0),
            ["Gold"] = (8.0, 14.0),
            ["Liquid"] = (6.5, 0.5),
        };

    private static readonly string[] AssetOrder = ["Equity", "Hybrid", "Debt", "Gold", "Liquid"];

    private static readonly double[,] Correlation =
    {
        { 1.00, 0.85, 0.05, -0.05, 0.00 },
        { 0.85, 1.00, 0.35, 0.05, 0.05 },
        { 0.05, 0.35, 1.00, 0.15, 0.30 },
        { -0.05, 0.05, 0.15, 1.00, 0.00 },
        { 0.00, 0.05, 0.30, 0.00, 1.00 },
    };

    public static readonly IReadOnlyList<StressScenario> Scenarios =
    [
        new("EquityCrash", "Equity crash, 2008-style",
            new Dictionary<string, decimal> { ["Equity"] = -38, ["Hybrid"] = -20, ["Debt"] = 3, ["Gold"] = 12, ["Liquid"] = 0 }),
        new("RateShock", "Interest rates rise by 2%",
            new Dictionary<string, decimal> { ["Equity"] = -10, ["Hybrid"] = -7, ["Debt"] = -4.5m, ["Gold"] = -3, ["Liquid"] = 0.5m }),
        new("RupeeFall", "Rupee falls 12% against the dollar",
            new Dictionary<string, decimal> { ["Equity"] = -5, ["Hybrid"] = -3, ["Debt"] = -1, ["Gold"] = 10, ["Liquid"] = 0 }),
        new("Stagflation", "Stagflation: high inflation, weak growth",
            new Dictionary<string, decimal> { ["Equity"] = -22, ["Hybrid"] = -14, ["Debt"] = -6, ["Gold"] = 15, ["Liquid"] = 0 }),
    ];

    public PortfolioAssumptions AssumptionsFor(IEnumerable<AllocationSlice> allocation)
    {
        var slices = allocation.Where(s => s.Percent > 0).ToList();
        var totalPercent = slices.Sum(s => (double)s.Percent);
        if (totalPercent == 0) return new PortfolioAssumptions(0, 0);

        var weights = new double[AssetOrder.Length];
        foreach (var s in slices)
        {
            var i = Array.IndexOf(AssetOrder, s.AssetClass);
            if (i < 0) throw new ArgumentException($"No capital-market assumption for asset class '{s.AssetClass}'.", nameof(allocation));
            weights[i] += (double)s.Percent / totalPercent;
        }

        double mu = 0, variance = 0;
        for (var i = 0; i < AssetOrder.Length; i++)
        {
            var (ri, vi) = CapitalMarketAssumptions[AssetOrder[i]];
            mu += weights[i] * ri;
            for (var j = 0; j < AssetOrder.Length; j++)
                variance += weights[i] * weights[j] * vi * CapitalMarketAssumptions[AssetOrder[j]].Volatility * Correlation[i, j];
        }
        return new PortfolioAssumptions(mu, Math.Sqrt(variance));
    }

    public GoalProjection ProjectGoal(GoalSimulationInput input)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(input.Years, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(input.Paths, 1);

        var months = input.Years * 12;
        var sigma = input.VolatilityPercent / 100 / Math.Sqrt(12);
        // Log-normal monthly returns whose mean growth equals (1 + r)^(1/12).
        var drift = Math.Log(1 + input.ExpectedReturnPercent / 100) / 12 - sigma * sigma / 2;
        var stepUp = 1 + input.AnnualStepUpPercent / 100;
        var target = (double)input.TargetAmountToday * Math.Pow(1 + input.InflationPercent / 100, input.Years);

        var byYear = new double[input.Years + 1][];
        for (var y = 0; y <= input.Years; y++) byYear[y] = new double[input.Paths];

        var rng = new Random(input.Seed);
        var hits = 0;
        for (var p = 0; p < input.Paths; p++)
        {
            var value = (double)input.CurrentCorpus;
            var sip = (double)input.MonthlySip;
            byYear[0][p] = value;
            for (var m = 0; m < months; m++)
            {
                if (m > 0 && m % 12 == 0) sip *= stepUp;
                value = value * Math.Exp(drift + sigma * NextGaussian(rng)) + sip;
                if ((m + 1) % 12 == 0) byYear[(m + 1) / 12][p] = value;
            }
            if (value >= target) hits++;
        }

        var bands = byYear.Select((values, year) =>
        {
            Array.Sort(values);
            return new YearBand(year,
                Money(Percentile(values, 0.10)), Money(Percentile(values, 0.25)), Money(Percentile(values, 0.50)),
                Money(Percentile(values, 0.75)), Money(Percentile(values, 0.90)));
        }).ToList();
        var last = bands[^1];

        return new GoalProjection((double)hits / input.Paths, Money(target), last.P10, last.P50, last.P90, TotalContributed(input), bands);
    }

    // The search runs ~20 full projections (a few hundred ms), and the dashboard, planner and AI
    // ask the same question repeatedly. Results are pure, so a bounded memo is safe.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(GoalSimulationInput, double), decimal?> _requiredSip = new();

    public decimal RequiredMonthlySip(GoalSimulationInput input, double confidence = 0.8)
    {
        // The answer doesn't depend on the SIP the goal has today, so leave it out of the key.
        var key = (input with { MonthlySip = 0 }, confidence);
        if (!_requiredSip.TryGetValue(key, out var result))
        {
            try { result = SearchRequiredSip(input, confidence); }
            catch (InvalidOperationException) { result = null; }
            if (_requiredSip.Count > 2_000) _requiredSip.Clear();
            _requiredSip[key] = result;
        }
        return result ?? throw new InvalidOperationException("The goal is out of reach with any realistic SIP.");
    }

    private decimal SearchRequiredSip(GoalSimulationInput input, double confidence)
    {
        const decimal step = 500;
        bool Reaches(decimal sip) => ProjectGoal(input with { MonthlySip = sip }).Probability >= confidence;

        if (Reaches(0)) return 0;

        // Double until the goal is reachable, then bisect on 500-rupee steps. Every path's final
        // value rises with the SIP (same random draws each run), so the search is monotone.
        long lo = 0, hi = 2;
        while (!Reaches(hi * step))
        {
            lo = hi;
            hi *= 2;
            if (hi * step > 100_000_000) throw new InvalidOperationException("The goal is out of reach with any realistic SIP.");
        }
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (Reaches(mid * step)) hi = mid; else lo = mid;
        }
        return hi * step;
    }

    public StressResult StressTest(IEnumerable<PortfolioHolding> holdings, string scenario)
    {
        var s = Scenarios.FirstOrDefault(x => x.Key == scenario)
            ?? throw new ArgumentException($"Unknown stress scenario '{scenario}'.", nameof(scenario));

        var lines = holdings
            .GroupBy(h => h.AssetClass)
            .Select(g =>
            {
                var shock = s.ShockPercent.GetValueOrDefault(g.Key);
                return new StressLine(g.Key, shock, Math.Round(g.Sum(h => h.CurrentValue) * shock / 100, 2));
            })
            .ToList();
        var before = holdings.Sum(h => h.CurrentValue);
        var impact = lines.Sum(l => l.Impact);
        return new StressResult(s.Key, s.Description, before, impact, before + impact, lines);
    }

    private static decimal TotalContributed(GoalSimulationInput input)
    {
        decimal total = 0, sip = input.MonthlySip, stepUp = 1 + (decimal)input.AnnualStepUpPercent / 100;
        for (var m = 0; m < input.Years * 12; m++)
        {
            if (m > 0 && m % 12 == 0) sip *= stepUp;
            total += sip;
        }
        return Math.Round(total, 2);
    }

    private static double NextGaussian(Random rng)
    {
        // Box-Muller; one draw per call keeps the sequence easy to reason about.
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }

    private static double Percentile(double[] sorted, double p) => sorted[(int)Math.Floor(p * (sorted.Length - 1))];

    private static decimal Money(double value) => Math.Round((decimal)value, 2);
}
