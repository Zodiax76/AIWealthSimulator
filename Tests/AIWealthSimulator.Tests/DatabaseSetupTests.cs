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

    [SkippableFact]
    public async Task A_database_from_before_stocks_is_reported_and_rebuilt_only_when_asked()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");
        await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);
        var db = new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = Name }.ConnectionString;
        await using (var c = new SqlConnection(db))
        {
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();   // what a 1.1 database looks like: no InstrumentType column
            cmd.CommandText = "ALTER TABLE dbo.MutualFundSchemes DROP CONSTRAINT CK_MutualFundSchemes_Type, DF_MutualFundSchemes_Type; ALTER TABLE dbo.MutualFundSchemes DROP COLUMN InstrumentType;";
            await cmd.ExecuteNonQueryAsync();
        }
        Assert.False(SqlProbe.SchemaIsCurrent(db));

        var reported = await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);
        var rebuilt = await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name, rebuildIfOutdated: true);

        Assert.Equal(DatabaseSetupOutcome.Outdated, reported.Outcome);
        Assert.Contains("older version", reported.Message);
        Assert.Equal(DatabaseSetupOutcome.Rebuilt, rebuilt.Outcome);
        Assert.True(SqlProbe.SchemaIsCurrent(db));
    }

    [SkippableFact]
    public async Task An_existing_database_gets_this_versions_stored_procedures_without_losing_data()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");
        await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);
        var db = new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = Name }.ConnectionString;
        await using (var c = new SqlConnection(db))
        {
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();   // what a 1.2 database looks like: the search procedure without @CreatedFrom
            cmd.CommandText = "DROP PROCEDURE dbo.usp_SearchClients;";
            await cmd.ExecuteNonQueryAsync();
        }
        Assert.False(SqlProbe.ProceduresAreCurrent(db));

        var result = await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);

        Assert.Equal(DatabaseSetupOutcome.AlreadyThere, result.Outcome);
        Assert.Contains("stored procedures were updated", result.Message);
        Assert.Contains("9 clients", result.Message);              // the data is untouched
        Assert.True(SqlProbe.ProceduresAreCurrent(db));
        Assert.False(await DatabaseSetup.RefreshProceduresAsync(SqlTestDatabase.Server, _scripts, Name));   // nothing to do a second time
    }

    [SkippableFact]
    public async Task At_start_up_the_procedures_are_refreshed_in_the_database_the_connection_string_names()
    {
        Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");
        await DatabaseSetup.EnsureAsync(SqlTestDatabase.Server, _scripts, Name);
        var db = new SqlConnectionStringBuilder(SqlTestDatabase.Server) { InitialCatalog = Name }.ConnectionString;
        await using (var c = new SqlConnection(db))
        {
            await c.OpenAsync();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "DROP PROCEDURE dbo.usp_SearchClients;";
            await cmd.ExecuteNonQueryAsync();
        }

        // The app's connection string names its own database (here not AIWealthSimulatorDB); that one is refreshed.
        Assert.True(await DatabaseSetup.RefreshConfiguredDatabaseAsync(db, _scripts));
        Assert.True(SqlProbe.ProceduresAreCurrent(db));
        Assert.False(await DatabaseSetup.RefreshConfiguredDatabaseAsync(db, _scripts));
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
