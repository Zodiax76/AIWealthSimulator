using System.Data;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace AIWealthSimulator.Tests;

/// <summary>
/// A throwaway SQL Server database, AIWealthSimulatorDB_Tests, built once per test run from the real scripts
/// (01, 02 and 04, without the demo seed) on .\SQLEXPRESS. Tests that need it are skipped when SQL Server isn't there.
/// Set AIWS_TEST_SQL to use a different server.
/// </summary>
public sealed class SqlTestDatabase : IAsyncLifetime
{
    public const string Name = "AIWealthSimulatorDB_Tests";

    public static readonly string Server = Environment.GetEnvironmentVariable("AIWS_TEST_SQL")
        ?? @"Server=.\SQLEXPRESS;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True";

    private static readonly Lazy<bool> Reachable = new(() => SqlProbe.CanConnect(Server, TimeSpan.FromSeconds(3)));
    public static bool Available => Reachable.Value;

    public string ConnectionString { get; } = new SqlConnectionStringBuilder(Server) { InitialCatalog = Name }.ConnectionString;
    public string ScriptsFolder { get; } = SqlScriptRunner.FindScriptsFolder(AppContext.BaseDirectory) ?? throw new DirectoryNotFoundException("SQL Scripts folder not found.");

    public async Task InitializeAsync()
    {
        if (!Available) return;
        await DropAsync();
        await SqlScriptRunner.RunAsync(Server, ScriptsFolder, ["01_CreateDatabase.sql", "02_CreateTables.sql", "04_StoredProcedures.sql", SqlScriptRunner.AiPlatformScript], Name);
        // Roles are seed data the application relies on.
        await ExecuteAsync("INSERT dbo.Roles (RoleId, RoleName) VALUES (1, N'Admin'), (2, N'Client');");
    }

    public async Task DisposeAsync()
    {
        if (Available) await DropAsync();
    }

    public IDb Db => new SqlDb(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:WealthDb"] = ConnectionString }).Build());

    /// <summary>The seven ADO.NET repositories over the test database.</summary>
    public Stores Stores()
    {
        var db = Db;
        var investments = new InvestmentRepository(db);
        return new Stores(new UserRepository(db), new ClientRepository(db), new OnboardingRepository(db), new AdminRepository(db), investments,
            new ReportRepository(db), new AiLogRepository(db),
            (name, email, hash) => (int)ScalarAsync(
                "INSERT dbo.Users (RoleId, FullName, Email, Mobile, PasswordHash) OUTPUT INSERTED.UserId VALUES (1, @Name, @Email, '9800000009', @Hash);",
                ("@Name", name), ("@Email", email), ("@Hash", hash)).GetAwaiter().GetResult()!,
            (scheme, navUntil) =>
            {
                var id = (int)ScalarAsync("""
                    INSERT dbo.MutualFundSchemes (SchemeCode, SchemeName, InstrumentType, FundHouse, Category, AssetClass, RiskLevel, ExpenseRatio, MinInvestment, MinSipAmount,
                                                  ExitLoad, Description, StartNav, SimulatedReturnPercent, SimulatedVolatilityPercent)
                    OUTPUT INSERTED.SchemeId
                    VALUES (@Code, @Name, @Type, @House, @Category, @Asset, @Risk, @Er, @Min, @MinSip, @Exit, @Desc, @Start, @Ret, @Vol);
                    """, ("@Code", scheme.SchemeCode), ("@Name", scheme.SchemeName), ("@Type", scheme.InstrumentType), ("@House", scheme.FundHouse), ("@Category", scheme.Category),
                    ("@Asset", scheme.AssetClass), ("@Risk", scheme.RiskLevel), ("@Er", scheme.ExpenseRatio), ("@Min", scheme.MinInvestment),
                    ("@MinSip", scheme.MinSipAmount), ("@Exit", scheme.ExitLoad), ("@Desc", scheme.Description), ("@Start", scheme.StartNav),
                    ("@Ret", scheme.SimulatedReturnPercent), ("@Vol", scheme.SimulatedVolatilityPercent)).GetAwaiter().GetResult()!;
                scheme.SchemeId = id;
                investments.AddNavPointsAsync(NavGenerator.Series(scheme, navUntil).ToList()).GetAwaiter().GetResult();
                return id;
            });
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<object?> ScalarAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteScalarAsync();
    }

    private static async Task DropAsync()
    {
        var master = new SqlConnectionStringBuilder(Server) { InitialCatalog = "master" }.ConnectionString;
        await using var connection = new SqlConnection(master);
        await connection.OpenAsync();
        await using var command = new SqlCommand($"""
            IF DB_ID(N'{Name}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{Name}];
            END
            """, connection);
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("Sql")]
public sealed class SqlCollection : ICollectionFixture<SqlTestDatabase>;
