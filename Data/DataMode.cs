namespace AIWealthSimulator.Data;

public enum DataMode { Sql, Demo }

/// <summary>Which data store this run uses. Shown in the UI so demo data isn't mistaken for saved data.</summary>
public sealed record DataModeInfo(DataMode Mode)
{
    public bool IsDemo => Mode == DataMode.Demo;
}

public static class DataModes
{
    /// <summary>
    /// "Sql" and "Demo" are used as given. "Auto" (or nothing) uses SQL Server when a connection
    /// works, and falls back to the built-in demo data when it doesn't.
    /// </summary>
    public static DataMode Resolve(string? configured, Func<bool> canConnect) => configured?.Trim().ToLowerInvariant() switch
    {
        "sql" => DataMode.Sql,
        "demo" => DataMode.Demo,
        null or "" or "auto" => canConnect() ? DataMode.Sql : DataMode.Demo,
        _ => throw new InvalidOperationException($"Data:Mode must be Auto, Sql or Demo, not '{configured}'."),
    };
}
