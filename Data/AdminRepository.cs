using System.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

/// <summary>Admin search, dashboard counts and the internal activity log.</summary>
public sealed class AdminRepository(IDb db) : IAdminRepository
{
    /// <summary>Runs usp_SearchClients; the total match count comes back in an OUTPUT parameter.</summary>
    public async Task<SearchPage<ClientSearchRow>> SearchClientsAsync(ClientSearchCriteria c, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("dbo.usp_SearchClients", type: CommandType.StoredProcedure);
        command.AddParam("@SearchText", SqlDbType.NVarChar, string.IsNullOrWhiteSpace(c.SearchText) ? null : c.SearchText.Trim(), 100);
        command.AddParam("@ClientType", SqlDbType.VarChar, string.IsNullOrWhiteSpace(c.ClientType) ? null : c.ClientType, 12);
        command.AddParam("@Status", SqlDbType.VarChar, string.IsNullOrWhiteSpace(c.Status) ? null : c.Status, 30);
        command.AddParam("@SortColumn", SqlDbType.VarChar, c.SortColumn, 20);
        command.AddParam("@SortDescending", SqlDbType.Bit, c.SortDescending);
        command.AddParam("@PageNumber", SqlDbType.Int, c.PageNumber);
        command.AddParam("@PageSize", SqlDbType.Int, c.PageSize);
        var total = command.AddParam("@TotalCount", SqlDbType.Int, null);
        total.Direction = ParameterDirection.Output;

        var rows = new List<ClientSearchRow>();
        await using (var r = await command.ExecuteReaderAsync(ct))
        {
            while (await r.ReadAsync(ct))
            {
                rows.Add(new ClientSearchRow
                {
                    ClientId = r.Int("ClientId"), DemoUcc = r.Str("DemoUcc"), FullName = r.Str("FullName"), Email = r.Str("Email"),
                    Mobile = r.StrOrNull("Mobile"), ClientType = r.StrOrNull("ClientType"), CreatedAt = r.Date("CreatedAt"),
                    Status = r.Str("Status"), CurrentStep = r.Int("CurrentStep"), PrimaryPan = r.StrOrNull("PrimaryPan"),
                    SectionsVerified = r.Int("SectionsVerified"), SectionsApplicable = r.Int("SectionsApplicable"),
                    SectionsNeedingChanges = r.Int("SectionsNeedingChanges"), IsInvestmentReady = r.Bool("IsInvestmentReady"),
                });
            }
        } // an OUTPUT parameter is only filled in once the reader is closed
        return new SearchPage<ClientSearchRow>(rows, total.Value is int n ? n : 0, Math.Max(1, c.PageNumber), c.PageSize);
    }

    public async Task<DashboardCounts> GetDashboardCountsAsync(CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("dbo.usp_GetAdminDashboardCounts", type: CommandType.StoredProcedure);
        await using var r = await command.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return new DashboardCounts();
        int N(string column) => r.IntOrNull(column) ?? 0;   // SUM of no rows is NULL
        return new DashboardCounts
        {
            TotalClients = N("TotalClients"), AwaitingVerification = N("AwaitingVerification"), IncompleteOnboarding = N("IncompleteOnboarding"),
            ChangesRequested = N("ChangesRequested"), Verified = N("Verified"), InvestmentReady = N("InvestmentReady"), Rejected = N("Rejected"),
        };
    }

    public async Task AddActivityAsync(AdminActivity a, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            INSERT dbo.AdminActivityLog (AdminUserId, ClientId, Action, Details, CreatedAt)
            VALUES (@AdminUserId, @ClientId, @Action, @Details, @At);
            """);
        command.AddParam("@AdminUserId", SqlDbType.Int, a.AdminUserId);
        command.AddParam("@ClientId", SqlDbType.Int, a.ClientId);
        command.AddParam("@Action", SqlDbType.VarChar, a.Action, 30);
        command.AddParam("@Details", SqlDbType.NVarChar, WorkflowSql.Truncate(a.Details, 1000), 1000);
        command.AddParam("@At", SqlDbType.DateTime2, a.CreatedAt);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<AdminActivity>> GetActivityAsync(int clientId, int take = 50, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT TOP (@Take) a.ActivityId, a.AdminUserId, u.FullName AS AdminName, a.ClientId, a.Action, a.Details, a.CreatedAt
            FROM dbo.AdminActivityLog a
            JOIN dbo.Users u ON u.UserId = a.AdminUserId
            WHERE a.ClientId = @ClientId
            ORDER BY a.CreatedAt DESC, a.ActivityId DESC;
            """);
        command.AddParam("@Take", SqlDbType.Int, take);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<AdminActivity>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new AdminActivity
            {
                ActivityId = r.Long("ActivityId"), AdminUserId = r.Int("AdminUserId"), AdminName = r.Str("AdminName"),
                ClientId = r.IntOrNull("ClientId"), Action = r.Str("Action"), Details = r.StrOrNull("Details"), CreatedAt = r.Date("CreatedAt"),
            });
        }
        return list;
    }
}
