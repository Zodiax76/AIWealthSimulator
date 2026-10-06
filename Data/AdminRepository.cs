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
        command.AddParam("@CreatedFrom", SqlDbType.DateTime2, c.CreatedFrom);
        command.AddParam("@CreatedBefore", SqlDbType.DateTime2, c.CreatedBefore);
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
                    Status = r.Str("Status"), CurrentStep = r.Int("CurrentStep"), SubmittedAt = r.DateOrNull("SubmittedAt"), PrimaryPan = r.StrOrNull("PrimaryPan"),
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

    public async Task<SearchPage<ActivityRecord>> GetActivityFeedAsync(ActivityFilter filter, CancellationToken ct = default)
    {
        var types = filter.Types;
        var typeClause = types is null ? "" : $"AND f.EventType IN ({string.Join(", ", types.Select((_, i) => $"@T{i}"))})";
        await using var connection = await db.OpenAsync(ct);
        // Workflow events and admin actions in one list; each part reads its own table, and the paging runs on the union.
        await using var command = connection.Command($"""
            WITH feed AS (
                SELECT CAST('history' AS VARCHAR(10)) AS Source, h.HistoryId AS Id, h.CreatedAt, h.ClientId, h.EventType, h.SectionCode,
                       h.FromStatus, h.ToStatus, CAST(h.Remarks AS NVARCHAR(1000)) AS Remarks, u.FullName AS ActorName, h.ActorRole
                FROM dbo.ClientVerificationHistory h
                JOIN dbo.Users u ON u.UserId = h.ActorUserId
                UNION ALL
                SELECT 'admin', a.ActivityId, a.CreatedAt, a.ClientId, a.Action, NULL, NULL, NULL, a.Details, u.FullName, @AdminRole
                FROM dbo.AdminActivityLog a
                JOIN dbo.Users u ON u.UserId = a.AdminUserId
            )
            SELECT f.Source, f.Id, f.CreatedAt, f.ClientId, f.EventType, f.SectionCode, f.FromStatus, f.ToStatus, f.Remarks, f.ActorName, f.ActorRole,
                   cu.FullName AS ClientName, c.DemoUcc AS ClientUcc, COUNT(*) OVER () AS TotalCount
            FROM feed f
            LEFT JOIN dbo.Clients c ON c.ClientId = f.ClientId
            LEFT JOIN dbo.Users cu ON cu.UserId = c.UserId
            WHERE (@ClientId IS NULL OR f.ClientId = @ClientId)
              AND (@From IS NULL OR f.CreatedAt >= @From)
              AND (@To IS NULL OR f.CreatedAt < @To)
              {typeClause}
            ORDER BY f.CreatedAt DESC, f.Id DESC
            OFFSET @Skip ROWS FETCH NEXT @Take ROWS ONLY;
            """);
        command.AddParam("@AdminRole", SqlDbType.VarChar, EditorRoles.Admin, 10);
        command.AddParam("@ClientId", SqlDbType.Int, filter.ClientId);
        command.AddParam("@From", SqlDbType.DateTime2, filter.From);
        command.AddParam("@To", SqlDbType.DateTime2, filter.To);
        command.AddParam("@Skip", SqlDbType.Int, (Math.Max(1, filter.PageNumber) - 1) * filter.PageSize);
        command.AddParam("@Take", SqlDbType.Int, filter.PageSize);
        for (var i = 0; i < (types?.Length ?? 0); i++) command.AddParam($"@T{i}", SqlDbType.VarChar, types![i], 30);

        await using var r = await command.ExecuteReaderAsync(ct);
        var rows = new List<ActivityRecord>();
        var total = 0;
        while (await r.ReadAsync(ct))
        {
            total = r.Int("TotalCount");
            rows.Add(new ActivityRecord
            {
                Source = r.Str("Source"), Id = r.Long("Id"), CreatedAt = r.Date("CreatedAt"), ClientId = r.IntOrNull("ClientId"),
                EventType = r.Str("EventType"), SectionCode = r.StrOrNull("SectionCode"), FromStatus = r.StrOrNull("FromStatus"), ToStatus = r.StrOrNull("ToStatus"),
                Remarks = r.StrOrNull("Remarks"), ActorName = r.Str("ActorName"), ActorRole = r.Str("ActorRole"),
                ClientName = r.StrOrNull("ClientName"), ClientUcc = r.StrOrNull("ClientUcc"),
            });
        }
        return new SearchPage<ActivityRecord>(rows, total, Math.Max(1, filter.PageNumber), filter.PageSize);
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
