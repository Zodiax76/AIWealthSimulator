using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

public class ReportsViewModel
{
    public List<AumByAssetClassRow> AumByAssetClass { get; set; } = [];
    public List<OnboardingFunnelRow> Funnel { get; set; } = [];
    public List<TopFundRow> TopFunds { get; set; } = [];

    public decimal TotalAum => AumByAssetClass.Sum(r => r.Aum);
}
