using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

public class AdminDashboardViewModel
{
    public DashboardCounts Counts { get; set; } = new();
    public List<OnboardingFunnelRow> Funnel { get; set; } = [];
    public List<ClientsByTypeRow> ByType { get; set; } = [];
    /// <summary>The oldest applications waiting for review, so nobody waits too long.</summary>
    public List<ClientSearchRow> WaitingForReview { get; set; } = [];
    public List<ClientSearchRow> NeedingHelp { get; set; } = [];
    /// <summary>The last few workflow events and admin actions across all clients (record views left out).</summary>
    public List<ActivityRecord> RecentActivity { get; set; } = [];
    public List<AumByAssetClassRow> Aum { get; set; } = [];
    /// <summary>New registrations in each of the last six months, oldest first (India time).</summary>
    public List<(string Month, int Count)> RegistrationsByMonth { get; set; } = [];
    public decimal TotalAum => Aum.Sum(a => a.Aum);
    public decimal TotalInvested => Aum.Sum(a => a.Invested);
}

/// <summary>The activity log page: filters from the query string, one page of events, and the clients for the filter.</summary>
public class ActivityPageViewModel
{
    public int? ClientId { get; set; }
    public string? Kind { get; set; }
    [DataType(DataType.Date)] public DateTime? From { get; set; }
    [DataType(DataType.Date)] public DateTime? To { get; set; }
    public bool Views { get; set; }
    public int Page { get; set; } = 1;
    public SearchPage<ActivityRecord> Results { get; set; } = new([], 0, 1, 25);
    public List<ClientSearchRow> Clients { get; set; } = [];

    /// <summary>From and To are India dates; the log stores UTC.</summary>
    public ActivityFilter ToFilter() => new(ClientId, ActivityFilter.Kinds.Any(k => k.Key == Kind) ? Kind : null,
        From?.Date - Services.IndiaTime.Offset, To?.Date.AddDays(1) - Services.IndiaTime.Offset, Views, Math.Max(1, Page), 25);

    public string Query(int page) =>
        $"clientId={ClientId}&kind={Kind}&from={From:yyyy-MM-dd}&to={To:yyyy-MM-dd}&views={(Views ? "true" : "false")}&page={page}";
}

/// <summary>The admin search form (bound from the query string) and one page of results.</summary>
public class ClientSearchViewModel
{
    [StringLength(100), Display(Name = "Search")]
    public string? Q { get; set; }

    [Display(Name = "Client type")]
    public string? Type { get; set; }

    [Display(Name = "Onboarding status")]
    public string? Status { get; set; }

    /// <summary>Registered on or after this day (India time).</summary>
    [DataType(DataType.Date), Display(Name = "Registered from")]
    public DateTime? From { get; set; }

    /// <summary>Registered on or before this day (India time).</summary>
    [DataType(DataType.Date), Display(Name = "Registered to")]
    public DateTime? To { get; set; }

    public string Sort { get; set; } = "registered";
    public string Dir { get; set; } = "desc";
    public int Page { get; set; } = 1;

    public SearchPage<ClientSearchRow> Results { get; set; } = new([], 0, 1, 20);

    public ClientSearchCriteria ToCriteria() => new(
        Q, ClientTypes.All.Contains(Type) ? Type : null,
        OnboardingStatuses.All.Contains(Status) || Status == ClientSearchCriteria.AwaitingReview ? Status : null,
        ClientSearchCriteria.SortColumns.Contains(Sort) ? Sort : "registered", Dir != "asc", Math.Max(1, Page), 20,
        StartOfIndiaDayUtc(From), StartOfIndiaDayUtc(To, plusDays: 1));

    /// <summary>Midnight in India on <paramref name="day"/> (plus some days), in UTC. A day at either end of the
    /// calendar, where that sum would overflow, sets no limit at all.</summary>
    private static DateTime? StartOfIndiaDayUtc(DateTime? day, int plusDays = 0) =>
        day is { } d && d.Date > DateTime.MinValue.AddDays(1) && d.Date < DateTime.MaxValue.AddDays(-2)
            ? d.Date.AddDays(plusDays) - IndiaTime.Offset
            : null;

