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

    public string Sort { get; set; } = "registered";
    public string Dir { get; set; } = "desc";
    public int Page { get; set; } = 1;

    public SearchPage<ClientSearchRow> Results { get; set; } = new([], 0, 1, 20);

    public ClientSearchCriteria ToCriteria() => new(
        Q, ClientTypes.All.Contains(Type) ? Type : null, OnboardingStatuses.All.Contains(Status) ? Status : null,
        ClientSearchCriteria.SortColumns.Contains(Sort) ? Sort : "registered", Dir != "asc", Math.Max(1, Page), 20);

    /// <summary>Query-string values for a link that keeps the current filters but changes one thing.</summary>
    public Dictionary<string, string?> Route(string? sort = null, int? page = null)
    {
        var newSort = sort ?? Sort;
        var dir = sort is null ? Dir : sort == Sort && Dir == "asc" ? "desc" : "asc";
        return new() { ["q"] = Q, ["type"] = Type, ["status"] = Status, ["sort"] = newSort, ["dir"] = dir, ["page"] = (page ?? Page).ToString() };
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
