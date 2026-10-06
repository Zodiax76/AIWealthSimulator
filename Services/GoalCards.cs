using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>What a goal is for, read from its name (there is no type column), and the icon that shows it.</summary>
public static class GoalKinds
{
    private static readonly (string Kind, string Icon, string[] Words)[] Kinds =
    [
        ("Retirement", "sunrise", ["retire", "pension"]),
        ("Education", "mortarboard", ["educat", "college", "school", "degree", "university", "study", "studies", "engineering", "mba"]),
        ("Home", "house-door", ["home", "house", "flat", "apartment", "bhk", "plot"]),
        ("Car", "car-front", ["car", "bike", "vehicle", "scooter"]),
        ("Emergency fund", "life-preserver", ["emergency", "rainy"]),
        ("Travel", "airplane", ["travel", "trip", "holiday", "vacation", "tour"]),
        ("Wedding", "heart", ["wedding", "marriage"]),
    ];

    /// <summary>The presets offered when adding a goal, in the order shown.</summary>
    public static readonly (string Kind, string Icon, string Example)[] Presets =
    [
        ("Emergency fund", "life-preserver", "Emergency fund"), ("Home", "house-door", "Buy a home"), ("Education", "mortarboard", "Child's education"),
        ("Retirement", "sunrise", "Retire at 58"), ("Car", "car-front", "New car"), ("Custom", "flag", ""),
    ];

    public static (string Kind, string Icon) Infer(string name)
    {
        var lower = name.ToLowerInvariant();
        foreach (var (kind, icon, words) in Kinds)
            if (words.Any(w => System.Text.RegularExpressions.Regex.IsMatch(lower, $@"\b{w}")))
                return (kind, icon);
        return ("Custom", "flag");
    }
}

/// <summary>One goal on the goals page, with the figures worked out by the server.</summary>
public record GoalCard(Goal Goal, string Kind, string Icon, decimal FutureTarget, decimal Earmarked, decimal ProgressPercent, int YearsLeft,
    double? ChancePercent, decimal? RequiredSip, string Band, string Tone);

public static class GoalCards
{
    /// <summary>
    /// Inflates today's cost to the target year, takes the goal's earmarked share of the portfolio as "saved so far", and
    /// bands the Monte Carlo chance the same way as the planner: 80% or more on track, 60% or more needs attention, else at risk.
    /// </summary>
    public static GoalCard Build(Goal goal, decimal portfolioValue, int currentYear, double? chancePercent, decimal? requiredSip)
    {
        var years = Math.Max(0, goal.TargetYear - currentYear);
        var future = Math.Round(goal.TargetAmountToday * (decimal)Math.Pow(1 + (double)goal.InflationPercent / 100, years), 0);
        var earmarked = Math.Round(portfolioValue * goal.EarmarkPercent / 100, 0);
        var progress = future <= 0 ? 0 : Math.Min(100, Math.Round(earmarked / future * 100, 1));
        var (kind, icon) = GoalKinds.Infer(goal.Name);
        var (tone, band) = chancePercent is { } c ? ViewModels.Ui.ProbabilityBand(c / 100) : ("muted", "Not simulated");
        return new GoalCard(goal, kind, icon, future, earmarked, progress, years, chancePercent, requiredSip, band, tone);
    }
}
