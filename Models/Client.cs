namespace AIWealthSimulator.Models;

public class Client
{
    public int ClientId { get; set; }
    public int UserId { get; set; }
    public string ClientCode { get; set; } = "";
    public string? RiskProfile { get; set; }
    public int? RiskScore { get; set; }
    public DateTime CreatedAt { get; set; }

    // Joined from Users for display.
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
}
