using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>Admin reports (stored procedures) and the transaction export (a DataTable filled by SqlDataAdapter).</summary>
public sealed class ReportRepository(IDb db) : IReportRepository
{
    public Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync(CancellationToken ct = default) =>
        ReadAsync("dbo.usp_Report_AumByAssetClass", null, r => new AumByAssetClassRow
        {
            AssetClass = r.Str("AssetClass"), Aum = Math.Round(r.Dec("Aum"), 2), Invested = r.Dec("Invested"), Investors = r.Int("Investors"),
        }, ct);

    public Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync(CancellationToken ct = default) =>
        ReadAsync("dbo.usp_Report_OnboardingFunnel", null, r => new OnboardingFunnelRow
        {
            StageOrder = r.Int("StageOrder"), Stage = r.Str("Stage"), Clients = r.Int("Clients"),
        }, ct);

    public Task<List<ClientsByTypeRow>> GetClientsByTypeAndStatusAsync(CancellationToken ct = default) =>
        ReadAsync("dbo.usp_Report_ClientsByTypeAndStatus", null, r => new ClientsByTypeRow
        {
            ClientType = r.Str("ClientType"), Status = r.Str("Status"), Clients = r.Int("Clients"),
        }, ct);

    public Task<List<TopSchemeRow>> GetTopSchemesAsync(int top = 5, CancellationToken ct = default) =>
        ReadAsync("dbo.usp_Report_TopSchemes", c => c.AddParam("@Top", SqlDbType.Int, top), r => new TopSchemeRow
        {
            SchemeId = r.Int("SchemeId"), SchemeName = r.Str("SchemeName"), Category = r.Str("Category"), AssetClass = r.Str("AssetClass"),
            Aum = Math.Round(r.Dec("Aum"), 2), Investors = r.Int("Investors"),
        }, ct);

    /// <summary>
    /// SqlDataAdapter runs the SELECT and copies every row into a DataTable in one call (Fill). A table of rows with
    /// named columns is exactly what a CSV export needs.
    /// </summary>
    public async Task<DataTable> GetTransactionsTableAsync(TransactionFilter f, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT t.TransactionDate AS [Date], s.SchemeName AS [Scheme], t.TransactionType AS [Type],
                   t.Amount AS [Amount (Rs)], t.Units, t.Nav AS [NAV], t.NavDate AS [NAV date], t.RealizedGain AS [Realised gain (Rs)]
            FROM dbo.Transactions t
            JOIN dbo.MutualFundSchemes s ON s.SchemeId = t.SchemeId
            WHERE t.ClientId = @ClientId
              AND (@From IS NULL OR t.TransactionDate >= @From)
              AND (@To IS NULL OR t.TransactionDate < DATEADD(DAY, 1, @To))
              AND (@Type IS NULL OR t.TransactionType = @Type)
            ORDER BY t.TransactionDate DESC, t.TransactionId DESC;
            """);
        command.AddParam("@ClientId", SqlDbType.Int, f.ClientId);
        command.AddParam("@From", SqlDbType.DateTime2, f.From?.Date);
        command.AddParam("@To", SqlDbType.DateTime2, f.To?.Date);
        command.AddParam("@Type", SqlDbType.VarChar, string.IsNullOrWhiteSpace(f.TransactionType) ? null : f.TransactionType, 12);
        using var adapter = new SqlDataAdapter(command);
        var table = new DataTable("Transactions");
        adapter.Fill(table);
        return table;
    }

    private async Task<List<T>> ReadAsync<T>(string procedure, Action<SqlCommand>? addParameters, Func<SqlDataReader, T> map, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(procedure, type: CommandType.StoredProcedure);
        addParameters?.Invoke(command);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<T>();
        while (await r.ReadAsync(ct)) list.Add(map(r));
        return list;
    }
}
