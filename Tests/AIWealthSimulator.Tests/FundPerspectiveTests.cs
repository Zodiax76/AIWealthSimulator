using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class FundPerspectiveTests
{
    private static MutualFundScheme Fund(int id, string assetClass = "Equity", decimal expense = 0.5m, decimal vol = 15, bool stock = false, string risk = "Very High") =>
        new() { SchemeId = id, SchemeName = $"Fund {id}", AssetClass = assetClass, Category = "Flexi cap", ExpenseRatio = expense, SimulatedVolatilityPercent = vol, RiskLevel = risk,
                InstrumentType = stock ? InstrumentTypes.Stock : InstrumentTypes.MutualFund };

    private static SchemeReturns Returns(decimal? oneYear, decimal? threeYear) => new("x", DateTime.Today, 10, null, null, oneYear, threeYear);

    [Fact]
    public void A_fund_is_compared_with_the_other_funds_of_its_asset_class_on_return_risk_and_cost()
    {
        var fund = Fund(1, expense: 0.3m, vol: 12);
        var peers = new List<(MutualFundScheme, SchemeReturns)> { (Fund(2, expense: 0.9m, vol: 18), Returns(8, 9)), (Fund(3, expense: 0.7m, vol: 16), Returns(10, 11)) };

        var items = FundPerspective.Build(fund, Returns(14, 12), peers, isSuitable: true, riskProfile: RiskProfiles.Growth);

        var performance = items.Single(i => i.Title == "Performance");
        Assert.Contains("14.0%", performance.Text);
        Assert.Contains("above", performance.Text);
        Assert.Contains("9.0%", performance.Text);           // the peer average
        Assert.Contains("below the 17%", items.Single(i => i.Title == "Risk").Text);
        Assert.Contains("cheaper", items.Single(i => i.Title == "Cost").Text);
        Assert.Contains("Growth", items.Single(i => i.Title == "Fit for you").Text);
        Assert.Contains("not investment advice", items.Single(i => i.Title == "Limitations").Text);
    }

    [Fact]
    public void A_stock_has_no_cost_line_and_its_category_explains_single_company_risk()
    {
        var stock = Fund(9, stock: true, vol: 30);

        var items = FundPerspective.Build(stock, Returns(-5, null), [(Fund(10, stock: true, vol: 25), Returns(12, 10))], isSuitable: false, riskProfile: RiskProfiles.Balanced);

        Assert.DoesNotContain(items, i => i.Title == "Cost");
        Assert.Contains("one company", items.Single(i => i.Title == "What it is").Text);
        Assert.Contains("below", items.Single(i => i.Title == "Performance").Text);
        Assert.Contains("above your Balanced", items.Single(i => i.Title == "Fit for you").Text);
    }

    [Fact]
    public void With_no_peers_or_history_it_says_so_instead_of_inventing_a_comparison()
    {
        var items = FundPerspective.Build(Fund(1, "Gold"), Returns(null, null), [], isSuitable: true, riskProfile: null);

        Assert.Contains("not enough", items.Single(i => i.Title == "Performance").Text);
        Assert.Contains("questionnaire", items.Single(i => i.Title == "Fit for you").Text);
    }
}
