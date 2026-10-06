using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class GoalCardTests
{
    [Theory]
    [InlineData("Retire at 55", "Retirement")]
    [InlineData("Daughter's engineering degree", "Education")]
    [InlineData("Buy a 2BHK flat", "Home")]
    [InlineData("New car", "Car")]
    [InlineData("Emergency fund", "Emergency fund")]
    [InlineData("Europe trip", "Travel")]
    [InlineData("Sister's wedding", "Wedding")]
    [InlineData("Something else", "Custom")]
    public void The_goal_type_is_read_from_its_name(string name, string kind)
    {
        Assert.Equal(kind, GoalKinds.Infer(name).Kind);
    }

    [Fact]
    public void A_card_inflates_the_target_and_measures_progress_with_the_earmarked_share_of_the_portfolio()
    {
        var goal = new Goal { GoalId = 1, Name = "Home", TargetAmountToday = 10_00_000, TargetYear = 2036, InflationPercent = 6, EarmarkPercent = 50, MonthlySip = 5_000 };

        var card = GoalCards.Build(goal, portfolioValue: 4_00_000, currentYear: 2026, chancePercent: 72, requiredSip: 9_000);

        Assert.Equal(Math.Round(10_00_000m * (decimal)Math.Pow(1.06, 10), 0), card.FutureTarget);
        Assert.Equal(2_00_000m, card.Earmarked);
        Assert.Equal(Math.Round(2_00_000m / card.FutureTarget * 100, 1), card.ProgressPercent);
        Assert.Equal("Needs attention", card.Band);
        Assert.Equal(10, card.YearsLeft);
    }
}
