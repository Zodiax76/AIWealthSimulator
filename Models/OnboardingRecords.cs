namespace AIWealthSimulator.Models;

// Tables in the "Onboarding workflow" group of 02_CreateTables.sql, plus the requests that change them.

/// <summary>Where a client is in onboarding (dbo.ClientOnboarding).</summary>
public class ClientOnboarding
{
    public int ClientId { get; set; }
    public string Status { get; set; } = OnboardingStatuses.NotStarted;
    public int CurrentStep { get; set; } = 2;
    public string? NomineeDecision { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public string? VerifiedBy { get; set; }
    public DateTime? InvestmentReadyAt { get; set; }
    public string? InvestmentReadyBy { get; set; }
    public string? InvestmentReadyNotes { get; set; }
    public DateTime? RejectedAt { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>An admin's review of one onboarding section (dbo.OnboardingSectionStatus).</summary>
public class SectionReview
{
    public string SectionCode { get; set; } = "";
    public string ReviewStatus { get; set; } = ReviewStatuses.PendingReview;
    public string? ReviewRemarks { get; set; }
    public string? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? LastEditedByRole { get; set; }
    public DateTime? LastEditedAt { get; set; }
    public bool AwaitingClientConfirmation { get; set; }
}

/// <summary>A line in the client's verification timeline (dbo.ClientVerificationHistory).</summary>
public class VerificationEvent
{
    public long HistoryId { get; set; }
    public int ClientId { get; set; }
    public string EventType { get; set; } = "";
    public string? SectionCode { get; set; }
    public string? FromStatus { get; set; }
    public string? ToStatus { get; set; }
    public string? Remarks { get; set; }
    public string ActorName { get; set; } = "";
    public string ActorRole { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>One field an admin changed on a client's behalf (dbo.AdminAssistanceLog).</summary>
public class AssistanceEntry
{
    public long AssistanceId { get; set; }
    public Guid BatchId { get; set; }
    public int ClientId { get; set; }
    public string AdminName { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public string FieldName { get; set; } = "";
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string Reason { get; set; } = "";
    public bool RequiresClientConfirmation { get; set; }
    public string? ClientResponse { get; set; }
    public string? ClientComment { get; set; }
    public DateTime? ClientRespondedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>An internal admin audit entry: a note, a record view, an export or an AI summary (dbo.AdminActivityLog).</summary>
public class AdminActivity
{
    public long ActivityId { get; set; }
    public int AdminUserId { get; set; }
    public string AdminName { get; set; } = "";
    public int? ClientId { get; set; }
    public string Action { get; set; } = "";
    public string? Details { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A field value before and after an assisted edit.</summary>
public record FieldChange(string Field, string? OldValue, string? NewValue);

/// <summary>Why an admin changed a section on a client's behalf, and what changed.</summary>
public record AssistanceBatch(Guid BatchId, string Reason, bool RequiresClientConfirmation, IReadOnlyList<FieldChange> Changes);

/// <summary>A move from one onboarding status to another, applied only if the status is still <see cref="From"/>.</summary>
public record StatusChange(int ClientId, string From, string To, int ActorUserId, string ActorRole, DateTime At, string? Remarks = null);

/// <summary>
/// Who is saving a section, and what else must happen in the same transaction: the audit entries for an assisted edit,
/// a status move (for example NotStarted to InProgress on the first save) and the furthest onboarding step reached.
/// </summary>
public record SectionEdit(int UserId, string Role, DateTime At, AssistanceBatch? Assistance = null, StatusChange? StatusChange = null, int? ReachedStep = null)
{
    public bool IsAssisted => Assistance is not null;
}

/// <summary>Step 2's data: the client type, how a joint account is held, the primary holder, and which sections now apply.</summary>
public record KycUpdate(string ClientType, string HoldingMode, ClientHolder Primary, IReadOnlyDictionary<string, bool> SectionApplies);

public record SectionReviewUpdate(int ClientId, string SectionCode, string ReviewStatus, string? Remarks, int AdminUserId, DateTime At, StatusChange? StatusChange = null);

public record DocumentReviewUpdate(int ClientId, int DocumentId, string ReviewStatus, string? Remarks, int AdminUserId, DateTime At);

public record AssistanceResponse(int ClientId, Guid BatchId, bool Confirmed, string? Comment, int UserId, DateTime At);
