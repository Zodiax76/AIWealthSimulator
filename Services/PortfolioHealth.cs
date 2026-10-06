using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

/// <summary>One health check: what was found, why it matters, and the figures behind it. Status is Good, Moderate or Needs attention.</summary>
public record HealthCheck(string Key, string Name, string Icon, string Status, string Found, string WhyItMatters, string Data);

public record HealthReport(string Overall, int Score, int MaxScore, IReadOnlyList<HealthCheck> Checks);

/// <summary>
/// The portfolio health check on the AI insights page: five fixed, explainable rules over the server's own figures.
/// The language model only puts the result into words; it never decides a status or a number.
/// </summary>
public static class PortfolioHealth
{
    public const string Good = "Good", Moderate = "Moderate", NeedsAttention = "Needs attention", NotStarted = "No investments yet";

    public static string Tone(string status) => status switch { Good => "good", Moderate => "warn", NeedsAttention => "bad", _ => "muted" };

    public static HealthReport Evaluate(PortfolioViewModel portfolio, IReadOnlyList<MutualFundScheme> catalogue, Suggestions suggestions)
    {
        var holdings = portfolio.Holdings.Where(h => h.Units > 0 && h.CurrentValue > 0).ToList();
        var total = holdings.Sum(h => h.CurrentValue);
        if (total <= 0) return new HealthReport(NotStarted, 0, 0, []);

        List<HealthCheck> checks =
        [
            Diversification(portfolio.Allocation),
            Concentration(holdings, total),
            RiskFit(portfolio),
            Cost(holdings, catalogue),
            GoalsCheck(suggestions.Sips),
        ];
        var score = checks.Sum(c => c.Status == Good ? 2 : c.Status == Moderate ? 1 : 0);
        var max = checks.Count * 2;
        var overall = score >= max * 0.8 ? Good : score >= max * 0.5 ? Moderate : NeedsAttention;
        return new HealthReport(overall, score, max, checks);
    }

    private static HealthCheck Diversification(IReadOnlyList<AllocationSlice> allocation)
    {
        var meaningful = allocation.Where(a => a.Percent >= 5).ToList();
        var status = meaningful.Count >= 3 ? Good : meaningful.Count == 2 ? Moderate : NeedsAttention;
        var mix = string.Join(", ", allocation.Select(a => $"{a.AssetClass} {a.Percent:0.#}%"));
        return new HealthCheck("diversification", "Diversification", "diagram-3", status,
            $"You hold {meaningful.Count} asset class{(meaningful.Count == 1 ? "" : "es")} with at least 5% each.",
            "Equity, debt and gold rise and fall at different times, so spreading money across them smooths the ride.",
            mix);
    }

    private static HealthCheck Concentration(List<PortfolioHolding> holdings, decimal total)
    {
        var biggest = holdings.MaxBy(h => h.CurrentValue)!;
        var share = Math.Round(biggest.CurrentValue / total * 100, 0);
        var top3 = Math.Round(holdings.OrderByDescending(h => h.CurrentValue).Take(3).Sum(h => h.CurrentValue) / total * 100, 0);
        var status = share <= 30 ? Good : share <= 45 ? Moderate : NeedsAttention;
        return new HealthCheck("concentration", "Concentration", "bullseye", status,
            $"Your largest holding, {biggest.SchemeName}, is {share:0}% of the portfolio.",
            "If one fund or share makes up most of your money, its bad year becomes your bad year.",
            $"Largest {Inr.Compact(biggest.CurrentValue)} of {Inr.Compact(total)}; top three holdings {top3:0}%.");
    }

    private static HealthCheck RiskFit(PortfolioViewModel portfolio)
    {
        var equity = portfolio.Allocation.FirstOrDefault(a => a.AssetClass == "Equity")?.Percent ?? 0;
        if (portfolio.RiskProfile is not { } profile)
            return new HealthCheck("risk", "Risk fit", "speedometer", Moderate,
                "You haven't answered the risk questionnaire, so we can't compare your mix with your profile.",
                "Your risk profile sets how much of your money can sensibly sit in equity.",
                $"Equity {equity:0.#}%.");

        var model = GoalPlanner.ModelAllocation(profile).FirstOrDefault(a => a.AssetClass == "Equity")?.Percent ?? 0;
        var ceiling = RuleBasedInsights.EquityCeiling(profile);
        var status = equity > ceiling + 5 ? NeedsAttention : Math.Abs(equity - model) <= 10 ? Good : Moderate;
        var found = status switch
        {
            NeedsAttention => $"Equity is {equity:0}% of your portfolio, well above the {ceiling}% a {profile} investor usually holds.",
            Good => $"Equity is {equity:0}%, close to the {model:0}% model mix for your {profile} profile.",
            _ => $"Equity is {equity:0}%, against a {model:0}% model mix for your {profile} profile.",
        };
        return new HealthCheck("risk", "Risk fit", "speedometer", status, found,
            "Holding much more equity than your profile means bigger falls than you signed up for; much less can slow growth.",
            $"Equity {equity:0.#}% · model mix {model:0}% · usual ceiling {ceiling}% ({profile}).");
    }

    private static HealthCheck Cost(List<PortfolioHolding> holdings, IReadOnlyList<MutualFundScheme> catalogue)
    {
        var funds = holdings.Where(h => !h.IsStock).ToList();
        var fundValue = funds.Sum(h => h.CurrentValue);
        var weighted = fundValue == 0 ? 0 : funds.Sum(h => h.CurrentValue * (catalogue.FirstOrDefault(s => s.SchemeId == h.SchemeId)?.ExpenseRatio ?? 0)) / fundValue;
        weighted = Math.Round(weighted, 2);
        var status = weighted <= 0.75m ? Good : weighted <= 1.25m ? Moderate : NeedsAttention;
        return new HealthCheck("cost", "Cost", "receipt", status,
            fundValue == 0 ? "You hold only shares, which have no expense ratio." : $"Your funds cost {weighted:0.00}% a year on average.",
            "The expense ratio is taken every year, whether the fund does well or not; over 15 years even 1% adds up.",
            fundValue == 0 ? "No funds held." : $"Value-weighted across {funds.Count} fund{(funds.Count == 1 ? "" : "s")} worth {Inr.Compact(fundValue)}; shares are left out.");
    }

    private static HealthCheck GoalsCheck(IReadOnlyList<SipSuggestion> goals)
    {
        if (goals.Count == 0)
            return new HealthCheck("goals", "Goals", "flag", Moderate,
                "You haven't set any goals yet.",
                "A goal turns \"invest more\" into a monthly figure, and shows whether you're on track.",
                "No goals.");

        var onTrack = goals.Count(g => g.ProbabilityPercent >= 80);
        var atRisk = goals.Where(g => g.ProbabilityPercent < 60).ToList();
        var status = atRisk.Count > 0 ? NeedsAttention : onTrack == goals.Count ? Good : Moderate;
        var found = atRisk.Count > 0
            ? $"{string.Join(" and ", atRisk.Select(g => g.Goal))} {(atRisk.Count == 1 ? "has" : "have")} less than a 60% chance on the current plan."
            : $"{onTrack} of {goals.Count} goal{(goals.Count == 1 ? " is" : "s are")} on track (an 80% chance or better).";
        return new HealthCheck("goals", "Goals", "flag", status, found,
            "The chance comes from 2,000 simulated market paths; below 60%, a higher SIP or a later date usually helps.",
            string.Join(" · ", goals.Select(g => $"{g.Goal}: {g.ProbabilityPercent:0}%")));
    }
}
