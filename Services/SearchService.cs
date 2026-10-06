using System.Security.Claims;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>One result in the Ctrl+K search. Icon is a Bootstrap Icons name without "bi-".</summary>
public record SearchHit(string Kind, string Title, string Sub, string Url, string Icon);

public interface ISearchService
{
    /// <summary>
    /// Pages, funds and stocks for a client; pages and clients for an admin. Each role only ever sees what its own
    /// pages would show: a client never finds another client, and an admin isn't offered investing pages.
    /// </summary>
    Task<IReadOnlyList<SearchHit>> SearchAsync(ClaimsPrincipal user, string? query, int take = 12, CancellationToken ct = default);
}

public sealed class SearchService(IInvestmentRepository investments, IAdminRepository admin) : ISearchService
{
    private record PageEntry(string Title, string Url, string Icon, string Keywords);

    private static readonly PageEntry[] ClientPages =
    [
        new("Dashboard", "/Client/Dashboard", "grid-1x2", "home overview summary portfolio value"),
        new("AI insights", "/Investment/Insights", "stars", "health check diversification concentration risk cost contributors ai"),
        new("AI suggestions", "/Investment/Suggestions", "magic", "recommend suggest rebalance what to buy ai"),
        new("Explore funds", "/Investment/Schemes", "compass", "mutual funds schemes browse buy nav"),
        new("Stocks", "/Investment/Stocks", "graph-up-arrow", "shares equity companies"),
        new("Compare", "/Investment/Compare", "layout-split", "side by side versus vs funds stocks chart"),
        new("Holdings", "/Investment/Holdings", "briefcase", "portfolio units profit loss p&l gain"),
        new("SIPs", "/Investment/Sip", "arrow-repeat", "systematic investment plan monthly instalments"),
        new("Transactions", "/Investment/Transactions", "receipt", "ledger orders history purchases redemptions"),
        new("Goals", "/Investment/Goals", "bullseye", "planner retirement education home monte carlo"),
        new("SIP calculator", "/Investment/Calculator", "calculator", "scenario future value compounding what if"),
        new("Stress test", "/Investment/StressTest", "activity", "crash shock 2008 covid scenario risk"),
        new("Risk profile", "/Investment/RiskProfile", "speedometer", "questionnaire risk appetite"),
        new("Reports", "/Reports", "file-earmark-bar-graph", "statement export csv pdf print"),
        new("My application", "/Onboarding/Review", "person-vcard", "onboarding kyc profile documents nominee bank"),
        new("Profile and settings", "/Account/Profile", "person-gear", "password theme dark mode account settings"),
    ];

    private static readonly PageEntry[] AdminPages =
    [
        new("Dashboard", "/Admin", "speedometer2", "home overview operations counts"),
        new("Clients", "/Admin/Clients", "people", "search list investors"),
        new("Awaiting review", "/Admin/Clients?status=" + OnboardingStatuses.SubmittedForVerification, "inbox", "queue submitted verification pending"),
        new("Changes requested", "/Admin/Clients?status=" + OnboardingStatuses.ChangesRequested, "arrow-counterclockwise", "corrections"),
        new("Investment ready", "/Admin/Clients?status=" + OnboardingStatuses.InvestmentReady, "check2-circle", "activated ready"),
        new("Activity log", "/Admin/Activity", "clock-history", "audit history events notes reviews assisted"),
        new("Reports", "/Reports/Admin", "bar-chart-line", "aum funnel analytics"),
        new("Profile and settings", "/Account/Profile", "person-gear", "password theme dark mode account settings"),
    ];

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(ClaimsPrincipal user, string? query, int take = 12, CancellationToken ct = default)
    {
        var q = (query ?? "").Trim();
        var isAdmin = user.IsInRole(Roles.Admin);
        var pages = (isAdmin ? AdminPages : ClientPages)
            .Select(p => (Entry: p, Score: Score(q, p.Title, p.Keywords)))
            .Where(p => p.Score > 0)
            .OrderByDescending(p => p.Score)
            .Select(p => new SearchHit("Pages", p.Entry.Title, "Go to page", p.Entry.Url, p.Entry.Icon))
            .ToList();
        if (q.Length == 0) return pages.Take(take).ToList();

        var hits = new List<SearchHit>();
        if (isAdmin)
        {
            if (q.Length >= 2)
            {
                var found = await admin.SearchClientsAsync(new ClientSearchCriteria(SearchText: q, SortColumn: "name", SortDescending: false, PageSize: 6), ct);
                hits.AddRange(found.Rows.Select(c => new SearchHit("Clients", c.FullName,
                    $"{c.DemoUcc} · {OnboardingStatuses.Label(c.Status)} · {c.Email}", $"/Admin/Client/{c.ClientId}", "person")));
            }
        }
        else if (user.IsInRole(Roles.Client))
        {
            var schemes = await investments.GetSchemesAsync(ct: ct);
            hits.AddRange(schemes
                .Select(s => (Scheme: s, Score: Score(q, s.SchemeName, $"{s.Category} {s.FundHouse} {s.AssetClass} {s.SchemeCode}")))
                .Where(x => x.Score > 0)
                .OrderBy(x => x.Scheme.IsStock).ThenByDescending(x => x.Score).ThenBy(x => x.Scheme.SchemeName)
                .Take(8)
                .Select(x => new SearchHit(x.Scheme.IsStock ? "Stocks" : "Funds", x.Scheme.SchemeName,
                    $"{x.Scheme.Category} · {(x.Scheme.IsStock ? "share price" : "NAV")} ₹{x.Scheme.Nav:N2} · {x.Scheme.RiskLevel} risk",
                    $"/Investment/Scheme/{x.Scheme.SchemeId}", x.Scheme.IsStock ? "graph-up-arrow" : "pie-chart")));
        }
        return hits.Concat(pages).Take(take).ToList();
    }

    /// <summary>3 when the title starts with the query, 2 when it contains it, 1 when the keywords do, 0 otherwise. An empty query matches every page.</summary>
    private static int Score(string q, string title, string keywords)
    {
        if (q.Length == 0) return 1;
        if (title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 3;
        if (title.Contains(q, StringComparison.OrdinalIgnoreCase)) return 2;
        return keywords.Contains(q, StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }
}
