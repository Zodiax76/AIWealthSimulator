using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace AIWealthSimulator.Tests;

/// <summary>
/// Builds a second throwaway database with all four set-up scripts (including 03_SeedDemoData.sql) and checks that the
/// SQL seed and the in-memory demo world agree: the same clients and statuses, and exactly the same NAVs.
/// </summary>
public sealed class SeededSqlDatabase : IAsyncLifetime
{
    public const string Name = "AIWealthSimulatorDB_SeedTests";
    public string ConnectionString { get; } = new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = Name }.ConnectionString;

    public async Task InitializeAsync()
    {
        if (!SqlTestDatabase.Available) return;
        await DropAsync();
        await SqlScriptRunner.RunAsync(SqlTestDatabase.Server, SqlScriptRunner.FindScriptsFolder(AppContext.BaseDirectory)!, SqlScriptRunner.SetupScripts, Name);
    }

    public async Task DisposeAsync()
    {
        if (SqlTestDatabase.Available) await DropAsync();
    }

    private static async Task DropAsync()
    {
        await using var connection = new SqlConnection(new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = "master" }.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand($"IF DB_ID(N'{Name}') IS NOT NULL BEGIN ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}]; END", connection);
        await command.ExecuteNonQueryAsync();
    }
}

public sealed class SqlSeedTests(SeededSqlDatabase database) : IClassFixture<SeededSqlDatabase>
{
    private async Task<List<T>> QueryAsync<T>(string sql, Func<SqlDataReader, T> map)
    {
        await using var connection = new SqlConnection(database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await using var r = await command.ExecuteReaderAsync();
        var list = new List<T>();
        while (await r.ReadAsync()) list.Add(map(r));
        return list;
    }

    [SkippableFact]
    public async Task Every_seeded_NAV_matches_the_CSharp_generator_exactly()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express is not reachable.");
        var schemes = await QueryAsync("SELECT SchemeId, SchemeCode, StartNav, SimulatedReturnPercent, SimulatedVolatilityPercent FROM dbo.MutualFundSchemes", r => new MutualFundScheme
        {
            SchemeId = r.GetInt32(0), SchemeCode = r.GetString(1), StartNav = r.GetDecimal(2), SimulatedReturnPercent = r.GetDecimal(3), SimulatedVolatilityPercent = r.GetDecimal(4),
        });
        var stored = (await QueryAsync("SELECT SchemeId, NavDate, Nav FROM dbo.NAVHistory", r => new NavPoint(r.GetInt32(0), r.GetDateTime(1), r.GetDecimal(2))))
            .ToDictionary(p => (p.SchemeId, p.NavDate), p => p.Nav);
        var last = stored.Keys.Max(k => k.NavDate);

        var generated = schemes.SelectMany(s => NavGenerator.Series(s, last)).ToList();
        var mismatches = generated.Where(p => !stored.TryGetValue((p.SchemeId, p.NavDate), out var nav) || nav != p.Nav).Take(5).ToList();

        Assert.Equal(stored.Count, generated.Count);
        Assert.True(mismatches.Count == 0, "First differences: " + string.Join("; ", mismatches.Select(m => $"{m.SchemeId} {m.NavDate:yyyy-MM-dd} C#={m.Nav} SQL={stored.GetValueOrDefault((m.SchemeId, m.NavDate))}")));
    }

    [SkippableFact]
    public async Task The_SQL_seed_and_the_in_memory_demo_world_have_the_same_clients_and_statuses()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express is not reachable.");
        var sql = await QueryAsync("""
            SELECT u.Email, c.DemoUcc, ISNULL(c.ClientType, ''), o.Status
            FROM dbo.Clients c JOIN dbo.Users u ON u.UserId = c.UserId JOIN dbo.ClientOnboarding o ON o.ClientId = c.ClientId
            """, r => (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)));

        var demo = DemoSeeder.CreateSeeded(new PasswordHasher<User>(), TestWorld.Today);
        foreach (var (email, ucc, type, status) in sql)
        {
            var user = (await demo.GetByEmailAsync(email))!;
            var p = (await demo.GetProfileAsync((await demo.GetClientIdForUserAsync(user.UserId))!.Value))!;
            Assert.Equal((ucc, type, status), (p.Client.DemoUcc, p.Client.ClientType ?? "", p.Onboarding.Status));
        }
        Assert.Equal(9, sql.Count);
    }

    [SkippableFact]
    public async Task The_seeded_demo_logins_work_through_the_ADO_NET_repositories()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express is not reachable.");
        var db = new SqlDb(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:WealthDb"] = database.ConnectionString }).Build());
        var auth = new Services.AuthenticationService(new UserRepository(db), new ClientRepository(db), new AdminRepository(db), new PasswordHasher<User>(), FixedClock.Demo);

        Assert.True((await auth.SignInAsync("admin@aiwealth.local", DemoSeeder.AdminPassword, Roles.Admin)).Succeeded);
        var priya = await auth.SignInAsync("demo@aiwealth.local", DemoSeeder.ClientPassword, Roles.Client);
        Assert.True(priya.Succeeded);
        Assert.Equal(5, (await new InvestmentRepository(db).GetHoldingsAsync(priya.ClientId!.Value)).Count);
    }
}
