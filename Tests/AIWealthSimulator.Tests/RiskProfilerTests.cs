using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class RiskProfilerTests
{
    [Theory]
    [InlineData(5, "Conservative")]
    [InlineData(7, "Conservative")]
    [InlineData(8, "Moderate")]
    [InlineData(10, "Moderate")]
    [InlineData(11, "Balanced")]
    [InlineData(13, "Balanced")]
    [InlineData(14, "Growth")]
    [InlineData(16, "Growth")]
    [InlineData(17, "Aggressive")]
    [InlineData(20, "Aggressive")]
    public void FromScore_maps_each_band_boundary_to_its_profile(int score, string expected)
    {
        Assert.Equal(expected, RiskProfiler.FromScore(score));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(21)]
    public void FromScore_rejects_scores_the_questionnaire_cannot_produce(int score)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RiskProfiler.FromScore(score));
    }

    [Theory]
    [InlineData("Conservative", "Low to Moderate", true)]
    [InlineData("Conservative", "Moderate", false)]
    [InlineData("Moderate", "Moderate", true)]
    [InlineData("Moderate", "High", false)]
    [InlineData("Balanced", "High", true)]
    [InlineData("Balanced", "Very High", false)]
    [InlineData("Growth", "Very High", true)]
    [InlineData("Aggressive", "Very High", true)]
    public void IsSuitable_allows_funds_up_to_the_profile_ceiling(string profile, string fundRisk, bool expected)
    {
        Assert.Equal(expected, RiskProfiler.IsSuitable(profile, fundRisk));
    }

    [Fact]
    public void IsSuitable_is_false_for_a_client_without_a_risk_profile()
    {
        Assert.False(RiskProfiler.IsSuitable(null, "Low"));
    }

    [Fact]
    public void IsSuitable_is_false_for_an_unknown_riskometer_level()
    {
        Assert.False(RiskProfiler.IsSuitable("Aggressive", "Extreme"));
    }
}
