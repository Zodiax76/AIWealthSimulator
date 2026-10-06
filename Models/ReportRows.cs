namespace AIWealthSimulator.Models;

// Result shapes of the usp_Report_* and usp_GetAdminDashboardCounts procedures, the admin search and the AI log.

public class AumByAssetClassRow
{
    public string AssetClass { get; set; } = "";
    public decimal Aum { get; set; }
    public decimal Invested { get; set; }
    public int Investors { get; set; }
}

public class OnboardingFunnelRow
{
    public int StageOrder { get; set; }
    public string Stage { get; set; } = "";
    public int Clients { get; set; }
}

public class ClientsByTypeRow
{
    public string ClientType { get; set; } = "";
    public string Status { get; set; } = "";
    public int Clients { get; set; }
}

public class TopSchemeRow
{
    public int SchemeId { get; set; }
    public string SchemeName { get; set; } = "";
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    public decimal Aum { get; set; }
    public int Investors { get; set; }
}

public class DashboardCounts
{
    public int TotalClients { get; set; }
    public int AwaitingVerification { get; set; }
    public int IncompleteOnboarding { get; set; }
    public int ChangesRequested { get; set; }
    public int Verified { get; set; }
    public int InvestmentReady { get; set; }
    public int Rejected { get; set; }
}

/// <summary>Admin search filters. <see cref="SortColumn"/> must be one of name, ucc, type, registered, status.
/// <see cref="CreatedFrom"/> and <see cref="CreatedBefore"/> are UTC: registered on or after, and before.
/// <see cref="Status"/> is one onboarding status, or <see cref="AwaitingReview"/> for submitted or in review.</summary>
public record ClientSearchCriteria(
    string? SearchText = null, string? ClientType = null, string? Status = null,
    string SortColumn = "registered", bool SortDescending = true, int PageNumber = 1, int PageSize = 20,
    DateTime? CreatedFrom = null, DateTime? CreatedBefore = null)
{
    public static readonly string[] SortColumns = ["name", "ucc", "type", "registered", "status"];

    /// <summary>A search filter, not a status: SubmittedForVerification or VerificationInProgress, the applications
    /// the dashboard counts as awaiting verification.</summary>
    public const string AwaitingReview = "AwaitingReview";
}

public class ClientSearchRow
{
    public int ClientId { get; set; }
    public string DemoUcc { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public string? ClientType { get; set; }
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "";
    public int CurrentStep { get; set; }
    /// <summary>When the application was (last) submitted for verification; null before that.</summary>
    public DateTime? SubmittedAt { get; set; }
    public string? PrimaryPan { get; set; }
    public int SectionsVerified { get; set; }
    public int SectionsApplicable { get; set; }
    public int SectionsNeedingChanges { get; set; }
    public bool IsInvestmentReady { get; set; }
}

public record SearchPage<T>(IReadOnlyList<T> Rows, int TotalCount, int PageNumber, int PageSize)
{
    public int PageCount => PageSize == 0 ? 0 : (TotalCount + PageSize - 1) / PageSize;
}

/// <summary>
/// One line of the site-wide activity log: a workflow event (dbo.ClientVerificationHistory, Source "history") or an
/// admin action (dbo.AdminActivityLog, Source "admin"). EventType is the history event or the admin action.
/// </summary>
public class ActivityRecord
{
    public string Source { get; set; } = "";
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public int? ClientId { get; set; }
    public string? ClientName { get; set; }
    public string? ClientUcc { get; set; }
    public string EventType { get; set; } = "";
    public string? SectionCode { get; set; }
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    /// <summary>The history remark, or the admin action's details.</summary>
    public string? Remarks { get; set; }
    public string ActorName { get; set; } = "";
    public string ActorRole { get; set; } = "";
}

/// <summary>Activity log filters. Record views (opening a client or a document) are left out unless asked for.</summary>
public record ActivityFilter(int? ClientId = null, string? Kind = null, DateTime? From = null, DateTime? To = null, bool IncludeViews = false, int PageNumber = 1, int PageSize = 25)
{
    public static readonly (string Key, string Label, string[] Types)[] Kinds =
    [
        ("status", "Status changes", [HistoryEvents.StatusChanged]),
        ("review", "Section and document reviews", [HistoryEvents.SectionReviewed, HistoryEvents.DocumentReviewed]),
        ("assist", "Assisted edits and client replies", [HistoryEvents.AssistedEdit, HistoryEvents.ClientConfirmed, HistoryEvents.ClientDisputed]),
        ("note", "Notes", [AdminActions.Note]),
        ("report", "Reports and AI summaries", [AdminActions.ExportedReport, AdminActions.AiSummary]),
        ("view", "Record views", [AdminActions.ViewedClient, AdminActions.ViewedDocument]),
    ];

    /// <summary>The event types to show; null means every type.</summary>
    public string[]? Types => Kinds.FirstOrDefault(k => k.Key == Kind).Types
        ?? (IncludeViews ? null : Kinds.Where(k => k.Key != "view").SelectMany(k => k.Types).ToArray());
}

public record TransactionFilter(int ClientId, DateTime? From = null, DateTime? To = null, string? TransactionType = null, int Take = 500);

/// <summary>One AI request (dbo.AIAnalysisLogs).</summary>
public class AiLogEntry
{
    public long AiLogId { get; set; }
    public int UserId { get; set; }
    public int? ClientId { get; set; }
    public string Feature { get; set; } = AiFeatures.ClientAssistant;
    public string Mode { get; set; } = AiModes.Mock;
    public string? ModelName { get; set; }
    public string? Question { get; set; }
    public string Answer { get; set; } = "";
    public string? ToolsUsed { get; set; }
    public int UnverifiedFigures { get; set; }
    public int DurationMs { get; set; }
    public DateTime CreatedAt { get; set; }
}
