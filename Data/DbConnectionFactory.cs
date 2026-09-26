using System.Data;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

public interface IDbConnectionFactory
{
    /// <summary>Returns a new, unopened connection. Dapper opens and closes it per call.</summary>
    IDbConnection Create();
}

public sealed class DbConnectionFactory(IConfiguration configuration) : IDbConnectionFactory
{
    private readonly string _connectionString = configuration.GetConnectionString("WealthDb")
        ?? throw new InvalidOperationException("Connection string 'WealthDb' is missing from configuration.");

    public IDbConnection Create() => new SqlConnection(_connectionString);
}

public static class SqlProbe
{
    /// <summary>True when a connection opens within the timeout. Never throws.</summary>
    public static bool CanConnect(string? connectionString, TimeSpan timeout)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return false;
        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = Math.Max(1, (int)timeout.TotalSeconds), ConnectRetryCount = 0 };
            using var connection = new SqlConnection(builder.ConnectionString);
            // Open can outlast ConnectTimeout on some failures (for example LocalDB instance start-up), so cap it here too.
            return connection.OpenAsync().Wait(timeout + TimeSpan.FromSeconds(2)) && connection.State == System.Data.ConnectionState.Open;
        }
        catch (Exception)
        {
            return false; // any failure means "not usable", never a crash at start-up
        }
    }
}

public static class SqlErrors
{
    /// <summary>Errors raised with THROW 5xxxx in the stored procedures carry a user-facing message.</summary>
    public static bool IsBusinessRule(SqlException ex) => ex.Number >= 50000;

    public static bool IsUniqueViolation(SqlException ex) => ex.Number is 2627 or 2601;
}

/// <summary>A rule enforced by the database was broken; the message is safe to show to users.</summary>
public class BusinessRuleException(string message) : Exception(message);

/// <summary>A value that must be unique (email, PAN) is already taken.</summary>
public class DuplicateValueException(string message) : BusinessRuleException(message);
