using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

public enum DatabaseSetupOutcome { Created, AlreadyThere, NoServer, Outdated, Rebuilt }

public sealed record DatabaseSetupResult(DatabaseSetupOutcome Outcome, string Message);

/// <summary>
/// The database half of set-up ("AIWealthSimulator --setup-database", which the launcher's --setup runs): creates
/// AIWealthSimulatorDB from the SQL scripts when SQL Server is there and the database isn't. An existing database is
/// never changed, so set-up can be run again safely, unless it was made by an older version of the app (before stocks):
/// then it is reported, and rebuilt from the scripts only when asked (which resets it to the demo data).
/// Without SQL Server the app uses its built-in demo data.
/// </summary>
public static class DatabaseSetup
{
    public static async Task<DatabaseSetupResult> EnsureAsync(string connectionString, string scriptsFolder, string databaseName = SqlScriptRunner.DatabaseName,
        bool rebuildIfOutdated = false, CancellationToken ct = default)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" };
        if (builder.ConnectTimeout > 5) builder.ConnectTimeout = 5;
        try
        {
            await using var connection = new SqlConnection(builder.ConnectionString);
            await connection.OpenAsync(ct);
            if (await ScalarAsync(connection, "SELECT DB_ID(@Name)", databaseName, ct) is not DBNull and not null)
            {
                var database = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = databaseName }.ConnectionString;
                if (SqlProbe.SchemaIsCurrent(database))
                {
                    var refreshed = await RefreshProceduresAsync(connectionString, scriptsFolder, databaseName, ct);
                    return new(DatabaseSetupOutcome.AlreadyThere, $"{databaseName} already exists on {builder.DataSource} ({await ClientsAsync(connection, databaseName, ct)}); " +
                        (refreshed ? "its data is left as it is, and its stored procedures were updated to this version." : "left as it is."));
                }
                if (!rebuildIfOutdated)
                    return new(DatabaseSetupOutcome.Outdated, $"{databaseName} on {builder.DataSource} was made by an older version of the app (it has no stocks). " +
                        "Rebuild it from the SQL scripts (this resets it to the demo data), or keep it and the app will use its built-in demo data.");
                await SqlScriptRunner.RunAsync(connectionString, scriptsFolder, ["02_CreateTables.sql", "03_SeedDemoData.sql", "04_StoredProcedures.sql", SqlScriptRunner.AiPlatformScript], databaseName, ct);
                return new(DatabaseSetupOutcome.Rebuilt, $"{databaseName} rebuilt on {builder.DataSource} from the SQL scripts, with the demo data ({await ClientsAsync(connection, databaseName, ct)}).");
            }
        }
        catch (SqlException)
        {
            return new(DatabaseSetupOutcome.NoServer,
                $"SQL Server was not found at {builder.DataSource}. The app will use its built-in demo data, which needs no set-up.");
        }

        await SqlScriptRunner.RunAsync(connectionString, scriptsFolder, SqlScriptRunner.SetupScripts, databaseName, ct);
        await using var check = new SqlConnection(builder.ConnectionString);
        await check.OpenAsync(ct);
        return new(DatabaseSetupOutcome.Created, $"{databaseName} created on {builder.DataSource} from the SQL scripts, with the demo data ({await ClientsAsync(check, databaseName, ct)}).");
    }

    /// <summary>
    /// Brings an existing database up to this version without touching its data: script 06 creates any missing AI
    /// platform table (it only creates), and script 04 re-creates the stored procedures (CREATE OR ALTER).
    /// Returns false when both were already current.
    /// </summary>
    public static async Task<bool> RefreshProceduresAsync(string connectionString, string scriptsFolder, string databaseName = SqlScriptRunner.DatabaseName, CancellationToken ct = default)
    {
        var database = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = databaseName }.ConnectionString;
        var changed = false;
        if (!SqlProbe.AiPlatformTablesExist(database))
        {
            await SqlScriptRunner.RunAsync(connectionString, scriptsFolder, [SqlScriptRunner.AiPlatformScript], databaseName, ct);
            changed = true;
        }
        if (!SqlProbe.ProceduresAreCurrent(database))
        {
            await SqlScriptRunner.RunAsync(connectionString, scriptsFolder, ["04_StoredProcedures.sql"], databaseName, ct);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// The start-up check: refreshes the procedures of the database the app's own connection string names (which need
    /// not be AIWealthSimulatorDB), so the app and its data-mode check always look at the same database.
    /// </summary>
    public static Task<bool> RefreshConfiguredDatabaseAsync(string connectionString, string scriptsFolder, CancellationToken ct = default)
    {
        var catalog = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        return RefreshProceduresAsync(connectionString, scriptsFolder, string.IsNullOrWhiteSpace(catalog) ? SqlScriptRunner.DatabaseName : catalog, ct);
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql, string name, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.AddParam("@Name", System.Data.SqlDbType.NVarChar, name, 128);
        return await command.ExecuteScalarAsync(ct);
    }

    private static async Task<string> ClientsAsync(SqlConnection connection, string databaseName, CancellationToken ct)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM [{databaseName.Replace("]", "]]")}].dbo.Clients";
            return $"{await command.ExecuteScalarAsync(ct)} clients";
        }
        catch (SqlException) { return "tables not readable"; }
    }
}
