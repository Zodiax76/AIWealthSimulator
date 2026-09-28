using AIWealthSimulator.Data;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Tests;

/// <summary>
/// "AIWealthSimulator --setup-database" (run by the launcher's --setup): builds the database from the scripts when it
/// isn't there, and never touches one that is. Uses its own throwaway name, so the real AIWealthSimulatorDB is safe.
/// </summary>
public sealed class DatabaseSetupTests : IAsyncLifetime
{
    private const string Name = "AIWealthSimulatorDB_SetupTests";
    private readonly string _scripts = SqlScriptRunner.FindScriptsFolder(AppContext.BaseDirectory)!;

    public Task InitializeAsync() => DropAsync();
    public Task DisposeAsync() => DropAsync();

    private static async Task DropAsync()
    {
        if (!SqlTestDatabase.Available) return;
        await using var c = new SqlConnection(new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = "master" }.ConnectionString);
        await c.OpenAsync();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = $"IF DB_ID(N'{Name}') IS NOT NULL BEGIN ALTER DATABASE [{Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Name}]; END";
        await cmd.ExecuteNonQueryAsync();
    }

    [SkippableFact]
    public async Task A_missing_database_is_created_with_the_demo_data_and_an_existing_one_is_left_alone()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");

        var first = await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);
        var second = await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);

        Assert.Equal(DatabaseSetupOutcome.Created, first.Outcome);
        Assert.Contains("9 clients", first.Message);
        Assert.Equal(DatabaseSetupOutcome.AlreadyThere, second.Outcome);
        Assert.Contains("left as it is", second.Message);
    }

    [Fact]
    public async Task No_SQL_Server_is_reported_quickly_and_nothing_is_attempted()
    {
        var started = DateTime.UtcNow;

        var result = await DatabaseSetup.EnsureAsync("Server=tcp:127.0.0.1,1;Trusted_Connection=True;TrustServerCertificate=True;Connect Timeout=2", _scripts, Name);

        Assert.Equal(DatabaseSetupOutcome.NoServer, result.Outcome);
        Assert.Contains("demo data", result.Message);
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(20));
    }
}
