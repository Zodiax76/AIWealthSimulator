using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public interface IAdminService
{
    Task<AdminDashboardViewModel> GetDashboardAsync();
    Task<SearchPage<ClientSearchRow>> SearchAsync(ClientSearchCriteria criteria);
    /// <summary>The site-wide activity log: workflow events and admin actions across clients.</summary>
    Task<ActivityPageViewModel> GetActivityPageAsync(ActivityPageViewModel page);
    /// <summary>Everything the client detail page shows. Opening it is recorded in the admin activity log.</summary>
    Task<AdminClientDetailViewModel?> GetClientAsync(int clientId, int adminId, string tab);
    Task<DocumentFile?> GetDocumentAsync(int clientId, int documentId, int adminId);
    Task<AdminReportsViewModel> GetReportsAsync();
}

/// <summary>The admin portal's read side (brief §7 and §8). Changes go through VerificationService and OnboardingService.</summary>
public sealed class AdminService(
    IAdminRepository admin,
    IClientRepository clients,
    IOnboardingRepository onboarding,
    IReportRepository reports,
    IAiLogRepository aiLog,
    IPortfolioService portfolio,
    TimeProvider clock) : IAdminService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateTime Today => IndiaTime.Today(clock);

    public async Task<AdminDashboardViewModel> GetDashboardAsync()
    {
        var waiting = await admin.SearchClientsAsync(new ClientSearchCriteria(Status: OnboardingStatuses.SubmittedForVerification, SortColumn: "registered", SortDescending: false, PageSize: 5));
        var inReview = await admin.SearchClientsAsync(new ClientSearchCriteria(Status: OnboardingStatuses.VerificationInProgress, SortColumn: "registered", SortDescending: false, PageSize: 5));
        var inProgress = await admin.SearchClientsAsync(new ClientSearchCriteria(Status: OnboardingStatuses.InProgress, SortColumn: "registered", SortDescending: false, PageSize: 5));
        var changes = await admin.SearchClientsAsync(new ClientSearchCriteria(Status: OnboardingStatuses.ChangesRequested, SortColumn: "registered", SortDescending: false, PageSize: 5));
        return new AdminDashboardViewModel
        {
            Counts = await admin.GetDashboardCountsAsync(),
            Funnel = await reports.GetOnboardingFunnelAsync(),
            ByType = await reports.GetClientsByTypeAndStatusAsync(),
            WaitingForReview = [.. waiting.Rows, .. inReview.Rows],
            NeedingHelp = [.. changes.Rows, .. inProgress.Rows],
            RecentActivity = [.. (await admin.GetActivityFeedAsync(new ActivityFilter(PageSize: 8))).Rows],
            Aum = await reports.GetAumByAssetClassAsync(),
            RegistrationsByMonth = await RegistrationsByMonthAsync(),
        };
    }

    private async Task<List<(string Month, int Count)>> RegistrationsByMonthAsync()
    {
        var everyone = new { Rows = await AllClientsAsync() };
        var thisMonth = new DateTime(Today.Year, Today.Month, 1);
        return Enumerable.Range(0, 6).Select(i => thisMonth.AddMonths(i - 5))
            .Select(m => (m.ToString("MMM yy"), everyone.Rows.Count(c => { var d = c.CreatedAt.Add(IndiaTime.Offset); return d.Year == m.Year && d.Month == m.Month; })))
            .ToList();
    }

    /// <summary>Every client, a page of 100 at a time (the search never returns more than 100 rows at once).</summary>
    private async Task<List<ClientSearchRow>> AllClientsAsync(string sort = "registered", bool descending = true)
    {
        var all = new List<ClientSearchRow>();
        for (var page = 1; ; page++)
        {
            var batch = await admin.SearchClientsAsync(new ClientSearchCriteria(SortColumn: sort, SortDescending: descending, PageNumber: page, PageSize: 100));
            all.AddRange(batch.Rows);
            if (batch.Rows.Count < 100 || all.Count >= batch.TotalCount) return all;
        }
    }

    public async Task<ActivityPageViewModel> GetActivityPageAsync(ActivityPageViewModel page)
    {
        page.Results = await admin.GetActivityFeedAsync(page.ToFilter());
        page.Clients = await AllClientsAsync("name", descending: false);
        return page;
    }

    public Task<SearchPage<ClientSearchRow>> SearchAsync(ClientSearchCriteria criteria) => admin.SearchClientsAsync(criteria);

    public async Task<AdminClientDetailViewModel?> GetClientAsync(int clientId, int adminId, string tab)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (profile is null) return null;
        await admin.AddActivityAsync(new AdminActivity { AdminUserId = adminId, ClientId = clientId, Action = AdminActions.ViewedClient, Details = $"Opened the {tab} tab.", CreatedAt = Now });
        return new AdminClientDetailViewModel
        {
            Profile = profile,
            Readiness = ReadinessService.Evaluate(profile, Today),
            Steps = OnboardingRequirements.Steps(profile, Today),
            History = await onboarding.GetHistoryAsync(clientId),
            Assistance = await onboarding.GetAssistanceAsync(clientId),
            Activity = await admin.GetActivityAsync(clientId),
            Portfolio = profile.Onboarding.Status == OnboardingStatuses.InvestmentReady || profile.Onboarding.InvestmentReadyAt is not null
                ? await portfolio.GetPortfolioAsync(clientId) : null,
            AiLog = await aiLog.GetRecentAsync(clientId, 10),
            Tab = tab,
            NextStatuses = OnboardingStatusMachine.NextStatuses(profile.Onboarding.Status),
        };
    }

    public async Task<DocumentFile?> GetDocumentAsync(int clientId, int documentId, int adminId)
    {
        var file = await clients.GetDocumentFileAsync(clientId, documentId);
        if (file is not null)
            await admin.AddActivityAsync(new AdminActivity { AdminUserId = adminId, ClientId = clientId, Action = AdminActions.ViewedDocument, Details = file.FileName, CreatedAt = Now });
        return file;
    }

    public async Task<AdminReportsViewModel> GetReportsAsync() => new()
    {
        AumByAssetClass = await reports.GetAumByAssetClassAsync(),
        Funnel = await reports.GetOnboardingFunnelAsync(),
        ByType = await reports.GetClientsByTypeAndStatusAsync(),
        TopSchemes = await reports.GetTopSchemesAsync(),
        Counts = await admin.GetDashboardCountsAsync(),
    };
}
