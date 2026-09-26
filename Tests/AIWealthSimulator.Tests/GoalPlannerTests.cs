using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class GoalPlannerTests
{
    private static readonly Goal Retirement = new()
    {
        Name = "Retire", TargetAmountToday = 20_000_000, TargetYear = 2046, InflationPercent = 6,
        MonthlySip = 25_000, StepUpPercent = 8, EarmarkPercent = 70,
    };

    [Fact]
    public void BuildInput_combines_the_goal_the_portfolio_and_the_what_if()
    {
        var input = GoalPlanner.BuildInput(Retirement, portfolioValue: 500_000, new PortfolioAssumptions(10.5, 11), new WhatIf(ExtraMonthlySip: 5_000, ReturnHaircutPercent: 1.5), currentYear: 2026);

        Assert.Equal(350_000m, input.CurrentCorpus);
        Assert.Equal(30_000m, input.MonthlySip);
        Assert.Equal(20, input.Years);
        Assert.Equal(9.0, input.ExpectedReturnPercent, 6);
        Assert.Equal(11, input.VolatilityPercent);
        Assert.Equal(8, input.AnnualStepUpPercent);
        Assert.Equal(20_000_000m, input.TargetAmountToday);
        Assert.Equal(6, input.InflationPercent);
    }

    [Fact]
    public void A_goal_due_this_year_is_still_simulated_over_one_year()
    {
        var input = GoalPlanner.BuildInput(new Goal { TargetYear = 2026, TargetAmountToday = 1 }, 0, new PortfolioAssumptions(8, 5), new WhatIf(), 2026);

        Assert.Equal(1, input.Years);
    }

    [Theory]
    [InlineData(RiskProfiles.Conservative)]
    [InlineData(RiskProfiles.Moderate)]
    [InlineData(RiskProfiles.Balanced)]
    [InlineData(RiskProfiles.Growth)]
    [InlineData(RiskProfiles.Aggressive)]
    public void Each_model_mix_adds_up_to_100_percent(string profile)
    {
        Assert.Equal(100m, GoalPlanner.ModelAllocation(profile).Sum(s => s.Percent));
    }

    [Fact]
    public void Equity_share_rises_with_risk_appetite()
    {
        decimal Equity(string p) => GoalPlanner.ModelAllocation(p).Single(s => s.AssetClass == "Equity").Percent;

        Assert.True(Equity(RiskProfiles.Conservative) < Equity(RiskProfiles.Moderate));
        Assert.True(Equity(RiskProfiles.Moderate) < Equity(RiskProfiles.Balanced));
        Assert.True(Equity(RiskProfiles.Balanced) < Equity(RiskProfiles.Growth));
        Assert.True(Equity(RiskProfiles.Growth) < Equity(RiskProfiles.Aggressive));
    }

    [Fact]
    public void Clients_without_a_profile_get_the_conservative_mix()
    {
        Assert.Equal(GoalPlanner.ModelAllocation(RiskProfiles.Conservative), GoalPlanner.ModelAllocation(null));
    }
}
