using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public interface IPortfolioService
{
    Task<PortfolioViewModel?> GetPortfolioAsync(int clientId);
    Task<FundListViewModel> GetFundsAsync(int clientId);
    Task<InvestmentViewModel?> GetTransactionFormAsync(int clientId, int fundId, string transactionType);
    Task<ServiceResult> TransactAsync(int clientId, InvestmentViewModel input);
    Task<ServiceResult> SaveGoalAsync(int clientId, GoalInput input);
    Task DeleteGoalAsync(int clientId, int goalId);
    Task<GoalPlanViewModel?> PlanGoalAsync(int clientId, int goalId, WhatIf whatIf);
    Task<StressResult> StressTestAsync(int clientId, string scenario);
    Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 100);
}

/// <summary>Holdings, simulated transactions, goals and what-if planning for one client.</summary>
public sealed class PortfolioService(
    IInvestmentRepository investments,
    IClientRepository clients,
    IOnboardingService onboarding,
    ISimulationService simulation,
    TimeProvider clock) : IPortfolioService
{
    private int CurrentYear => clock.GetUtcNow().Year;

    /// <summary>Share of current value per asset class, largest first. Percentages add to 100.</summary>
    public static List<AllocationSlice> ComputeAllocation(IEnumerable<PortfolioHolding> holdings)
    {
        var groups = holdings
            .GroupBy(h => h.AssetClass)
            .Select(g => (AssetClass: g.Key, Value: g.Sum(h => h.CurrentValue)))
            .Where(g => g.Value > 0)
            .OrderByDescending(g => g.Value)
            .ToList();
        var total = groups.Sum(g => g.Value);
        if (total == 0) return [];

        // Largest-remainder rounding to one decimal, so the slices always add to exactly 100.
        var raw = groups.Select(g => g.Value / total * 1000m).ToList();
        var tenths = raw.Select(Math.Floor).ToList();
        var shortfall = 1000m - tenths.Sum();
        foreach (var i in raw.Select((r, i) => (Remainder: r - Math.Floor(r), i)).OrderByDescending(x => x.Remainder).Take((int)shortfall).Select(x => x.i))
            tenths[i] += 1;

        return groups.Select((g, i) => new AllocationSlice(g.AssetClass, g.Value, tenths[i] / 10m)).ToList();
    }

    public async Task<PortfolioViewModel?> GetPortfolioAsync(int clientId)
    {
        var client = await clients.GetByIdAsync(clientId);
        var account = await onboarding.GetAsync(clientId);
        if (client is null || account is null) return null;

        var holdings = await investments.GetHoldingsAsync(clientId);
        return new PortfolioViewModel
        {
            ClientId = clientId,
            ClientCode = client.ClientCode,
            ClientName = client.FullName,
            RiskProfile = client.RiskProfile,
            OnboardingStatus = account.Onboarding.Status,
            Holdings = holdings,
            RecentTransactions = await investments.GetTransactionsAsync(clientId, 10),
            Allocation = ComputeAllocation(holdings),
            Goals = await investments.GetGoalsAsync(clientId),
            Readiness = account.Readiness,
        };
    }

    public async Task<FundListViewModel> GetFundsAsync(int clientId)
    {
        var portfolio = await GetPortfolioAsync(clientId);
        var funds = await investments.GetActiveFundsAsync();
        return new FundListViewModel
        {
            RiskProfile = portfolio?.RiskProfile,
            CanInvest = portfolio?.Readiness.IsReadyToInvest ?? false,
            BlockedReason = portfolio?.Readiness.NextAction,
            Funds = funds.Select(f => new FundRow(f, RiskProfiler.IsSuitable(portfolio?.RiskProfile, f.RiskLevel), HeldValue(portfolio?.Holdings ?? [], f.FundId))).ToList(),
        };
    }

    public async Task<InvestmentViewModel?> GetTransactionFormAsync(int clientId, int fundId, string transactionType)
    {
        var fund = await investments.GetFundAsync(fundId);
        var portfolio = await GetPortfolioAsync(clientId);
        if (fund is null || portfolio is null) return null;

        return new InvestmentViewModel
        {
            FundId = fundId,
            TransactionType = transactionType,
            Fund = fund,
            HeldValue = HeldValue(portfolio.Holdings, fundId),
            RiskProfile = portfolio.RiskProfile,
            IsSuitable = RiskProfiler.IsSuitable(portfolio.RiskProfile, fund.RiskLevel),
            // Redemptions default to everything held, the most common case.
            Amount = transactionType == TransactionTypes.Redemption ? HeldValue(portfolio.Holdings, fundId) : fund.MinInvestment,
        };
    }

    public async Task<ServiceResult> TransactAsync(int clientId, InvestmentViewModel input)
    {
        var account = await onboarding.GetAsync(clientId);
        if (account is null) return ServiceResult.Fail("Client not found.");
        if (!account.Readiness.IsReadyToInvest)
            return ServiceResult.Fail(account.Readiness.NextAction ?? "Your account is not ready to invest yet.");

        var fund = await investments.GetFundAsync(input.FundId);
        if (fund is null || !fund.IsActive) return ServiceResult.Fail("This fund is not open for investment.");

        if (input.TransactionType == TransactionTypes.Redemption)
        {
            var held = HeldValue(await investments.GetHoldingsAsync(clientId), fund.FundId);
            if (input.Amount > held)
                return ServiceResult.Fail($"You hold {Inr.Format(held)} in this fund, so you can redeem up to that amount.");
        }
        else if (input.TransactionType is TransactionTypes.Purchase or TransactionTypes.Sip)
        {
            if (input.Amount < fund.MinInvestment)
                return ServiceResult.Fail($"The minimum investment for this fund is {Inr.Format(fund.MinInvestment)}.");
            if (!RiskProfiler.IsSuitable(account.RiskProfile, fund.RiskLevel) && !input.AcknowledgeRisk)
                return ServiceResult.Fail($"This fund is riskier than your {account.RiskProfile} profile. Tick the box to confirm you understand the risk.");
        }
        else return ServiceResult.Fail("Choose purchase, SIP or redemption.");

        try
        {
            await investments.RecordTransactionAsync(clientId, fund.FundId, input.TransactionType, input.Amount);
        }
        catch (BusinessRuleException ex)
        {
            return ServiceResult.Fail(ex.Message);
        }
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveGoalAsync(int clientId, GoalInput input)
    {
        if (input.TargetYear <= CurrentYear) return ServiceResult.Fail($"Pick a target year after {CurrentYear}.");
        if (input.GoalId != 0 && await investments.GetGoalAsync(clientId, input.GoalId) is null) return ServiceResult.Fail("Goal not found.");

        await investments.SaveGoalAsync(new Goal
        {
            GoalId = input.GoalId,
            ClientId = clientId,
            Name = input.Name.Trim(),
            TargetAmountToday = input.TargetAmountToday,
            TargetYear = input.TargetYear,
            InflationPercent = input.InflationPercent,
            MonthlySip = input.MonthlySip,
            StepUpPercent = input.StepUpPercent,
            EarmarkPercent = input.EarmarkPercent,
        });
        return ServiceResult.Ok;
    }

    public Task DeleteGoalAsync(int clientId, int goalId) => investments.DeleteGoalAsync(clientId, goalId);

    public async Task<GoalPlanViewModel?> PlanGoalAsync(int clientId, int goalId, WhatIf whatIf)
    {
        var goal = await investments.GetGoalAsync(clientId, goalId);
        var portfolio = goal is null ? null : await GetPortfolioAsync(clientId);
        if (goal is null || portfolio is null) return null;

        // An empty portfolio has no mix of its own, so plan it on the profile's model mix.
        var useModel = whatIf.UseModelAllocation || portfolio.Allocation.Count == 0;
        var allocation = useModel ? GoalPlanner.ModelAllocation(portfolio.RiskProfile) : portfolio.Allocation;
        var assumptions = simulation.AssumptionsFor(allocation);
        var input = GoalPlanner.BuildInput(goal, portfolio.CurrentValue, assumptions, whatIf, CurrentYear);

        decimal? required;
        try { required = simulation.RequiredMonthlySip(input); }
        catch (InvalidOperationException) { required = null; }

        return new GoalPlanViewModel
        {
            Goal = goal,
            Projection = simulation.ProjectGoal(input),
            RequiredMonthlySip = required,
            Assumptions = assumptions,
            AllocationUsed = allocation,
            UsesModelAllocation = useModel,
            WhatIf = whatIf,
            RiskProfile = portfolio.RiskProfile,
            CorpusToday = input.CurrentCorpus,
            StartYear = CurrentYear,
        };
    }

    public Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 100) => investments.GetTransactionsAsync(clientId, take);

    public async Task<StressResult> StressTestAsync(int clientId, string scenario) =>
        simulation.StressTest(await investments.GetHoldingsAsync(clientId), scenario);

    private static decimal HeldValue(IEnumerable<PortfolioHolding> holdings, int fundId) =>
        holdings.Where(h => h.FundId == fundId).Sum(h => h.CurrentValue);
}
