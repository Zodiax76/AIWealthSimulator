using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>Risk questionnaire scoring and SEBI riskometer suitability rules.</summary>
public static class RiskProfiler
{
    public const int MinScore = 5, MaxScore = 20;

    /// <summary>Maps a questionnaire score (5 questions scored 1-4, so 5-20) to a risk profile.</summary>
    public static string FromScore(int score)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(score, MinScore);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(score, MaxScore);
        return score switch
        {
            <= 7 => RiskProfiles.Conservative,
            <= 10 => RiskProfiles.Moderate,
            <= 13 => RiskProfiles.Balanced,
            <= 16 => RiskProfiles.Growth,
            _ => RiskProfiles.Aggressive,
        };
    }

    /// <summary>True when a fund's riskometer level is within what the profile may buy without a warning.</summary>
    public static bool IsSuitable(string? riskProfile, string fundRiskLevel)
    {
        var ceiling = riskProfile switch
        {
            RiskProfiles.Conservative => "Low to Moderate",
            RiskProfiles.Moderate => "Moderate",
            RiskProfiles.Balanced => "High",
            RiskProfiles.Growth or RiskProfiles.Aggressive => "Very High",
            _ => null,
        };
        var fundRank = Array.IndexOf(RiskLevels.Ordered, fundRiskLevel);
        return ceiling is not null && fundRank >= 0 && fundRank <= Array.IndexOf(RiskLevels.Ordered, ceiling);
    }
}
