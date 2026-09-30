using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>Schemes, NAV history, holdings, the transaction ledger, SIP plans and goals, with ADO.NET.</summary>
public sealed class InvestmentRepository(IDb db) : IInvestmentRepository
{
    private const string SelectScheme = """
        SELECT s.*, ISNULL(l.Nav, s.StartNav) AS Nav, ISNULL(l.NavDate, '2023-01-02') AS NavDate
        FROM dbo.MutualFundSchemes s
        LEFT JOIN dbo.vw_LatestNav l ON l.SchemeId = s.SchemeId
        """;

    public async Task<List<MutualFundScheme>> GetSchemesAsync(bool activeOnly = true, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(SelectScheme + " WHERE (@ActiveOnly = 0 OR s.IsActive = 1) ORDER BY s.AssetClass, s.Category, s.SchemeName;");
        command.AddParam("@ActiveOnly", SqlDbType.Bit, activeOnly);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<MutualFundScheme>();
        while (await r.ReadAsync(ct)) list.Add(ReadScheme(r));
        return list;
    }

    public async Task<MutualFundScheme?> GetSchemeAsync(int schemeId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(SelectScheme + " WHERE s.SchemeId = @SchemeId;");
        command.AddParam("@SchemeId", SqlDbType.Int, schemeId);
        await using var r = await command.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadScheme(r) : null;
    }

    public async Task<List<NavPoint>> GetNavHistoryAsync(int schemeId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(
            "SELECT SchemeId, NavDate, Nav FROM dbo.NAVHistory WHERE SchemeId = @SchemeId AND NavDate BETWEEN @From AND @To ORDER BY NavDate;");
        command.AddParam("@SchemeId", SqlDbType.Int, schemeId);
        command.AddParam("@From", SqlDbType.Date, from.Date);
        command.AddParam("@To", SqlDbType.Date, to.Date);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<NavPoint>();
        while (await r.ReadAsync(ct)) list.Add(new NavPoint(r.Int("SchemeId"), r.Date("NavDate"), r.Dec("Nav")));
        return list;
    }

    public async Task<Dictionary<int, DateTime>> GetLatestNavDatesAsync(CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT SchemeId, MAX(NavDate) AS NavDate FROM dbo.NAVHistory GROUP BY SchemeId;");
        await using var r = await command.ExecuteReaderAsync(ct);
        var map = new Dictionary<int, DateTime>();
        while (await r.ReadAsync(ct)) map[r.Int("SchemeId")] = r.Date("NavDate");
        return map;
    }

    /// <summary>Adds many NAV rows at once with SqlBulkCopy, ADO.NET's fast bulk insert.</summary>
    public async Task AddNavPointsAsync(IReadOnlyList<NavPoint> points, CancellationToken ct = default)
    {
        if (points.Count == 0) return;
        var table = new DataTable();
        table.Columns.Add("SchemeId", typeof(int));
        table.Columns.Add("NavDate", typeof(DateTime));
        table.Columns.Add("Nav", typeof(decimal));
        foreach (var p in points) table.Rows.Add(p.SchemeId, p.NavDate.Date, p.Nav);

        await using var connection = await db.OpenAsync(ct);
        using var bulk = new SqlBulkCopy(connection) { DestinationTableName = "dbo.NAVHistory" };
        bulk.ColumnMappings.Add("SchemeId", "SchemeId");
        bulk.ColumnMappings.Add("NavDate", "NavDate");
        bulk.ColumnMappings.Add("Nav", "Nav");
        await bulk.WriteToServerAsync(table, ct);
    }

