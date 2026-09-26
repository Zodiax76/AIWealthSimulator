using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

/// <summary>Small presentation mappings shared by the Razor views.</summary>
public static class Ui
{
    /// <summary>CSS tone class for a KYC, onboarding or transaction status.</summary>
    public static string StatusTone(string? status) => status switch
    {
        OnboardingStatuses.Approved or KycStatuses.Verified or "Completed" => "good",
        OnboardingStatuses.Submitted => "info",
        OnboardingStatuses.InProgress or KycStatuses.Pending => "warn",
        OnboardingStatuses.Rejected => "bad",
        _ => "muted",
    };

    public static string StatusLabel(string? status) => status switch
    {
        OnboardingStatuses.InProgress => "In progress",
        null or "" => "Not started",
        _ => status,
    };

    /// <summary>80%+ is on track and below 60% is at risk, matching the planner's 80% SIP target.</summary>
    public static (string Tone, string Label) ProbabilityBand(double probability) => probability switch
    {
        >= 0.8 => ("good", "On track"),
        >= 0.6 => ("warn", "Needs attention"),
        _ => ("bad", "At risk"),
    };

    public static string AssetColor(string assetClass) => assetClass switch
    {
        "Equity" => "var(--asset-equity)",
        "Hybrid" => "var(--asset-hybrid)",
        "Debt" => "var(--asset-debt)",
        "Gold" => "var(--asset-gold)",
        "Liquid" => "var(--asset-liquid)",
        _ => "var(--asset-other)",
    };
}
