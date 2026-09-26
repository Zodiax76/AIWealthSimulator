using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

public class SimulationServiceTests
{
    private readonly SimulationService _sut = new();

    private static GoalSimulationInput Goal(decimal sip = 10_000, double vol = 15, decimal target = 5_000_000, double stepUp = 0) =>
        new(CurrentCorpus: 100_000, MonthlySip: sip, AnnualStepUpPercent: stepUp, Years: 10,
            ExpectedReturnPercent: 12, VolatilityPercent: vol, TargetAmountToday: target, InflationPercent: 6);

    // Future value with monthly compounding at (1+r)^(1/12) and contributions at month end.
    private static double ClosedFormFutureValue(double corpus, double sip, double annualReturn, int years)
    {
        var g = Math.Pow(1 + annualReturn, 1.0 / 12);
        var n = years * 12;
        return corpus * Math.Pow(g, n) + sip * (Math.Pow(g, n) - 1) / (g - 1);
    }

    [Fact]
    public void With_zero_volatility_every_percentile_equals_the_closed_form_future_value()
    {
        var result = _sut.ProjectGoal(Goal(vol: 0));
        var expected = (decimal)ClosedFormFutureValue(100_000, 10_000, 0.12, 10);

        Assert.InRange(result.P10, expected - 1, expected + 1);
        Assert.InRange(result.P50, expected - 1, expected + 1);
        Assert.InRange(result.P90, expected - 1, expected + 1);
    }

    [Fact]
    public void Target_is_inflated_to_the_goal_year()
    {
        var result = _sut.ProjectGoal(Goal());

        var expected = 5_000_000m * (decimal)Math.Pow(1.06, 10);
        Assert.InRange(result.TargetInflated, expected - 1, expected + 1);
    }

    [Fact]
    public void Without_volatility_the_goal_is_either_certain_or_impossible()
    {
        var fv = (decimal)ClosedFormFutureValue(100_000, 10_000, 0.12, 10);
        var inflation = (decimal)Math.Pow(1.06, 10);

        Assert.Equal(1.0, _sut.ProjectGoal(Goal(vol: 0, target: fv / inflation - 1_000)).Probability);
        Assert.Equal(0.0, _sut.ProjectGoal(Goal(vol: 0, target: fv / inflation + 1_000)).Probability);
    }

    [Fact]
    public void Same_inputs_give_the_same_projection()
    {
        Assert.Equal(_sut.ProjectGoal(Goal()).P50, _sut.ProjectGoal(Goal()).P50);
    }

    [Fact]
    public void A_bigger_SIP_never_lowers_the_chance_of_success()
    {
        Assert.True(_sut.ProjectGoal(Goal(sip: 20_000)).Probability >= _sut.ProjectGoal(Goal(sip: 10_000)).Probability);
    }

    [Fact]
    public void Percentile_bands_are_ordered_and_cover_every_year_from_today()
    {
        var result = _sut.ProjectGoal(Goal());

        Assert.Equal(11, result.Years.Count);
        Assert.Equal(0, result.Years[0].Year);
        Assert.All(result.Years, y => Assert.True(y.P10 <= y.P50 && y.P50 <= y.P90));
        Assert.True(result.P10 < result.P90);
    }

    [Fact]
    public void Quartile_bands_sit_strictly_inside_the_outer_band()
    {
        var last = _sut.ProjectGoal(Goal()).Years[^1];

        Assert.True(last.P10 < last.P25 && last.P25 < last.P50 && last.P50 < last.P75 && last.P75 < last.P90);
    }

    [Fact]
    public void Total_contributed_includes_the_annual_step_up()
    {
        var input = Goal(stepUp: 10) with { Years = 2 };

        Assert.Equal(12 * 10_000m + 12 * 11_000m, _sut.ProjectGoal(input).TotalContributed);
    }

    [Fact]
    public void Required_SIP_is_the_smallest_500_rupee_step_that_reaches_the_confidence()
    {
        var input = Goal(target: 3_000_000);

        var sip = _sut.RequiredMonthlySip(input, 0.8);

        Assert.Equal(0, sip % 500);
        Assert.True(_sut.ProjectGoal(input with { MonthlySip = sip }).Probability >= 0.8);
        Assert.True(_sut.ProjectGoal(input with { MonthlySip = sip - 500 }).Probability < 0.8);
    }

    [Fact]
    public void Required_SIP_is_zero_when_the_corpus_alone_is_enough()
    {
        var input = Goal(target: 10_000) with { CurrentCorpus = 10_000_000 };

        Assert.Equal(0m, _sut.RequiredMonthlySip(input, 0.8));
    }

    [Fact]
    public void Assumptions_for_an_all_liquid_portfolio_match_the_liquid_asset_class()
    {
        var a = _sut.AssumptionsFor([new AllocationSlice("Liquid", 100, 100)]);

        Assert.Equal(6.5, a.ExpectedReturnPercent, 3);
        Assert.Equal(0.5, a.VolatilityPercent, 3);
    }

    [Fact]
    public void Mixing_equity_and_debt_lowers_volatility_below_the_weighted_average()
    {
        var a = _sut.AssumptionsFor([new AllocationSlice("Equity", 50, 50), new AllocationSlice("Debt", 50, 50)]);

        Assert.Equal(0.5 * 12.0 + 0.5 * 7.2, a.ExpectedReturnPercent, 3);
        Assert.True(a.VolatilityPercent < 0.5 * 17 + 0.5 * 3);
    }

    [Fact]
    public void Assumptions_for_an_empty_portfolio_are_zero()
    {
        Assert.Equal(new PortfolioAssumptions(0, 0), _sut.AssumptionsFor([]));
    }

    [Fact]
    public void Equity_crash_applies_each_asset_class_shock_to_current_value()
    {
        PortfolioHolding[] holdings =
        [
            new() { AssetClass = "Equity", Units = 1_000, Nav = 100 },
            new() { AssetClass = "Debt", Units = 500, Nav = 100 },
        ];

        var result = _sut.StressTest(holdings, "EquityCrash");

        Assert.Equal(150_000m, result.ValueBefore);
        Assert.Equal(-38_000m + 1_500m, result.Impact);
        Assert.Equal(result.ValueBefore + result.Impact, result.ValueAfter);
    }

    [Fact]
    public void Unknown_stress_scenarios_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => _sut.StressTest([], "Meteor"));
    }
}
