namespace AIWealthSimulator.Models;

// Result shapes of the usp_Report_* procedures.

public class AumByAssetClassRow
{
    public string AssetClass { get; set; } = "";
    public decimal Aum { get; set; }
    public decimal Invested { get; set; }
    public int Investors { get; set; }
}

public class OnboardingFunnelRow
{
    public int StageOrder { get; set; }
    public string Stage { get; set; } = "";
    public int Clients { get; set; }
}

public class TopFundRow
{
    public int FundId { get; set; }
    public string SchemeName { get; set; } = "";
    public string Category { get; set; } = "";
    public string AssetClass { get; set; } = "";
    public decimal Aum { get; set; }
    public int Investors { get; set; }
}
