using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.Tests;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Eval;

/// <summary>
/// The demo household (Priya) exactly as SQL Scripts/03_SeedDemoData.sql creates it, in memory,
/// so the evaluation runs without SQL Server and always sees the same data.
/// </summary>
public sealed class DemoFixture
{
    public InMemoryDb Db { get; } = new();
    public SimulationService Simulation { get; } = new();
    public PortfolioService Portfolios { get; }
    public int ClientId { get; }

    /// <param name="withPriya">False gives just the fund catalogue, for the dataset generator's random households.</param>
    public DemoFixture(bool withPriya = true)
    {
        var clock = FixedClock.Demo;
        Portfolios = new PortfolioService(Db, Db, new OnboardingService(Db, Db, new ReadinessService(), clock), Simulation, clock);

        (string Code, string Name, string Category, string Asset, string Risk, decimal Nav, decimal Er, decimal Min)[] funds =
        [
            ("AIW-EQ-LC01", "Bluechip Index Fund - Direct Growth", "Large Cap", "Equity", "Very High", 268.45m, 0.20m, 500),
            ("AIW-EQ-FC01", "Flexi Cap Fund - Direct Growth", "Flexi Cap", "Equity", "Very High", 92.18m, 0.65m, 500),
            ("AIW-EQ-MC01", "Midcap 150 Index Fund - Direct Growth", "Mid Cap", "Equity", "Very High", 27.10m, 0.30m, 500),
            ("AIW-EQ-SC01", "Small Cap Fund - Direct Growth", "Small Cap", "Equity", "Very High", 161.20m, 0.70m, 1000),
            ("AIW-EQ-ELSS", "Tax Saver (ELSS) Fund - Direct Growth", "ELSS", "Equity", "Very High", 118.75m, 0.75m, 500),
            ("AIW-HY-BA01", "Balanced Advantage Fund - Direct Growth", "Balanced Advantage", "Hybrid", "High", 45.32m, 0.55m, 500),
            ("AIW-DT-CB01", "Corporate Bond Fund - Direct Growth", "Corporate Bond", "Debt", "Moderate", 34.12m, 0.35m, 500),
            ("AIW-DT-GL01", "Gilt Fund - Direct Growth", "Gilt", "Debt", "Moderate", 101.40m, 0.45m, 500),
            ("AIW-GD-FOF1", "Gold ETF Fund of Fund - Direct Growth", "Gold FoF", "Gold", "High", 31.85m, 0.15m, 500),
            ("AIW-LQ-0001", "Liquid Fund - Direct Growth", "Liquid", "Liquid", "Low to Moderate", 4020.55m, 0.15m, 500),
        ];
        foreach (var f in funds)
            Db.Funds.Add(new MutualFund
            {
                FundId = Db.Funds.Count + 1, SchemeCode = f.Code, SchemeName = f.Name, FundHouse = "Demo Mutual Fund", Category = f.Category,
                AssetClass = f.Asset, RiskLevel = f.Risk, Nav = f.Nav, NavDate = new DateTime(2026, 9, 25), ExpenseRatio = f.Er, MinInvestment = f.Min, IsActive = true,
            });

        if (!withPriya) return;
        var client = Db.AddReadyClient(RiskProfiles.Balanced);
        client.FullName = "Priya Sharma";
        ClientId = client.ClientId;
        MutualFund Fund(string code) => Db.Funds.Single(f => f.SchemeCode == code);
        Db.AddHolding(ClientId, Fund("AIW-EQ-FC01"), 1520.3m, 110_000);
        Db.AddHolding(ClientId, Fund("AIW-EQ-LC01"), 400m, 85_000);
        Db.AddHolding(ClientId, Fund("AIW-DT-CB01"), 5200m, 165_000);
        Db.AddHolding(ClientId, Fund("AIW-GD-FOF1"), 1100m, 28_000);
        Db.AddHolding(ClientId, Fund("AIW-LQ-0001"), 12m, 47_000);

        Db.Goals.Add(new Goal { GoalId = 1, ClientId = ClientId, Name = "Retire at 55", TargetAmountToday = 15_000_000, TargetYear = 2044, InflationPercent = 6, MonthlySip = 40_000, StepUpPercent = 10, EarmarkPercent = 70 });
        Db.Goals.Add(new Goal { GoalId = 2, ClientId = ClientId, Name = "Daughter's engineering degree", TargetAmountToday = 2_500_000, TargetYear = 2038, InflationPercent = 8, MonthlySip = 20_000, StepUpPercent = 10, EarmarkPercent = 30 });
    }

    /// <summary>A fresh toolbox over the fixture, used to compute the correct answers.</summary>
    public async Task<AdvisorToolbox> ToolboxAsync()
    {
        var portfolio = (await Portfolios.GetPortfolioAsync(ClientId))!;
        var funds = (await Portfolios.GetFundsAsync(ClientId)).Funds.Select(f => f.Fund).ToList();
        return new AdvisorToolbox(portfolio, funds, Simulation, FixedClock.Demo.GetUtcNow().Year);
    }
}
