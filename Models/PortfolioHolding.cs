namespace AIWealthSimulator.Models;

public class PortfolioHolding
{
    public int HoldingId { get; set; }
    public int ClientId { get; set; }
    public int FundId { get; set; }
    public decimal Units { get; set; }
    public decimal InvestedAmount { get; set; }
    public DateTime UpdatedAt { get; set; }

    // Joined from MutualFunds by usp_GetClientPortfolio.
    public string SchemeName { get; set; } = "";
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    public string RiskLevel { get; set; } = "";
    public decimal Nav { get; set; }
    public DateTime NavDate { get; set; }

    public decimal CurrentValue => Math.Round(Units * Nav, 2);
    public decimal Gain => CurrentValue - InvestedAmount;
    public decimal GainPercent => InvestedAmount == 0 ? 0 : Math.Round(Gain / InvestedAmount * 100, 2);
}
