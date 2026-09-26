using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class PortfolioAllocationTests
{
    private static PortfolioHolding Holding(string assetClass, decimal value) =>
        new() { AssetClass = assetClass, Units = value / 10m, Nav = 10m, InvestedAmount = value };

    [Fact]
    public void Groups_holdings_by_asset_class_largest_first()
    {
        var slices = PortfolioService.ComputeAllocation([Holding("Debt", 25_000), Holding("Equity", 50_000), Holding("Equity", 25_000)]);

        Assert.Collection(slices,
            s => { Assert.Equal("Equity", s.AssetClass); Assert.Equal(75_000m, s.Value); Assert.Equal(75.0m, s.Percent); },
            s => { Assert.Equal("Debt", s.AssetClass); Assert.Equal(25_000m, s.Value); Assert.Equal(25.0m, s.Percent); });
    }

    [Fact]
    public void Rounded_percentages_still_add_up_to_exactly_100()
    {
        var slices = PortfolioService.ComputeAllocation([Holding("Equity", 10_000), Holding("Debt", 10_000), Holding("Gold", 10_000)]);

        Assert.Equal(100.0m, slices.Sum(s => s.Percent));
    }

    [Fact]
    public void An_empty_portfolio_has_no_slices()
    {
        Assert.Empty(PortfolioService.ComputeAllocation([]));
    }
}