    /// <summary>Query-string values for a link that keeps the current filters but changes one thing.</summary>
    public Dictionary<string, string?> Route(string? sort = null, int? page = null)
    {
        var newSort = sort ?? Sort;
        var dir = sort is null ? Dir : sort == Sort && Dir == "asc" ? "desc" : "asc";
        return new()
        {
            ["q"] = Q, ["type"] = Type, ["status"] = Status, ["from"] = From?.ToString("yyyy-MM-dd"), ["to"] = To?.ToString("yyyy-MM-dd"),
            ["sort"] = newSort, ["dir"] = dir, ["page"] = (page ?? Page).ToString(),
        };
    }
}

public class AdminClientDetailViewModel
{
    public ClientProfile Profile { get; set; } = new();
    public ReadinessResult Readiness { get; set; } = new();
    public List<StepState> Steps { get; set; } = [];
    public List<VerificationEvent> History { get; set; } = [];
    public List<AssistanceEntry> Assistance { get; set; } = [];
    public List<AdminActivity> Activity { get; set; } = [];
    public PortfolioViewModel? Portfolio { get; set; }
    public List<AiLogEntry> AiLog { get; set; } = [];
    public string Tab { get; set; } = "overview";
    public IReadOnlyList<string> NextStatuses { get; set; } = [];

    public bool CanStartReview => Profile.Onboarding.Status == OnboardingStatuses.SubmittedForVerification;
    public bool CanReviewSections => Profile.Onboarding.Status is OnboardingStatuses.SubmittedForVerification
        or OnboardingStatuses.VerificationInProgress or OnboardingStatuses.ChangesRequested;
    public bool CanAssist => Profile.Onboarding.Status != OnboardingStatuses.Rejected;
    public bool CanReject => OnboardingStatusMachine.CanMove(Profile.Onboarding.Status, OnboardingStatuses.Rejected);

    /// <summary>Why the application was rejected or sent back; null for every other status.</summary>
    public ApplicationProblems? Problems => ApplicationProblems.For(Profile, Readiness, History);
}

/// <summary>
/// Everything that explains a rejected or returned application, read from what is already saved: the decision and its
/// reason (with who made it and when), the sections that failed review with the reviewer's remark, and the documents
/// that were turned down with theirs.
/// </summary>
public record ApplicationProblems(
    string Status, string? Reason, string? DecidedBy, DateTime? DecidedAt,
    IReadOnlyList<SectionState> Sections, IReadOnlyList<ClientDocument> Documents)
{
    public bool IsRejection => Status == OnboardingStatuses.Rejected;

    public static ApplicationProblems? For(ClientProfile profile, ReadinessResult readiness, IEnumerable<VerificationEvent> history)
    {
        var status = profile.Onboarding.Status;
        if (status is not (OnboardingStatuses.Rejected or OnboardingStatuses.ChangesRequested)) return null;

        var decision = history.Where(e => e.ToStatus == status).OrderByDescending(e => e.CreatedAt).FirstOrDefault();
        var reason = status == OnboardingStatuses.Rejected ? profile.Onboarding.RejectionReason ?? decision?.Remarks : decision?.Remarks;
        return new(status, string.IsNullOrWhiteSpace(reason) ? null : reason, decision?.ActorName, decision?.CreatedAt,
            [.. readiness.Sections.Where(s => s.Applies && s.Review.ReviewStatus == ReviewStatuses.ChangesRequired)],
            [.. profile.Documents.Where(d => d.IsCurrent && d.ReviewStatus == DocumentReviewStatuses.Rejected)]);
    }
}

/// <summary>An assisted edit page: which client and section, the current data, and the reason box.</summary>
public class AssistPageViewModel<TInput> where TInput : class, new()
{
    public ClientProfile Profile { get; set; } = new();
    public string Section { get; set; } = "";
    public TInput Input { get; set; } = new();
    public AssistInput Assist { get; set; } = new();
}

public class AdminReportsViewModel
{
    public List<AumByAssetClassRow> AumByAssetClass { get; set; } = [];
    public List<OnboardingFunnelRow> Funnel { get; set; } = [];
    public List<ClientsByTypeRow> ByType { get; set; } = [];
    public List<TopSchemeRow> TopSchemes { get; set; } = [];
    public DashboardCounts Counts { get; set; } = new();

    public decimal TotalAum => AumByAssetClass.Sum(r => r.Aum);
}
