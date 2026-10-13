namespace AIWealthSimulator.Models;

/// <summary>One AI request as it went through the pipeline (dbo.AiTraces).</summary>
public class AiTrace
{
    public Guid TraceId { get; set; }
    public int? UserId { get; set; }
    public int? ClientId { get; set; }
    public string Feature { get; set; } = "";
    public string? Route { get; set; }
    public string Outcome { get; set; } = AiOutcomes.Answered;
    public string? ModelName { get; set; }
    /// <summary>The question after sensitive-data redaction; never the raw text when it contained identifiers.</summary>
    public string? Question { get; set; }
    public string? Answer { get; set; }
    public int DurationMs { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<AiTraceStage> Stages { get; set; } = [];
}

/// <summary>One hook's run within a request (dbo.AiTraceStages).</summary>
public class AiTraceStage
{
    public int Ordinal { get; set; }
    public string Stage { get; set; } = "";
    public string HookName { get; set; } = "";
    public string Outcome { get; set; } = "";
    public int DurationMs { get; set; }
    public string? Detail { get; set; }
}

public static class AiOutcomes
{
    public const string Answered = "Answered", Abstained = "Abstained", Blocked = "Blocked", Fallback = "Fallback", Error = "Error";
}
