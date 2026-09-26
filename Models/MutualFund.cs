namespace AIWealthSimulator.Models;

public class MutualFund
{
    public int FundId { get; set; }
    public string SchemeCode { get; set; } = "";
    public string SchemeName { get; set; } = "";
    public string FundHouse { get; set; } = "";
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    /// <summary>SEBI riskometer level, see <see cref="RiskLevels"/>.</summary>
    public string RiskLevel { get; set; } = "";
    public decimal Nav { get; set; }
    public DateTime NavDate { get; set; }
    public decimal ExpenseRatio { get; set; }
    public decimal MinInvestment { get; set; }
    public bool IsActive { get; set; }
}