    public async Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("dbo.usp_GetClientPortfolio", type: CommandType.StoredProcedure);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<PortfolioHolding>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new PortfolioHolding
            {
                ClientId = clientId, SchemeId = r.Int("SchemeId"), Units = r.Dec("Units"), InvestedAmount = r.Dec("InvestedAmount"),
                RealizedGain = r.Dec("RealizedGain"), UpdatedAt = r.Date("UpdatedAt"), SchemeName = r.Str("SchemeName"), InstrumentType = r.Str("InstrumentType"),
                Category = r.Str("Category"), AssetClass = r.Str("AssetClass"), RiskLevel = r.Str("RiskLevel"),
                Nav = r.Dec("Nav"), NavDate = r.Date("NavDate"),
            });
        }
        return list;
    }

    public async Task<List<Transaction>> GetTransactionsAsync(TransactionFilter f, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        // Each filter is optional: "@From IS NULL OR ..." switches it off when no value is given.
        await using var command = connection.Command("""
            SELECT TOP (@Take) t.*, s.SchemeName, s.AssetClass
            FROM dbo.Transactions t
            JOIN dbo.MutualFundSchemes s ON s.SchemeId = t.SchemeId
            WHERE t.ClientId = @ClientId
              AND (@From IS NULL OR t.TransactionDate >= @From)
              AND (@To IS NULL OR t.TransactionDate < DATEADD(DAY, 1, @To))
              AND (@Type IS NULL OR t.TransactionType = @Type)
            ORDER BY t.TransactionDate DESC, t.TransactionId DESC;
            """);
        command.AddParam("@Take", SqlDbType.Int, f.Take);
        command.AddParam("@ClientId", SqlDbType.Int, f.ClientId);
        command.AddParam("@From", SqlDbType.DateTime2, f.From?.Date);
        command.AddParam("@To", SqlDbType.DateTime2, f.To?.Date);
        command.AddParam("@Type", SqlDbType.VarChar, string.IsNullOrWhiteSpace(f.TransactionType) ? null : f.TransactionType, 12);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<Transaction>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new Transaction
            {
                TransactionId = r.Long("TransactionId"), ClientId = f.ClientId, SchemeId = r.Int("SchemeId"),
                TransactionType = r.Str("TransactionType"), Amount = r.Dec("Amount"), Units = r.Dec("Units"), Nav = r.Dec("Nav"),
                NavDate = r.Date("NavDate"), CostOfUnitsSold = r.DecOrNull("CostOfUnitsSold"), RealizedGain = r.DecOrNull("RealizedGain"),
                SipPlanId = r.IntOrNull("SipPlanId"), TransactionDate = r.Date("TransactionDate"),
                SchemeName = r.Str("SchemeName"), AssetClass = r.Str("AssetClass"),
            });
        }
        return list;
    }

    /// <summary>
    /// One simulated order, all or nothing:
    ///   1. find the NAV for the order date;
    ///   2. read the holding with UPDLOCK, so a second order for the same holding waits until this one commits;
    ///   3. work out units, cost and gain (TradeMath);
    ///   4. write the ledger row, update the holding and, for a SIP instalment, move the plan to next month;
    ///   5. commit.
    /// Any error before step 5 rolls everything back.
    /// </summary>
    public async Task<TradeResult> ExecuteTradeAsync(TradeRequest q, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        decimal nav; DateTime navDate;
        await using (var command = connection.Command("""
            SELECT TOP (1) n.Nav, n.NavDate
            FROM dbo.NAVHistory n JOIN dbo.MutualFundSchemes s ON s.SchemeId = n.SchemeId
            WHERE n.SchemeId = @SchemeId AND s.IsActive = 1 AND n.NavDate <= @Date
            ORDER BY n.NavDate DESC;
            """, tx))
        {
            command.AddParam("@SchemeId", SqlDbType.Int, q.SchemeId);
            command.AddParam("@Date", SqlDbType.Date, q.At.Date);
            await using var r = await command.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new BusinessRuleException("This scheme has no NAV for that date or is closed.");
            nav = r.Dec("Nav");
            navDate = r.Date("NavDate");
        }

        decimal heldUnits = 0, invested = 0;
        var hasHolding = false;
        await using (var command = connection.Command("""
            SELECT Units, InvestedAmount FROM dbo.PortfolioHoldings WITH (UPDLOCK, HOLDLOCK)
            WHERE ClientId = @ClientId AND SchemeId = @SchemeId;
            """, tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, q.ClientId);
            command.AddParam("@SchemeId", SqlDbType.Int, q.SchemeId);
            await using var r = await command.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { hasHolding = true; heldUnits = r.Dec("Units"); invested = r.Dec("InvestedAmount"); }
        }

        var outcome = q.TransactionType == TransactionTypes.Redemption
            ? TradeMath.Redeem(heldUnits, invested, q.Amount, nav, q.RedeemAll)
            : TradeMath.Buy(heldUnits, invested, q.Amount, nav);

        await using (var command = connection.Command(hasHolding
            ? "UPDATE dbo.PortfolioHoldings SET Units = @Units, InvestedAmount = @Invested, UpdatedAt = @At WHERE ClientId = @ClientId AND SchemeId = @SchemeId;"
            : "INSERT dbo.PortfolioHoldings (ClientId, SchemeId, Units, InvestedAmount, UpdatedAt) VALUES (@ClientId, @SchemeId, @Units, @Invested, @At);", tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, q.ClientId);
            command.AddParam("@SchemeId", SqlDbType.Int, q.SchemeId);
            command.AddDecimal("@Units", outcome.NewUnits, 18, 4);
            command.AddDecimal("@Invested", outcome.NewInvested, 18, 2);
            command.AddParam("@At", SqlDbType.DateTime2, q.At);
            await command.ExecuteNonQueryAsync(ct);
        }

        long transactionId;
        await using (var command = connection.Command("""
            INSERT dbo.Transactions (ClientId, SchemeId, TransactionType, Amount, Units, Nav, NavDate, CostOfUnitsSold, RealizedGain, SipPlanId, TransactionDate)
            OUTPUT INSERTED.TransactionId
            VALUES (@ClientId, @SchemeId, @Type, @Amount, @Units, @Nav, @NavDate, @Cost, @Gain, @SipPlanId, @At);
            """, tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, q.ClientId);
            command.AddParam("@SchemeId", SqlDbType.Int, q.SchemeId);
            command.AddParam("@Type", SqlDbType.VarChar, q.TransactionType, 12);
            command.AddDecimal("@Amount", outcome.Amount, 18, 2);
            command.AddDecimal("@Units", outcome.Units, 18, 4);
            command.AddDecimal("@Nav", nav, 18, 4);
            command.AddParam("@NavDate", SqlDbType.Date, navDate);
            command.AddDecimal("@Cost", outcome.CostOfUnitsSold, 18, 2);
            command.AddDecimal("@Gain", outcome.RealizedGain, 18, 2);
            command.AddParam("@SipPlanId", SqlDbType.Int, q.SipPlanId);
            command.AddParam("@At", SqlDbType.DateTime2, q.At);
            transactionId = (long)(await command.ExecuteScalarAsync(ct))!;
        }

        if (q.SipPlanId is { } planId)
        {
            // Only the instalment that is actually due moves the plan on, so the same instalment can't be paid twice.
            await using var command = connection.Command("""
                UPDATE dbo.SIPPlans SET NextInstalmentDate = DATEADD(MONTH, 1, NextInstalmentDate), UpdatedAt = SYSUTCDATETIME()
                WHERE SipPlanId = @PlanId AND ClientId = @ClientId AND Status = 'Active' AND NextInstalmentDate = @Date;
                """, tx);
            command.AddParam("@PlanId", SqlDbType.Int, planId);
            command.AddParam("@ClientId", SqlDbType.Int, q.ClientId);
            command.AddParam("@Date", SqlDbType.Date, q.At.Date);
            if (await command.ExecuteNonQueryAsync(ct) == 0) throw new ConcurrencyException("This SIP instalment has already been processed.");
        }

        await tx.CommitAsync(ct);
        return new TradeResult(transactionId, outcome.Units, nav, navDate, outcome.Amount, outcome.RealizedGain);
    }

    public async Task<List<SipPlan>> GetSipPlansAsync(int clientId, CancellationToken ct = default) =>
        await ReadPlansAsync("WHERE p.ClientId = @ClientId", c => c.AddParam("@ClientId", SqlDbType.Int, clientId), ct);

    public async Task<List<SipPlan>> GetDueSipPlansAsync(int? clientId, DateTime asOf, CancellationToken ct = default) =>
        await ReadPlansAsync("WHERE p.Status = 'Active' AND p.NextInstalmentDate <= @AsOf AND (@ClientId IS NULL OR p.ClientId = @ClientId)", c =>
        {
            c.AddParam("@AsOf", SqlDbType.Date, asOf.Date);
            c.AddParam("@ClientId", SqlDbType.Int, clientId);
        }, ct);

    public async Task<int> CreateSipPlanAsync(SipPlan plan, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            INSERT dbo.SIPPlans (ClientId, SchemeId, MonthlyAmount, DayOfMonth, StartDate, NextInstalmentDate, Status, CreatedAt, UpdatedAt)
            OUTPUT INSERTED.SipPlanId
            VALUES (@ClientId, @SchemeId, @Amount, @Day, @Start, @Start, 'Active', @At, @At);
            """);
        command.AddParam("@ClientId", SqlDbType.Int, plan.ClientId);
        command.AddParam("@SchemeId", SqlDbType.Int, plan.SchemeId);
        command.AddDecimal("@Amount", plan.MonthlyAmount);
        command.AddParam("@Day", SqlDbType.TinyInt, plan.DayOfMonth);
        command.AddParam("@Start", SqlDbType.Date, plan.StartDate.Date);
        command.AddParam("@At", SqlDbType.DateTime2, plan.CreatedAt);
        return (int)(await command.ExecuteScalarAsync(ct))!;
    }

    public async Task UpdateSipStatusAsync(int clientId, int sipPlanId, string status, DateTime at, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(
            "UPDATE dbo.SIPPlans SET Status = @Status, UpdatedAt = @At WHERE SipPlanId = @PlanId AND ClientId = @ClientId AND Status <> 'Cancelled';");
        command.AddParam("@Status", SqlDbType.VarChar, status, 10);
        command.AddParam("@At", SqlDbType.DateTime2, at);
        command.AddParam("@PlanId", SqlDbType.Int, sipPlanId);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        if (await command.ExecuteNonQueryAsync(ct) == 0) throw new BusinessRuleException("That SIP was not found or is already cancelled.");
    }

    public async Task<List<Goal>> GetGoalsAsync(int clientId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.Goals WHERE ClientId = @ClientId ORDER BY TargetYear, GoalId;");
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<Goal>();
        while (await r.ReadAsync(ct)) list.Add(ReadGoal(r));
        return list;
    }

    public async Task<Goal?> GetGoalAsync(int clientId, int goalId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.Goals WHERE ClientId = @ClientId AND GoalId = @GoalId;");
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        command.AddParam("@GoalId", SqlDbType.Int, goalId);
        await using var r = await command.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? ReadGoal(r) : null;
    }

    public async Task<int> SaveGoalAsync(Goal g, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(g.GoalId == 0
            ? """
              INSERT dbo.Goals (ClientId, Name, TargetAmountToday, TargetYear, InflationPercent, MonthlySip, StepUpPercent, EarmarkPercent)
              OUTPUT INSERTED.GoalId
              VALUES (@ClientId, @Name, @Target, @Year, @Inflation, @Sip, @StepUp, @Earmark);
              """
            : """
              UPDATE dbo.Goals
              SET Name = @Name, TargetAmountToday = @Target, TargetYear = @Year, InflationPercent = @Inflation,
                  MonthlySip = @Sip, StepUpPercent = @StepUp, EarmarkPercent = @Earmark
              OUTPUT INSERTED.GoalId
              WHERE GoalId = @GoalId AND ClientId = @ClientId;
              """);
        command.AddParam("@GoalId", SqlDbType.Int, g.GoalId);
        command.AddParam("@ClientId", SqlDbType.Int, g.ClientId);
        command.AddParam("@Name", SqlDbType.NVarChar, g.Name, 100);
        command.AddDecimal("@Target", g.TargetAmountToday);
        command.AddParam("@Year", SqlDbType.Int, g.TargetYear);
        command.AddDecimal("@Inflation", g.InflationPercent, 5, 2);
        command.AddDecimal("@Sip", g.MonthlySip);
        command.AddDecimal("@StepUp", g.StepUpPercent, 5, 2);
        command.AddDecimal("@Earmark", g.EarmarkPercent, 5, 2);
        return await command.ExecuteScalarAsync(ct) as int? ?? throw new BusinessRuleException("Goal not found.");
    }

    public async Task DeleteGoalAsync(int clientId, int goalId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("DELETE dbo.Goals WHERE ClientId = @ClientId AND GoalId = @GoalId;");
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        command.AddParam("@GoalId", SqlDbType.Int, goalId);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<List<SipPlan>> ReadPlansAsync(string where, Action<SqlCommand> addParameters, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command($"""
            SELECT p.*, s.SchemeName,
                   (SELECT COUNT(*) FROM dbo.Transactions t WHERE t.SipPlanId = p.SipPlanId) AS InstalmentsPaid,
                   (SELECT ISNULL(SUM(t.Amount), 0) FROM dbo.Transactions t WHERE t.SipPlanId = p.SipPlanId) AS TotalInvested
            FROM dbo.SIPPlans p
            JOIN dbo.MutualFundSchemes s ON s.SchemeId = p.SchemeId
            {where}
            ORDER BY p.NextInstalmentDate, p.SipPlanId;
            """);   // "where" is one of two fixed strings in this class, never user input
        addParameters(command);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<SipPlan>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new SipPlan
            {
                SipPlanId = r.Int("SipPlanId"), ClientId = r.Int("ClientId"), SchemeId = r.Int("SchemeId"), MonthlyAmount = r.Dec("MonthlyAmount"),
                DayOfMonth = r.Int("DayOfMonth"), StartDate = r.Date("StartDate"), NextInstalmentDate = r.Date("NextInstalmentDate"),
                Status = r.Str("Status"), CreatedAt = r.Date("CreatedAt"), SchemeName = r.Str("SchemeName"),
                InstalmentsPaid = r.Int("InstalmentsPaid"), TotalInvested = r.Dec("TotalInvested"),
            });
        }
        return list;
    }

    private static MutualFundScheme ReadScheme(SqlDataReader r) => new()
    {
        SchemeId = r.Int("SchemeId"), SchemeCode = r.Str("SchemeCode"), SchemeName = r.Str("SchemeName"), InstrumentType = r.Str("InstrumentType"), FundHouse = r.Str("FundHouse"),
        Category = r.Str("Category"), AssetClass = r.Str("AssetClass"), RiskLevel = r.Str("RiskLevel"), ExpenseRatio = r.Dec("ExpenseRatio"),
        MinInvestment = r.Dec("MinInvestment"), MinSipAmount = r.Dec("MinSipAmount"), ExitLoad = r.Str("ExitLoad"), Description = r.Str("Description"),
        StartNav = r.Dec("StartNav"), SimulatedReturnPercent = r.Dec("SimulatedReturnPercent"),
        SimulatedVolatilityPercent = r.Dec("SimulatedVolatilityPercent"), IsActive = r.Bool("IsActive"),
        Nav = r.Dec("Nav"), NavDate = r.Date("NavDate"),
    };

    private static Goal ReadGoal(SqlDataReader r) => new()
    {
        GoalId = r.Int("GoalId"), ClientId = r.Int("ClientId"), Name = r.Str("Name"), TargetAmountToday = r.Dec("TargetAmountToday"),
        TargetYear = r.Int("TargetYear"), InflationPercent = r.Dec("InflationPercent"), MonthlySip = r.Dec("MonthlySip"),
        StepUpPercent = r.Dec("StepUpPercent"), EarmarkPercent = r.Dec("EarmarkPercent"), CreatedAt = r.Date("CreatedAt"),
    };
}
