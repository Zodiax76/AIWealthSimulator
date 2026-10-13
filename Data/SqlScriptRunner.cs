using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>
/// Runs the files in "SQL Scripts" the way SSMS does: each file is split into batches at the lines that say GO, and
/// each batch is sent as one SqlCommand. Used by the tests (to build a throwaway database) and by the database set-up
/// option, so the scripts in the repository are the one definition of the schema.
/// </summary>
public static partial class SqlScriptRunner
{
    public const string DatabaseName = "AIWealthSimulatorDB";

    /// <summary>The scripts that build the database, in order. 05 (sample queries) is not part of set-up.
    /// 06 (AI platform tables) only creates what is missing, so it is also run on existing databases at start-up.</summary>
    public static readonly string[] SetupScripts = ["01_CreateDatabase.sql", "02_CreateTables.sql", "03_SeedDemoData.sql", "04_StoredProcedures.sql", AiPlatformScript];

    public const string AiPlatformScript = "06_AiPlatform.sql";

    /// <summary>Finds the "SQL Scripts" folder next to the app or in a parent folder (so it works from bin\ and from tests).</summary>
    public static string? FindScriptsFolder(string startDirectory)
    {
        for (var dir = new DirectoryInfo(startDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "SQL Scripts");
            if (File.Exists(Path.Combine(candidate, "02_CreateTables.sql"))) return candidate;
        }
        return null;
    }

    /// <summary>
    /// Runs the given scripts against the server in <paramref name="serverConnectionString"/>. When
    /// <paramref name="databaseName"/> differs from AIWealthSimulatorDB, every mention of the name is replaced, so a
    /// test database can be built from the same scripts.
    /// </summary>
    public static async Task RunAsync(string serverConnectionString, string scriptsFolder, IEnumerable<string> scripts, string databaseName = DatabaseName, CancellationToken ct = default)
    {
        var master = new SqlConnectionStringBuilder(serverConnectionString) { InitialCatalog = "master" }.ConnectionString;
        await using var connection = new SqlConnection(master);
        await connection.OpenAsync(ct);
        foreach (var script in scripts)
        {
            var sql = await File.ReadAllTextAsync(Path.Combine(scriptsFolder, script), ct);
            if (databaseName != DatabaseName) sql = sql.Replace(DatabaseName, databaseName);
            foreach (var batch in Batches(sql))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = batch;
                command.CommandTimeout = 300;
                await command.ExecuteNonQueryAsync(ct);
            }
        }
    }

    /// <summary>Splits a script at lines containing only GO (any case).</summary>
    public static IEnumerable<string> Batches(string sql) =>
        GoLine().Split(sql).Select(b => b.Trim()).Where(b => b.Length > 0);

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoLine();
}
