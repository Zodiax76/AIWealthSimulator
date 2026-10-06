using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class PortfolioAnalyticsTests
{
    private static readonly DateTime Day0 = new(2026, 1, 5);

    private static List<NavPoint> Navs(int schemeId, params decimal[] values) =>
        values.Select((v, i) => new NavPoint(schemeId, Day0.AddDays(i), v)).ToList();

    private static Transaction Buy(int scheme, int day, decimal units, decimal nav) =>
        new() { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Units = units, Nav = nav, Amount = units * nav, NavDate = Day0.AddDays(day) };

    private static Transaction Sell(int scheme, int day, decimal units, decimal nav, decimal cost) =>
        new() { SchemeId = scheme, TransactionType = TransactionTypes.Redemption, Units = units, Nav = nav, Amount = units * nav, NavDate = Day0.AddDays(day), CostOfUnitsSold = cost, RealizedGain = units * nav - cost };

    [Fact]
    public void The_value_series_replays_the_ledger_at_each_days_NAV_with_average_cost()
    {
        var navs = new Dictionary<int, IReadOnlyList<NavPoint>> { [1] = Navs(1, Enumerable.Range(0, 15).Select(i => 10m + i * 0.2m).ToArray()) };
        var txns = new List<Transaction> { Buy(1, 0, 100, 10m), Sell(1, 7, 50, 11.4m, 500m) };

        var series = PortfolioAnalytics.ValueSeries(txns, navs, Day0.AddDays(14));

        Assert.Equal(Day0, series[0].Date);
        Assert.Equal(1000m, series[0].Value);
        Assert.Equal(1000m, series[0].Invested);
        var last = series[^1];
        Assert.Equal(Day0.AddDays(14), last.Date);            // always ends on the as-of day
        Assert.Equal(50 * 12.8m, last.Value);                  // 50 units left at the day-14 NAV
        Assert.Equal(500m, last.Invested);                     // the 50 sold took half the cost
        Assert.True(series.Count is >= 3 and <= 4);            // weekly points plus the last day
    }

    [Fact]
    public void A_day_without_a_NAV_uses_the_last_one_before_it()
    {
        var navs = new Dictionary<int, IReadOnlyList<NavPoint>> { [1] = [new(1, Day0, 10m), new(1, Day0.AddDays(10), 20m)] };

        var series = PortfolioAnalytics.ValueSeries([Buy(1, 0, 10, 10m)], navs, Day0.AddDays(7));

        Assert.Equal(100m, series[^1].Value);
    }

    [Theory]
    [InlineData(1100, 10.0)]
    [InlineData(1000, 0.0)]
    [InlineData(900, -10.0)]
    public void XIRR_of_one_investment_held_a_year_is_its_simple_return(decimal endValue, double expected)
    {
        var xirr = PortfolioAnalytics.Xirr([(Day0, -1000m), (Day0.AddDays(365), endValue)]);

        Assert.NotNull(xirr);
        Assert.Equal(expected, (double)xirr!.Value, 1);
    }

    [Fact]
    public void XIRR_weights_money_by_how_long_it_was_invested()
    {
        // 1,000 for a year and another 1,000 for half a year, worth 2,150 at the end: about 10% a year.
        var xirr = PortfolioAnalytics.Xirr([(Day0, -1000m), (Day0.AddDays(182), -1000m), (Day0.AddDays(365), 2150m)]);

        Assert.InRange((double)xirr!.Value, 9.5, 10.5);
    }

    [Fact]
    public void XIRR_needs_money_in_and_out_and_at_least_a_month_of_history()
    {
        Assert.Null(PortfolioAnalytics.Xirr([(Day0, -1000m)]));
        Assert.Null(PortfolioAnalytics.Xirr([(Day0, -1000m), (Day0.AddDays(365), -50m)]));
        Assert.Null(PortfolioAnalytics.Xirr([(Day0, -1000m), (Day0.AddDays(10), 1100m)]));
    }

    [Fact]
    public void Cash_flows_for_XIRR_are_purchases_out_redemptions_in_and_todays_value_in()
    {
        var flows = PortfolioAnalytics.CashFlows([Buy(1, 0, 100, 10m), Sell(1, 30, 50, 12m, 500m)], 700m, Day0.AddDays(60));

        Assert.Equal([(Day0, -1000m), (Day0.AddDays(30), 600m), (Day0.AddDays(60), 700m)], flows);
    }

    [Fact]
    public void Todays_change_is_the_holdings_valued_at_the_last_NAV_against_the_one_before()
    {
        var navs = new Dictionary<int, IReadOnlyList<NavPoint>> { [1] = Navs(1, 100m, 104m, 105m), [2] = Navs(2, 50m, 50m, 49m) };
        var holdings = new List<PortfolioHolding> { new() { SchemeId = 1, Units = 10, Nav = 105m }, new() { SchemeId = 2, Units = 20, Nav = 49m } };

        var change = PortfolioAnalytics.TodayChange(holdings, navs);

        Assert.Equal(10 * 1m + 20 * -1m, change!.Value.Amount);               // −₹10
        Assert.Equal(Math.Round(-10m / (10 * 104m + 20 * 50m) * 100, 2), change.Value.Percent);
        Assert.Null(PortfolioAnalytics.TodayChange([], navs));
    }

    [Fact]
    public void Movers_are_the_biggest_gains_and_the_losses_separately()
    {
        List<PortfolioHolding> holdings =
        [
            new() { SchemeName = "A", Units = 10, Nav = 120, InvestedAmount = 1000 },   // +200
            new() { SchemeName = "B", Units = 10, Nav = 105, InvestedAmount = 1000 },   // +50
            new() { SchemeName = "C", Units = 10, Nav = 90, InvestedAmount = 1000 },    // −100
        ];

        var (up, down) = PortfolioAnalytics.Movers(holdings, 2);

        Assert.Equal(["A", "B"], up.Select(h => h.SchemeName));
        Assert.Equal(["C"], down.Select(h => h.SchemeName));
    }
}
