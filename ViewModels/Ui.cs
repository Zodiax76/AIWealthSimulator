using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

/// <summary>Small presentation mappings shared by the Razor views. Colour always comes with a word, never alone.</summary>
public static class Ui
{
    /// <summary>CSS tone class (good, info, warn, bad, muted) for an onboarding, review, document or SIP status.</summary>
    public static string StatusTone(string? status) => status switch
    {
        OnboardingStatuses.InvestmentReady or OnboardingStatuses.Verified or ReviewStatuses.Verified
            or DocumentReviewStatuses.Accepted or SipStatuses.Active or "Confirmed" => "good",
        OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress => "info",
        OnboardingStatuses.InProgress or OnboardingStatuses.ChangesRequested or ReviewStatuses.ChangesRequired
            or ReviewStatuses.PendingReview or DocumentReviewStatuses.Pending or SipStatuses.Paused => "warn",
        OnboardingStatuses.Rejected or DocumentReviewStatuses.Rejected or "Disputed" => "bad",
        _ => "muted",
    };

    /// <summary>A readable label for any status code used in the app.</summary>
    public static string StatusLabel(string? status) => status switch
    {
        null or "" => "Not started",
        _ when OnboardingStatuses.All.Contains(status) => OnboardingStatuses.Label(status),
        ReviewStatuses.PendingReview or ReviewStatuses.ChangesRequired or ReviewStatuses.NotApplicable => ReviewStatuses.Label(status),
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

    /// <summary>The asset-class colour as a hex code, for charts (the same colours as the CSS variables).</summary>
    public static string AssetHex(string assetClass) => assetClass switch { "Equity" => "#2a78d6", "Hybrid" => "#eb6834", "Debt" => "#1baf7a", "Gold" => "#eda100", "Liquid" => "#e87ba4", _ => "#9aa5a0" };

    /// <summary>"Client" or "Operations (assisted)" for who entered or changed something.</summary>
    public static string EditorLabel(string? role) => role == EditorRoles.Admin ? "Operations (assisted)" : role == EditorRoles.Client ? "Client" : "";

    public static string HistoryLabel(VerificationEvent e) => e.EventType switch
    {
        HistoryEvents.StatusChanged => $"Status: {OnboardingStatuses.Label(e.FromStatus ?? "")} → {OnboardingStatuses.Label(e.ToStatus ?? "")}",
        HistoryEvents.SectionReviewed => $"{Sections.Label(e.SectionCode ?? "")}: {ReviewStatuses.Label(e.ToStatus ?? "")}",
        HistoryEvents.DocumentReviewed => $"Document {(e.ToStatus ?? "").ToLowerInvariant()}",
        HistoryEvents.AssistedEdit => $"{Sections.Label(e.SectionCode ?? "")} updated by operations",
        HistoryEvents.ClientConfirmed => $"Client confirmed the change to {Sections.Label(e.SectionCode ?? "").ToLowerInvariant()}",
        HistoryEvents.ClientDisputed => $"Client disputed the change to {Sections.Label(e.SectionCode ?? "").ToLowerInvariant()}",
        _ => e.EventType,
    };

    /// <summary>How an activity-log line reads: an icon, a short title and a tone, for workflow events and admin actions alike.</summary>
    public static (string Icon, string Title, string Tone) Activity(ActivityRecord r)
    {
        if (r.Source == "history")
        {
            var title = HistoryLabel(new VerificationEvent { EventType = r.EventType, SectionCode = r.SectionCode, FromStatus = r.FromStatus, ToStatus = r.ToStatus });
            return r.EventType switch
            {
                HistoryEvents.StatusChanged => ("arrow-right-circle", title, StatusTone(r.ToStatus)),
                HistoryEvents.SectionReviewed => ("check2-square", title, StatusTone(r.ToStatus)),
                HistoryEvents.DocumentReviewed => ("file-earmark-check", title, StatusTone(r.ToStatus)),
                HistoryEvents.AssistedEdit => ("person-gear", title, "gold"),
                HistoryEvents.ClientConfirmed => ("hand-thumbs-up", title, "good"),
                HistoryEvents.ClientDisputed => ("hand-thumbs-down", title, "bad"),
                _ => ("dot", title, "muted"),
            };
        }
        return r.EventType switch
        {
            AdminActions.Note => ("sticky", "Note", "info"),
            AdminActions.ExportedReport => ("file-earmark-arrow-down", "Exported a report", "muted"),
            AdminActions.AiSummary => ("stars", "AI summary viewed", "accent"),
            AdminActions.ViewedClient => ("eye", "Opened the client record", "muted"),
            AdminActions.ViewedDocument => ("file-earmark", "Opened a document", "muted"),
            _ => ("dot", r.EventType, "muted"),
        };
    }

    /// <summary>"3 days ago", "today", for a UTC time.</summary>
    public static string Ago(DateTime utc, DateTime nowUtc)
    {
        var days = (int)(nowUtc.Add(Services.IndiaTime.Offset).Date - utc.Add(Services.IndiaTime.Offset).Date).TotalDays;
        return days <= 0 ? "today" : days == 1 ? "yesterday" : days < 60 ? $"{days} days ago" : $"{days / 30} months ago";
    }

    /// <summary>Shows a UTC time from the database as India time.</summary>
    public static string When(DateTime utc) => utc.Add(Services.IndiaTime.Offset).ToString("dd MMM yyyy, HH:mm");

    public static string Day(DateTime date) => date.ToString("dd MMM yyyy");

    /// <summary>The day in India of a stored UTC time (such as when a client registered).</summary>
    public static string IndiaDay(DateTime utc) => Day(utc.Add(Services.IndiaTime.Offset));
}

/// <summary>Which sidebar link is the current page.</summary>
public static class Nav
{
    public static bool Is(Microsoft.AspNetCore.Mvc.Rendering.ViewContext view, string controller, params string[] actions)
    {
        var c = view.RouteData.Values["controller"]?.ToString();
        var a = view.RouteData.Values["action"]?.ToString();
        return string.Equals(c, controller, StringComparison.OrdinalIgnoreCase)
               && (actions.Length == 0 || actions.Contains(a, StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>
/// The onboarding stepper (_Stepper): each step is done, current, changes required (operations sent a section back) or
/// still to do. Url gives a step's link from its number and page action.
/// </summary>
public record StepperView(IReadOnlyList<StepState> Steps, ReadinessResult Readiness, int? ActiveStep, Func<int, string, string> Url);

/// <summary>One sidebar link. Icon is a Bootstrap Icons name without "bi-".</summary>
public record SideLink(string Text, string Icon, string Href, bool Active);

/// <summary>The AI assistant panel (_Copilot): whether the local AI answers, and the client's goal names for a suggested question.</summary>
public record CopilotViewModel(bool Live, IReadOnlyList<string> GoalNames);

/// <summary>What a list shows when there's nothing in it yet (Views/Shared/_EmptyState): an icon, a title, one line and an optional next step.</summary>
/// <param name="Icon">A Bootstrap Icons name without the "bi-" prefix, such as "wallet2".</param>
public record EmptyState(string Icon, string Title, string Text, string? ActionText = null, string? ActionUrl = null);
