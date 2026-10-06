using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

public class PortfolioHealthTests
{
    private static readonly List<MutualFundScheme> Catalogue =
    [
        new() { SchemeId = 1, SchemeName = "Flexi", AssetClass = "Equity", ExpenseRatio = 0.65m },
        new() { SchemeId = 2, SchemeName = "Bond", AssetClass = "Debt", ExpenseRatio = 0.35m },
        new() { SchemeId = 3, SchemeName = "Gold", AssetClass = "Gold", ExpenseRatio = 0.15m },
        new() { SchemeId = 4, SchemeName = "Costly", AssetClass = "Equity", ExpenseRatio = 1.9m },
        new() { SchemeId = 5, SchemeName = "Iron (Demo)", AssetClass = "Equity", InstrumentType = InstrumentTypes.Stock, ExpenseRatio = 0 },
        new() { SchemeId = 6, SchemeName = "Index", AssetClass = "Equity", ExpenseRatio = 0.2m },
        new() { SchemeId = 7, SchemeName = "Short debt", AssetClass = "Debt", ExpenseRatio = 0.3m },
    ];

    private static PortfolioHolding Holding(int schemeId, decimal value) =>
        new() { SchemeId = schemeId, SchemeName = Catalogue.First(s => s.SchemeId == schemeId).SchemeName, AssetClass = Catalogue.First(s => s.SchemeId == schemeId).AssetClass,
                InstrumentType = Catalogue.First(s => s.SchemeId == schemeId).InstrumentType, Units = value / 10, Nav = 10, InvestedAmount = value };

    private static PortfolioViewModel Portfolio(string? profile, params PortfolioHolding[] holdings) => new()
    {
        RiskProfile = profile, Holdings = [.. holdings], Allocation = PortfolioService.ComputeAllocation(holdings),
    };

    private static Suggestions Goals(params double[] chances) => new()
    {
        Sips = chances.Select((c, i) => new SipSuggestion(i + 1, $"Goal {i + 1}", 5000, 6000, c, null, "")).ToList(),
    };

    private static HealthCheck Check(HealthReport r, string key) => r.Checks.Single(c => c.Key == key);

    [Fact]
    public void A_spread_cheap_on_profile_portfolio_with_goals_on_track_is_good()
    {
        var p = Portfolio(RiskProfiles.Balanced, Holding(1, 25_000), Holding(6, 25_000), Holding(2, 20_000), Holding(7, 15_000), Holding(3, 15_000));

        var report = PortfolioHealth.Evaluate(p, Catalogue, Goals(85, 92));

        Assert.Equal(PortfolioHealth.Good, report.Overall);
        Assert.All(report.Checks, c => Assert.Equal(PortfolioHealth.Good, c.Status));
        Assert.Equal(report.MaxScore, report.Score);
    }

    [Fact]
    public void One_scheme_holding_most_of_the_money_is_concentration_and_poor_diversification()
    {
        var p = Portfolio(RiskProfiles.Aggressive, Holding(1, 90_000), Holding(2, 10_000));

        var report = PortfolioHealth.Evaluate(p, Catalogue, Goals(85));

        Assert.Equal(PortfolioHealth.NeedsAttention, Check(report, "concentration").Status);
        Assert.Contains("90%", Check(report, "concentration").Found);
        Assert.Equal(PortfolioHealth.Moderate, Check(report, "diversification").Status);   // two asset classes
    }

    [Fact]
    public void Equity_well_above_what_the_profile_holds_is_a_risk_mismatch()
    {
        var p = Portfolio(RiskProfiles.Moderate, Holding(1, 40_000), Holding(4, 40_000), Holding(2, 20_000));

        var check = Check(PortfolioHealth.Evaluate(p, Catalogue, Goals()), "risk");

        Assert.Equal(PortfolioHealth.NeedsAttention, check.Status);
        Assert.Contains("80%", check.Found);
    }

    [Fact]
    public void Cost_is_the_value_weighted_expense_ratio_of_the_funds_and_stocks_have_none()
    {
        var cheap = PortfolioHealth.Evaluate(Portfolio(RiskProfiles.Growth, Holding(1, 50_000), Holding(5, 50_000)), Catalogue, Goals());
        var costly = PortfolioHealth.Evaluate(Portfolio(RiskProfiles.Growth, Holding(4, 100_000)), Catalogue, Goals());

        Assert.Equal(PortfolioHealth.Good, Check(cheap, "cost").Status);           // 0.65% on the fund half only
        Assert.Contains("0.65%", Check(cheap, "cost").Found);
        Assert.Equal(PortfolioHealth.NeedsAttention, Check(costly, "cost").Status); // 1.9%
    }

    [Fact]
    public void A_goal_below_a_60_percent_chance_needs_attention_and_no_goals_is_moderate()
    {
        var p = Portfolio(RiskProfiles.Balanced, Holding(1, 50_000), Holding(2, 35_000), Holding(3, 15_000));

        Assert.Equal(PortfolioHealth.NeedsAttention, Check(PortfolioHealth.Evaluate(p, Catalogue, Goals(90, 45)), "goals").Status);
        Assert.Equal(PortfolioHealth.Moderate, Check(PortfolioHealth.Evaluate(p, Catalogue, Goals(70)), "goals").Status);
        Assert.Equal(PortfolioHealth.Moderate, Check(PortfolioHealth.Evaluate(p, Catalogue, Goals()), "goals").Status);
    }

    [Fact]
    public void Without_a_risk_profile_the_risk_check_asks_for_the_questionnaire()
    {
        var check = Check(PortfolioHealth.Evaluate(Portfolio(null, Holding(1, 50_000), Holding(2, 50_000)), Catalogue, Goals()), "risk");

        Assert.Equal(PortfolioHealth.Moderate, check.Status);
        Assert.Contains("questionnaire", check.Found);
    }

    [Fact]
    public void An_empty_portfolio_has_no_checks()
    {
        var report = PortfolioHealth.Evaluate(Portfolio(RiskProfiles.Balanced), Catalogue, Goals());

        Assert.Empty(report.Checks);
        Assert.Equal(PortfolioHealth.NotStarted, report.Overall);
    }
}
