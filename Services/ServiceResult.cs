namespace AIWealthSimulator.Services;

/// <summary>Outcome of a command. <see cref="Error"/> is written for the end user.</summary>
public record ServiceResult(bool Succeeded, string? Error = null)
{
    public static readonly ServiceResult Ok = new(true);
    public static ServiceResult Fail(string error) => new(false, error);
}
