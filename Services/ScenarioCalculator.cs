using System.ComponentModel.DataAnnotations;

namespace AIWealthSimulator.Services;

/// <summary>The inputs of the deterministic SIP calculator (brief §14, "AI Scenario Simulator").</summary>
public class ScenarioInput
{
    [Range(100, 10_000_000, ErrorMessage = "Enter a monthly SIP between ₹100 and ₹1 crore."), Display(Name = "Monthly SIP (₹)")]
    public decimal MonthlySip { get; set; } = 10_000;

    [Range(1, 40, ErrorMessage = "Enter 1 to 40 years."), Display(Name = "Years")]
    public int Years { get; set; } = 10;

    [Range(-10, 30, ErrorMessage = "Enter an assumed return between -10% and 30% a year."), Display(Name = "Assumed return (% a year)")]
    public decimal AnnualReturnPercent { get; set; } = 12;

    [Range(0, 25, ErrorMessage = "Enter a yearly step-up between 0% and 25%."), Display(Name = "Yearly step-up (%)")]
    public decimal StepUpPercent { get; set; }

    [Range(0, 100_000_000, ErrorMessage = "Enter a lump sum up to ₹10 crore."), Display(Name = "Lump sum today (₹)")]
    public decimal LumpSum { get; set; }

    /// <summary>Optional: the amount wanted at the end. The calculator then also works out the SIP needed to reach it.</summary>
    [Range(0, 1_000_000_000, ErrorMessage = "Enter a target up to ₹100 crore."), Display(Name = "Target amount (₹, optional)")]
    public decimal? TargetAmount { get; set; }
}

public record ScenarioYear(int Year, decimal MonthlySip, decimal InvestedToDate, decimal Value, decimal Gain);

public record ScenarioResult(ScenarioInput Input, IReadOnlyList<ScenarioYear> Years, decimal TotalInvested, decimal FinalValue, decimal Gain, decimal MonthlyRatePercent)
{
    /// <summary>The monthly SIP that reaches <see cref="ScenarioInput.TargetAmount"/> (rounded up to ₹100); null without a target.</summary>
    public decimal? RequiredSip { get; init; }
    /// <summary>The first year the value reaches the target, or null if it doesn't within the period.</summary>
    public int? TargetReachedInYear { get; init; }
    public decimal PrincipalPercent => FinalValue <= 0 ? 0 : Math.Round(TotalInvested / FinalValue * 100, 1);

    public const string Disclaimer =
        "Illustration only, based on the return you assumed. Real returns go up and down, and this is not a guarantee or a recommendation.";
}

/// <summary>
/// The SIP future value, month by month, in plain C# (no AI, no randomness): each month's instalment is added at the
/// start of the month, then the whole pot grows by the monthly rate. The monthly rate is the one that compounds to the
/// assumed yearly return: (1 + R)^(1/12) - 1. The step-up raises the SIP once a year.
/// </summary>
public static class ScenarioCalculator
{
    public static ScenarioResult Calculate(ScenarioInput input)
    {
        var monthlyRate = Math.Pow(1 + (double)input.AnnualReturnPercent / 100, 1.0 / 12) - 1;
        double value = (double)input.LumpSum, invested = (double)input.LumpSum, sip = (double)input.MonthlySip;
        var years = new List<ScenarioYear>();
        for (var year = 1; year <= input.Years; year++)
        {
            for (var month = 0; month < 12; month++)
            {
                value = (value + sip) * (1 + monthlyRate);
                invested += sip;
            }
            years.Add(new ScenarioYear(year, Money(sip), Money(invested), Money(value), Money(value - invested)));
            sip *= 1 + (double)input.StepUpPercent / 100;
        }
        var last = years[^1];
        return new ScenarioResult(input, years, last.InvestedToDate, last.Value, last.Gain, Math.Round((decimal)monthlyRate * 100, 4))
        {
            RequiredSip = RequiredSip(input),
            TargetReachedInYear = input.TargetAmount is { } target and > 0 ? years.FirstOrDefault(y => y.Value >= target)?.Year : null,
        };
    }

    /// <summary>
    /// The monthly SIP (with the same step-up, return and lump sum) whose value reaches the target, rounded up to ₹100.
    /// The end value is a straight line in the starting SIP, so two runs give it exactly: one with no SIP (the lump sum
    /// alone) and one with ₹1 a month. Null without a target; zero when the lump sum alone gets there.
    /// </summary>
    public static decimal? RequiredSip(ScenarioInput input)
    {
        if (input.TargetAmount is not { } target || target <= 0) return null;
        double Run(double sip, double lump)
        {
            var rate = Math.Pow(1 + (double)input.AnnualReturnPercent / 100, 1.0 / 12) - 1;
            double value = lump, monthly = sip;
            for (var year = 0; year < input.Years; year++)
            {
                for (var month = 0; month < 12; month++) value = (value + monthly) * (1 + rate);
                monthly *= 1 + (double)input.StepUpPercent / 100;
            }
            return value;
        }
        var fromLump = Run(0, (double)input.LumpSum);
        var perRupee = Run(1, 0);
        if (fromLump >= (double)target) return 0;
        var needed = ((double)target - fromLump) / perRupee;
        var rounded = (decimal)Math.Ceiling(needed / 100) * 100;
        // Rounding inside Calculate can leave the value a few paise short; step up until it really reaches the target.
        while (Calculate(new ScenarioInput { MonthlySip = rounded, Years = input.Years, AnnualReturnPercent = input.AnnualReturnPercent, StepUpPercent = input.StepUpPercent, LumpSum = input.LumpSum }).FinalValue < target)
            rounded += 100;
        return rounded;
    }

    private static decimal Money(double v) => Math.Round((decimal)v, 2);
}
