using System.Data;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>
/// Opens connections to SQL Server. Every repository gets one of these and follows the same ADO.NET pattern:
/// <code>
/// await using var connection = await db.OpenAsync(ct);          // 1. open a SqlConnection
/// await using var command = connection.CreateCommand();         // 2. create a SqlCommand
/// command.CommandText = "SELECT ... WHERE Email = @Email";      // 3. SQL with @parameters, never pasted-in values
/// command.AddParam("@Email", SqlDbType.NVarChar, email, 256);   // 4. give each parameter a type and value
/// await using var reader = await command.ExecuteReaderAsync(ct); // 5. run it and read rows
/// </code>
/// "await using" closes the reader, command and connection even if an error is thrown. Closing a connection returns
/// it to ADO.NET's connection pool, so opening one per operation is cheap.
/// </summary>
public interface IDb
{
    Task<SqlConnection> OpenAsync(CancellationToken ct = default);
}

public sealed class SqlDb(IConfiguration configuration) : IDb
{
    private readonly string _connectionString = configuration.GetConnectionString("WealthDb")
        ?? throw new InvalidOperationException("Connection string 'WealthDb' is missing. Set it in appsettings.json or user secrets.");

    public async Task<SqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }
}

/// <summary>Small helpers so parameter and column code stays short and readable.</summary>
public static class SqlHelpers
{
    /// <summary>Adds a typed parameter. A null value is sent as SQL NULL.</summary>
    public static SqlParameter AddParam(this SqlCommand command, string name, SqlDbType type, object? value, int size = 0)
    {
        var parameter = size > 0 ? new SqlParameter(name, type, size) : new SqlParameter(name, type);
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
        return parameter;
    }

    /// <summary>Adds a DECIMAL parameter with the column's precision and scale.</summary>
    public static SqlParameter AddDecimal(this SqlCommand command, string name, decimal? value, byte precision = 18, byte scale = 2)
    {
        var parameter = new SqlParameter(name, SqlDbType.Decimal) { Precision = precision, Scale = scale, Value = (object?)value ?? DBNull.Value };
        command.Parameters.Add(parameter);
        return parameter;
    }

    /// <summary>Creates a command that runs inside the given transaction.</summary>
    public static SqlCommand Command(this SqlConnection connection, string sql, SqlTransaction? transaction = null, CommandType type = CommandType.Text)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandType = type;
        command.Transaction = transaction;
        return command;
    }

    // Column readers by name. Reading by name is slightly slower than by position but much clearer to explain.
    public static string Str(this SqlDataReader r, string column) => r.GetString(r.GetOrdinal(column));
    public static string? StrOrNull(this SqlDataReader r, string column) { var i = r.GetOrdinal(column); return r.IsDBNull(i) ? null : r.GetString(i); }
    public static int Int(this SqlDataReader r, string column) => Convert.ToInt32(r.GetValue(r.GetOrdinal(column)));
    public static int? IntOrNull(this SqlDataReader r, string column) { var i = r.GetOrdinal(column); return r.IsDBNull(i) ? null : Convert.ToInt32(r.GetValue(i)); }
    public static long Long(this SqlDataReader r, string column) => r.GetInt64(r.GetOrdinal(column));
    public static decimal Dec(this SqlDataReader r, string column) => Convert.ToDecimal(r.GetValue(r.GetOrdinal(column)));
    public static decimal? DecOrNull(this SqlDataReader r, string column) { var i = r.GetOrdinal(column); return r.IsDBNull(i) ? null : Convert.ToDecimal(r.GetValue(i)); }
    public static DateTime Date(this SqlDataReader r, string column) => r.GetDateTime(r.GetOrdinal(column));
    public static DateTime? DateOrNull(this SqlDataReader r, string column) { var i = r.GetOrdinal(column); return r.IsDBNull(i) ? null : r.GetDateTime(i); }
    public static bool Bool(this SqlDataReader r, string column) => r.GetBoolean(r.GetOrdinal(column));
    public static Guid Guid(this SqlDataReader r, string column) => r.GetGuid(r.GetOrdinal(column));
}

public static class SqlErrors
{
    /// <summary>A UNIQUE constraint or unique index was violated (errors 2627 and 2601).</summary>
    public static bool IsUniqueViolation(SqlException ex) => ex.Number is 2627 or 2601;

    /// <summary>A CHECK or FOREIGN KEY constraint was violated (error 547).</summary>
    public static bool IsConstraintViolation(SqlException ex) => ex.Number == 547;
}

public static class SqlProbe
{
    /// <summary>
    /// True when the database has this version's schema: the InstrumentType column that stocks brought in 1.2. A database
    /// made by an older version would fail on every scheme query, so the app treats it as unusable. Never throws.
    /// </summary>
    public static bool SchemaIsCurrent(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 5, ConnectRetryCount = 0 }.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COL_LENGTH('dbo.MutualFundSchemes', 'InstrumentType');";
            return command.ExecuteScalar() is not (null or DBNull);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The AI platform tables of script 06. When any is missing, the start-up check runs 06 (which only creates).</summary>
    public static readonly string[] AiPlatformTables =
    [
        "KnowledgeDocuments", "KnowledgeDocumentVersions", "KnowledgeChunks", "IngestionRuns", "AiTraces", "AiTraceStages",
        "RagEvalRuns", "FineTuneDatasets", "ModelVersions", "TrainingRuns", "TrainingMetrics", "ModelEvalRuns",
    ];

    /// <summary>True when every table of script 06 exists. Never throws.</summary>
    public static bool AiPlatformTablesExist(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 5, ConnectRetryCount = 0 }.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo') AND name IN ({string.Join(", ", AiPlatformTables.Select(t => $"'{t}'"))});";
            return Convert.ToInt32(command.ExecuteScalar()) == AiPlatformTables.Length;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// True when the stored procedures are this version's: usp_SearchClients takes @CreatedFrom and knows the
    /// 'AwaitingReview' filter (both 1.3.1). Move this check to the newest procedure change each time script 04 changes.
    /// An older database still works once script 04 is run again, because it only re-creates procedures. Never throws.
    /// </summary>
    public static bool ProceduresAreCurrent(string? connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 5, ConnectRetryCount = 0 }.ConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT CASE WHEN OBJECT_DEFINITION(OBJECT_ID('dbo.usp_SearchClients')) LIKE '%@CreatedFrom%' " +
                                  "AND OBJECT_DEFINITION(OBJECT_ID('dbo.usp_SearchClients')) LIKE '%''AwaitingReview''%' THEN 1 ELSE 0 END;";
            return Convert.ToInt32(command.ExecuteScalar()) == 1;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>True when a connection opens within the timeout. Never throws.</summary>
    public static bool CanConnect(string? connectionString, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = Math.Max(1, (int)timeout.TotalSeconds), ConnectRetryCount = 0 };
            using var connection = new SqlConnection(builder.ConnectionString);
            // Open can outlast ConnectTimeout on some failures (for example LocalDB start-up), so cap it here too.
            return connection.OpenAsync().Wait(timeout + TimeSpan.FromSeconds(2)) && connection.State == ConnectionState.Open;
        }
        catch (Exception)
        {
            return false; // any failure means "not usable", never a crash at start-up
        }
    }
}
