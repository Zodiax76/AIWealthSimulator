using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class ScenarioTargetTests
{
    [Fact]
    public void Ten_thousand_a_month_for_ten_years_at_twelve_percent_is_worth_about_twenty_three_lakh()
    {
        var r = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 10_000, Years = 10, AnnualReturnPercent = 12 });

        Assert.Equal(12_00_000m, r.TotalInvested);
        Assert.InRange(r.FinalValue, 22_40_000m, 22_60_000m);
        Assert.Equal(r.FinalValue - r.TotalInvested, r.Gain);
    }

    [Theory]
    [InlineData(50_00_000, 10, 12, 0, 0)]
    [InlineData(1_00_00_000, 20, 10, 10, 2_00_000)]
    [InlineData(5_00_000, 3, 7, 0, 0)]
    public void The_SIP_needed_for_a_target_just_reaches_it_and_one_hundred_rupees_less_does_not(decimal target, int years, decimal rate, decimal stepUp, decimal lumpSum)
    {
        var input = new ScenarioInput { Years = years, AnnualReturnPercent = rate, StepUpPercent = stepUp, LumpSum = lumpSum, TargetAmount = target };

        var required = ScenarioCalculator.RequiredSip(input)!.Value;

        Assert.Equal(0, required % 100);   // rounded up to the next ₹100
        Assert.True(Value(input, required) >= target);
        Assert.True(Value(input, required - 100) < target);
    }

    [Fact]
    public void A_lump_sum_that_already_reaches_the_target_needs_no_SIP_and_no_target_means_no_answer()
    {
        Assert.Equal(0, ScenarioCalculator.RequiredSip(new ScenarioInput { Years = 10, AnnualReturnPercent = 12, LumpSum = 10_00_000, TargetAmount = 20_00_000 }));
        Assert.Null(ScenarioCalculator.RequiredSip(new ScenarioInput { Years = 10, AnnualReturnPercent = 12 }));
    }

    [Fact]
    public void The_result_says_in_which_year_the_target_is_first_reached()
    {
        var r = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 10_000, Years = 15, AnnualReturnPercent = 12, TargetAmount = 20_00_000 });

        Assert.Equal(r.Years.First(y => y.Value >= 20_00_000).Year, r.TargetReachedInYear);
        Assert.Null(ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 1_000, Years = 5, AnnualReturnPercent = 8, TargetAmount = 50_00_000 }).TargetReachedInYear);
    }

    private static decimal Value(ScenarioInput input, decimal sip) =>
        ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = sip, Years = input.Years, AnnualReturnPercent = input.AnnualReturnPercent, StepUpPercent = input.StepUpPercent, LumpSum = input.LumpSum }).FinalValue;
}
