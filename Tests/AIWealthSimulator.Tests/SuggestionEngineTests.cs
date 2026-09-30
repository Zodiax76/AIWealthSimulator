using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using static AIWealthSimulator.Tests.TestWorld;

namespace AIWealthSimulator.Tests;

/// <summary>
/// The AI suggestions page and the get_suggestions tool: fund picks, rebalancing, SIP per goal and stock picks, all worked
/// out by fixed rules from the risk profile's model mix (the language model only explains them).
/// </summary>
public class SuggestionEngineTests
{
    private static async Task<(TestWorld World, int ClientId)> ClientAsync(string profile)
    {
        var w = new TestWorld();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: profile);
        return (w, clientId);
    }

    [Fact]
    public async Task A_portfolio_far_from_its_model_mix_gets_buy_and_sell_moves_in_rupees()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Aggressive);
        var equity = w.AddScheme(assetClass: "Equity", nav: 100);
        var debt = w.AddScheme(assetClass: "Debt", risk: "Moderate", nav: 100);
        w.AddScheme(assetClass: "Hybrid", risk: "High", nav: 100);
        w.AddScheme(assetClass: "Gold", risk: "High", nav: 100);
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, debt, TransactionTypes.Purchase, 100_000, Today));

        var s = await w.Portfolio.GetSuggestionsAsync(clientId);

        // Aggressive model mix: equity 80, hybrid 5, debt 7, gold 5, liquid 3. All ₹1 L is in debt.
        var buyEquity = Assert.Single(s.Rebalance, m => m.AssetClass == "Equity");
        Assert.Equal(80_000, buyEquity.Amount);
        Assert.Equal(equity, buyEquity.Instrument!.SchemeId);
        Assert.Equal(-93_000, Assert.Single(s.Rebalance, m => m.AssetClass == "Debt").Amount);
        Assert.DoesNotContain(s.Rebalance, m => m.AssetClass == "Liquid");   // 3 points away: inside the 5-point band
    }

    [Fact]
    public async Task A_lock_in_fund_is_never_the_everyday_pick_and_the_note_gives_the_net_money()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Aggressive);
        w.AddScheme(assetClass: "Equity", nav: 100, simulatedReturn: 30, name: "Tax Saver (ELSS) Test Fund");
        var index = w.AddScheme(assetClass: "Equity", nav: 100);
        var debt = w.AddScheme(assetClass: "Debt", risk: "Moderate", nav: 100);
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, debt, TransactionTypes.Purchase, 100_000, Today));

        var s = await w.Portfolio.GetSuggestionsAsync(clientId);

        Assert.Equal(index, Assert.Single(s.FundPicks, p => p.AssetClass == "Equity").Fund.SchemeId);
        // Buys of 80,000 equity + 5,000 hybrid + 5,000 gold against a 93,000 debt sale free 3,000.
        Assert.Contains("Together they free ₹3,000", s.RebalanceNote);
    }

    [Fact]
    public async Task A_conservative_client_gets_no_direct_shares_and_only_funds_their_riskometer_allows()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Conservative);
        w.AddScheme(assetClass: "Debt", risk: "Low to Moderate", nav: 100);
        w.AddScheme(assetClass: "Debt", risk: "Moderate", nav: 100);
        w.AddScheme(nav: 100, stock: true, category: "Banking", min: 1);

        var s = await w.Portfolio.GetSuggestionsAsync(clientId);

        Assert.Equal(0, s.StockCeilingPercent);
        Assert.Empty(s.StockPicks);
        Assert.Contains("don't suit", s.StockNote);
        var debtPick = Assert.Single(s.FundPicks, p => p.AssetClass == "Debt");
        Assert.True(debtPick.FitsProfile);
        Assert.Equal("Low to Moderate", debtPick.Fund.RiskLevel);
    }

    [Fact]
    public async Task When_no_fund_in_a_class_fits_the_profile_the_pick_says_so()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Balanced);
        w.AddScheme(assetClass: "Equity", risk: "Very High", nav: 100);

        var pick = Assert.Single((await w.Portfolio.GetSuggestionsAsync(clientId)).FundPicks, p => p.AssetClass == "Equity");

        Assert.False(pick.FitsProfile);
        Assert.Contains("risk tick", pick.Reason);
    }

    [Fact]
    public async Task An_aggressive_client_gets_up_to_three_stocks_from_new_sectors_within_the_budget()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Aggressive);
        var fund = w.AddScheme(assetClass: "Equity", nav: 100);
        var bank = w.AddScheme(nav: 500, stock: true, category: "Banking", min: 1, simulatedReturn: 10);
        foreach (var sector in new[] { "IT", "Pharma", "Power", "Retail" }) w.AddScheme(nav: 200, stock: true, category: sector, min: 1, simulatedReturn: 10);
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, fund, TransactionTypes.Purchase, 190_000, Today));
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, bank, TransactionTypes.Purchase, 10_000, Today));

        var s = await w.Portfolio.GetSuggestionsAsync(clientId);

        // 20% of ₹2 L is ₹40,000; ₹10,000 is already in shares, leaving ₹30,000.
        Assert.Equal(30_000, s.StockBudget);
        Assert.Equal(3, s.StockPicks.Count);
        Assert.Equal(3, s.StockPicks.Select(p => p.Stock.Category).Distinct().Count());
        Assert.DoesNotContain(s.StockPicks, p => p.Stock.Category == "Banking");   // already held
        Assert.True(s.StockPicks.Sum(p => p.Amount) <= s.StockBudget);
        Assert.All(s.StockPicks, p => Assert.Equal(Math.Round(p.Shares * p.Stock.Nav, 2), p.Amount));
    }

    [Fact]
    public async Task A_falling_stock_is_never_picked_and_fewer_picks_share_the_whole_budget()
    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Aggressive);
        var fund = w.AddScheme(assetClass: "Equity", nav: 100);
        w.AddScheme(nav: 100, stock: true, category: "IT", min: 1, simulatedReturn: 25);         // rising
        w.AddScheme(nav: 100, stock: true, category: "Pharma", min: 1, simulatedReturn: -40);    // falling
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, fund, TransactionTypes.Purchase, 100_000, Today));

        var s = await w.Portfolio.GetSuggestionsAsync(clientId);

        var pick = Assert.Single(s.StockPicks);
        Assert.Equal("IT", pick.Stock.Category);
        Assert.True(pick.Amount > s.StockBudget * 0.9m, $"one pick should use the whole {s.StockBudget} budget, not a third of it");
    }

    [Fact]
    public async Task An_underfunded_goal_gets_the_SIP_it_needs_for_an_80_percent_chance()    {
        var (w, clientId) = await ClientAsync(RiskProfiles.Growth);
        w.AddScheme(assetClass: "Equity", nav: 100);
        Ok(await w.Portfolio.SaveGoalAsync(clientId, new GoalInput { Name = "House", TargetAmountToday = 5_000_000, TargetYear = 2036, MonthlySip = 5_000 }));

        var sip = Assert.Single((await w.Portfolio.GetSuggestionsAsync(clientId)).Sips);

        Assert.True(sip.RequiredSip > sip.CurrentSip);
        Assert.StartsWith("Raise the SIP", sip.Advice);
        Assert.NotNull(sip.TopUpFund);
    }
}
