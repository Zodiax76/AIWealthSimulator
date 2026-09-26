using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

public class PortfolioServiceTests
{
    private readonly InMemoryDb _db = new();
    private readonly SimulationService _simulation = new();

    private PortfolioService Sut() =>
        new(_db, _db, new OnboardingService(_db, _db, new ReadinessService(), FixedClock.Demo), _simulation, FixedClock.Demo);

    private static InvestmentViewModel Order(int fundId, decimal amount, string type = TransactionTypes.Purchase, bool ack = false) =>
        new() { FundId = fundId, Amount = amount, TransactionType = type, AcknowledgeRisk = ack };

    private Goal AddGoal(int clientId, decimal earmark = 50) =>
        _db.Goals.AddAndReturn(new Goal
        {
            GoalId = _db.Goals.Count + 1, ClientId = clientId, Name = "Retire", TargetAmountToday = 10_000_000, TargetYear = 2046,
            InflationPercent = 6, MonthlySip = 20_000, StepUpPercent = 5, EarmarkPercent = earmark,
        });

    [Fact]
    public async Task Clients_cannot_transact_until_their_account_is_ready()
    {
        var c = _db.AddClient(riskProfile: RiskProfiles.Balanced);
        var fund = _db.AddFund("Debt", "Moderate");

        var result = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 5_000));

        Assert.False(result.Succeeded);
        Assert.Equal("Add your personal details.", result.Error);
        Assert.Empty(_db.Transactions);
    }

    [Fact]
    public async Task Purchases_below_the_fund_minimum_are_rejected()
    {
        var c = _db.AddReadyClient();
        var fund = _db.AddFund("Debt", "Moderate", min: 1_000);

        var result = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 500));

        Assert.False(result.Succeeded);
        Assert.Equal("The minimum investment for this fund is ₹1,000.", result.Error);
    }

    [Fact]
    public async Task A_fund_riskier_than_the_profile_needs_an_explicit_acknowledgement()
    {
        var c = _db.AddReadyClient(RiskProfiles.Balanced);
        var fund = _db.AddFund("Equity", "Very High");

        var withoutAck = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 5_000));
        var withAck = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 5_000, ack: true));

        Assert.False(withoutAck.Succeeded);
        Assert.Equal("This fund is riskier than your Balanced profile. Tick the box to confirm you understand the risk.", withoutAck.Error);
        Assert.True(withAck.Succeeded);
        Assert.Single(_db.Transactions);
    }

    [Fact]
    public async Task A_suitable_purchase_is_recorded_at_the_current_NAV()
    {
        var c = _db.AddReadyClient();
        var fund = _db.AddFund("Debt", "Moderate", nav: 50);

        var result = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 10_000));

        Assert.True(result.Succeeded);
        Assert.Equal(200m, _db.Holdings.Single().Units);
    }

    [Fact]
    public async Task Redemptions_cannot_exceed_the_value_held()
    {
        var c = _db.AddReadyClient();
        var fund = _db.AddFund("Debt", "Moderate", nav: 100);
        _db.AddHolding(c.ClientId, fund, units: 10, invested: 900);

        var result = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 2_000, TransactionTypes.Redemption));

        Assert.False(result.Succeeded);
        Assert.Equal("You hold ₹1,000 in this fund, so you can redeem up to that amount.", result.Error);
    }

    [Fact]
    public async Task Database_rule_violations_come_back_as_messages()
    {
        var c = _db.AddReadyClient();
        var fund = _db.AddFund("Debt", "Moderate");
        _db.TransactionError = "Fund not found or no longer open for investment.";

        var result = await Sut().TransactAsync(c.ClientId, Order(fund.FundId, 5_000));

        Assert.False(result.Succeeded);
        Assert.Equal("Fund not found or no longer open for investment.", result.Error);
    }

    [Fact]
    public async Task Goal_plans_use_the_current_mix_and_the_earmarked_corpus()
    {
        var c = _db.AddReadyClient();
        _db.AddHolding(c.ClientId, _db.AddFund("Equity"), units: 600, invested: 50_000);   // ₹60,000
        _db.AddHolding(c.ClientId, _db.AddFund("Debt", "Moderate"), units: 400, invested: 40_000); // ₹40,000
        var goal = AddGoal(c.ClientId, earmark: 50);

        var plan = await Sut().PlanGoalAsync(c.ClientId, goal.GoalId, new WhatIf());

        Assert.NotNull(plan);
        Assert.False(plan.UsesModelAllocation);
        Assert.Equal(50_000m, plan.CorpusToday);
        Assert.Equal(0.6 * 12.0 + 0.4 * 7.2, plan.Assumptions.ExpectedReturnPercent, 3);
    }

    [Fact]
    public async Task Goal_plans_can_try_the_model_mix_for_the_risk_profile()
    {
        var c = _db.AddReadyClient(RiskProfiles.Aggressive);
        _db.AddHolding(c.ClientId, _db.AddFund("Liquid", "Low to Moderate"), units: 1_000, invested: 100_000);
        var goal = AddGoal(c.ClientId);

        var plan = await Sut().PlanGoalAsync(c.ClientId, goal.GoalId, new WhatIf(UseModelAllocation: true));

        Assert.True(plan!.UsesModelAllocation);
        Assert.Equal(GoalPlanner.ModelAllocation(RiskProfiles.Aggressive), plan.AllocationUsed);
    }

    [Fact]
    public async Task An_empty_portfolio_is_planned_with_the_model_mix()
    {
        var c = _db.AddReadyClient();
        var goal = AddGoal(c.ClientId);

        var plan = await Sut().PlanGoalAsync(c.ClientId, goal.GoalId, new WhatIf());

        Assert.True(plan!.UsesModelAllocation);
        Assert.Equal(0m, plan.CorpusToday);
    }

    [Fact]
    public async Task Another_clients_goal_is_not_found()
    {
        var owner = _db.AddReadyClient();
        var other = _db.AddReadyClient();
        var goal = AddGoal(owner.ClientId);

        Assert.Null(await Sut().PlanGoalAsync(other.ClientId, goal.GoalId, new WhatIf()));
    }

    [Fact]
    public async Task Goals_must_be_in_the_future()
    {
        var c = _db.AddReadyClient();

        var result = await Sut().SaveGoalAsync(c.ClientId, new GoalInput { Name = "Car", TargetAmountToday = 800_000, TargetYear = 2025, MonthlySip = 5_000 });

        Assert.False(result.Succeeded);
        Assert.Equal("Pick a target year after 2026.", result.Error);
    }

    [Fact]
    public async Task The_portfolio_view_includes_allocation_goals_and_readiness()
    {
        var c = _db.AddReadyClient();
        _db.AddHolding(c.ClientId, _db.AddFund("Equity"), units: 100, invested: 9_000);
        AddGoal(c.ClientId);

        var vm = await Sut().GetPortfolioAsync(c.ClientId);

        Assert.Equal(10_000m, vm!.CurrentValue);
        Assert.Equal("Equity", vm.Allocation.Single().AssetClass);
        Assert.Single(vm.Goals);
        Assert.True(vm.Readiness.IsReadyToInvest);
    }
}

internal static class ListExtensions
{
    public static T AddAndReturn<T>(this List<T> list, T item)
    {
        list.Add(item);
        return item;
    }
}
