namespace AIWealthSimulator.Models;

/// <summary>A financial goal the simulator projects, such as retirement or a child's education.</summary>
public class Goal
{
    public int GoalId { get; set; }
    public int ClientId { get; set; }
    public string Name { get; set; } = "";
    /// <summary>What the goal would cost in today's rupees.</summary>
    public decimal TargetAmountToday { get; set; }
    public int TargetYear { get; set; }
    public decimal InflationPercent { get; set; } = 6;
    public decimal MonthlySip { get; set; }
    public decimal StepUpPercent { get; set; }
    /// <summary>Share of the current portfolio set aside for this goal.</summary>
    public decimal EarmarkPercent { get; set; } = 100;
    public DateTime CreatedAt { get; set; }
}
