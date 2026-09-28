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
}

public record ScenarioYear(int Year, decimal MonthlySip, decimal InvestedToDate, decimal Value, decimal Gain);

public record ScenarioResult(ScenarioInput Input, IReadOnlyList<ScenarioYear> Years, decimal TotalInvested, decimal FinalValue, decimal Gain, decimal MonthlyRatePercent)
{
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
        return new ScenarioResult(input, years, last.InvestedToDate, last.Value, last.Gain, Math.Round((decimal)monthlyRate * 100, 4));
    }

    private static decimal Money(double v) => Math.Round((decimal)v, 2);
}
