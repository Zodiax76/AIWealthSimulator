using System.Data;
using System.Globalization;
using System.Text;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public class ClientReportViewModel
{
    public ClientProfile Profile { get; set; } = new();
    public ReadinessResult Readiness { get; set; } = new();
    public List<StepState> Steps { get; set; } = [];
    public List<VerificationEvent> History { get; set; } = [];
    public PortfolioViewModel? Portfolio { get; set; }
    public TransactionListViewModel Transactions { get; set; } = new();
    public string Report { get; set; } = "profile";
    /// <summary>True on the admin's copy of the page (links go to the admin routes).</summary>
    public bool IsAdminView { get; set; }

    public static readonly (string Key, string Title)[] Reports =
    [
        ("profile", "Client profile"),
        ("onboarding", "Onboarding completion"),
        ("verification", "Verification history"),
        ("investments", "Investment summary"),
        ("holdings", "Holdings and profit/loss"),
        ("transactions", "Transaction history"),
        ("sip", "SIP summary"),
    ];
}

public interface IReportService
{
    Task<ClientReportViewModel?> GetClientReportAsync(int clientId, string report, DateTime? from, DateTime? to, string? type, bool isAdminView);
    /// <summary>A CSV file for one report, or null if the client doesn't exist or the report has no CSV.</summary>
    Task<(string FileName, byte[] Content)?> ExportCsvAsync(int clientId, string report, DateTime? from, DateTime? to, string? type);
}

/// <summary>Client reports (brief §12). The client id always comes from the caller: the client's own cookie, or an admin's route.</summary>
public sealed class ReportService(IClientRepository clients, IOnboardingRepository onboarding, IReportRepository reports, IPortfolioService portfolio, TimeProvider clock)
    : IReportService
{
    private DateTime Today => IndiaTime.Today(clock);

    public async Task<ClientReportViewModel?> GetClientReportAsync(int clientId, string report, DateTime? from, DateTime? to, string? type, bool isAdminView)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (profile is null) return null;
        return new ClientReportViewModel
        {
            Profile = profile,
            Readiness = ReadinessService.Evaluate(profile, Today),
            Steps = OnboardingRequirements.Steps(profile, Today),
            History = await onboarding.GetHistoryAsync(clientId),
            Portfolio = await portfolio.GetPortfolioAsync(clientId),
            Transactions = await portfolio.GetTransactionsAsync(clientId, from, to, type),
            Report = ClientReportViewModel.Reports.Any(r => r.Key == report) ? report : "profile",
            IsAdminView = isAdminView,
        };
    }

    public async Task<(string FileName, byte[] Content)?> ExportCsvAsync(int clientId, string report, DateTime? from, DateTime? to, string? type)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (profile is null) return null;
        var ucc = profile.Client.DemoUcc;
        type = TransactionTypes.All.Contains(type) ? type : null;

        switch (report)
        {
            case "transactions":
                var table = await reports.GetTransactionsTableAsync(new TransactionFilter(clientId, from, to, type, int.MaxValue));
                return ($"{ucc}-transactions.csv", Csv.FromDataTable(table));

            case "holdings":
                var p = await portfolio.GetPortfolioAsync(clientId);
                return ($"{ucc}-holdings.csv", Csv.Build(
                    ["Scheme", "Asset class", "Units", "NAV", "NAV date", "Invested (Rs)", "Current value (Rs)", "Unrealised gain (Rs)", "Realised gain (Rs)"],
                    p!.Holdings.Select(h => new object?[] { h.SchemeName, h.AssetClass, h.Units, h.Nav, h.NavDate, h.InvestedAmount, h.CurrentValue, h.Gain, h.RealizedGain })));

            case "verification":
                var history = await onboarding.GetHistoryAsync(clientId);
                return ($"{ucc}-verification-history.csv", Csv.Build(
                    ["When (UTC)", "Event", "Section", "From", "To", "Remarks", "By", "Role"],
                    history.Select(e => new object?[] { e.CreatedAt, e.EventType, e.SectionCode, e.FromStatus, e.ToStatus, e.Remarks, e.ActorName, e.ActorRole })));

            case "onboarding":
                var sections = OnboardingRequirements.Evaluate(profile, Today);
                return ($"{ucc}-onboarding.csv", Csv.Build(
                    ["Section", "Applies", "Complete", "Missing", "Review", "Remarks", "Last edited by"],
                    sections.Select(s => new object?[] { s.Label, s.Applies ? "Yes" : "No", s.IsComplete ? "Yes" : "No", string.Join("; ", s.MissingItems),
                        ReviewStatuses.Label(s.Review.ReviewStatus), s.Review.ReviewRemarks, Ui.EditorLabel(s.Review.LastEditedByRole) })));

            case "sip":
                var plans = (await portfolio.GetSipPageAsync(clientId)).Plans;
                return ($"{ucc}-sip.csv", Csv.Build(
                    ["Scheme", "Monthly amount (Rs)", "Day", "Started", "Next instalment", "Status", "Instalments paid", "Total invested (Rs)"],
                    plans.Select(s => new object?[] { s.SchemeName, s.MonthlyAmount, s.DayOfMonth, s.StartDate, s.NextInstalmentDate, s.Status, s.InstalmentsPaid, s.TotalInvested })));

            default:
                return null;
        }
    }
}

/// <summary>
/// Writes CSV (RFC 4180): fields with commas, quotes or line breaks are quoted. A cell that starts with = + - or @ is
/// prefixed with a quote mark, so a spreadsheet never runs it as a formula (CSV injection).
/// </summary>
public static class Csv
{
    public static byte[] Build(IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", headers.Select(Field)));
        foreach (var row in rows) sb.AppendLine(string.Join(",", row.Select(v => Field(Format(v)))));
        // The byte-order mark makes Excel open the file as UTF-8, so rupee signs and names show correctly.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public static byte[] FromDataTable(DataTable table) =>
        Build(table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList(), table.Rows.Cast<DataRow>().Select(r => r.ItemArray));

    private static string Format(object? v) => v switch
    {
        null or DBNull => "",
        DateTime d when d.TimeOfDay == TimeSpan.Zero => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.####", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString() ?? "",
    };

    private static string Field(string s)
    {
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' && !decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }
}
