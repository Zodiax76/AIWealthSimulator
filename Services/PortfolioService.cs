using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public interface IPortfolioService
{
    Task<PortfolioViewModel?> GetPortfolioAsync(int clientId);
    /// <summary>The mutual funds, or with <see cref="InstrumentTypes.Stock"/> the stocks, with suitability and 1-year return.</summary>
    Task<SchemeListViewModel> GetSchemesAsync(int clientId, string instrumentType = InstrumentTypes.MutualFund, SchemeFilter? filter = null);
    Task<SchemeDetailViewModel?> GetSchemeAsync(int clientId, int schemeId, string range);
    Task<TradeInput?> GetTradeFormAsync(int clientId, int schemeId, string transactionType);
    Task<ServiceResult> TradeAsync(int clientId, TradeInput input);
    Task<SipPageViewModel> GetSipPageAsync(int clientId);
    Task<ServiceResult> CreateSipAsync(int clientId, SipInput input);
    Task<ServiceResult> SetSipStatusAsync(int clientId, int sipPlanId, string status);
    /// <summary>Pays every SIP instalment due up to today, each at that day's NAV. Returns how many were paid.</summary>
    Task<(int Paid, string? Error)> RunDueInstalmentsAsync(int clientId);
    Task<TransactionListViewModel> GetTransactionsAsync(int clientId, DateTime? from, DateTime? to, string? type);
    Task<ServiceResult> SaveRiskProfileAsync(int clientId, RiskProfileInput input);
    Task<ServiceResult> SaveGoalAsync(int clientId, GoalInput input);
    Task<ServiceResult> DeleteGoalAsync(int clientId, int goalId);
    Task<GoalPlanViewModel?> PlanGoalAsync(int clientId, int goalId, WhatIf whatIf);
    Task<StressResult> StressTestAsync(int clientId, string scenario);
    /// <summary>The AI suggestions: fund picks, rebalancing, SIP per goal and stock picks, by fixed rules (<see cref="SuggestionEngine"/>).</summary>
    Task<Suggestions> GetSuggestionsAsync(int clientId);
    Task<List<Transaction>> GetRecentTransactionsAsync(int clientId, int take = 100);
    /// <summary>The value-over-time series, XIRR and today's change (<see cref="PortfolioAnalytics"/>).</summary>
    Task<PortfolioPerformance> GetPerformanceAsync(int clientId);
    /// <summary>The AI insights page (and the dashboard's insight card): health check, performance, movers and suggestions.</summary>
    Task<InsightsViewModel?> GetInsightsAsync(int clientId);
    /// <summary>Up to three funds or stocks side by side; unknown ids are ignored.</summary>
    Task<CompareViewModel> CompareAsync(int clientId, IEnumerable<int> ids, string range);
}

/// <summary>
/// The simulated investment platform (brief §13). All orders are simulated: nothing reaches BSE StAR MF, a bank or any
/// real system. Investing needs the InvestmentReady status (brief §6), and a completed risk profile so that schemes
/// riskier than the client's profile can be flagged.
/// </summary>
public sealed class PortfolioService(
    IInvestmentRepository investments,
    IClientRepository clients,
    ISimulationService simulation,
    TimeProvider clock) : IPortfolioService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateTime Today => IndiaTime.Today(clock);
    private int CurrentYear => Today.Year;

    /// <summary>Share of current value per asset class, largest first. Percentages add to exactly 100.</summary>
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
        var profile = await clients.GetProfileAsync(clientId);
        if (profile is null) return null;

        var holdings = await investments.GetHoldingsAsync(clientId);
        var recent = await investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: 10));
        var all = await investments.GetTransactionsAsync(new TransactionFilter(clientId, TransactionType: TransactionTypes.Redemption, Take: int.MaxValue));
        return new PortfolioViewModel
        {
            ClientId = clientId,
            ClientCode = profile.Client.DemoUcc,
            ClientName = profile.Client.FullName,
            ClientType = profile.Client.ClientType,
            RiskProfile = profile.Client.RiskProfile,
            OnboardingStatus = profile.Onboarding.Status,
            Holdings = holdings,
            RecentTransactions = recent,
            Allocation = ComputeAllocation(holdings),
            Goals = await investments.GetGoalsAsync(clientId),
            SipPlans = await investments.GetSipPlansAsync(clientId),
            Readiness = ReadinessService.Evaluate(profile, Today),
            RealizedGain = all.Sum(t => t.RealizedGain ?? 0),
        };
    }

    public async Task<CompareViewModel> CompareAsync(int clientId, IEnumerable<int> ids, string range)
    {
        range = range is "1M" or "6M" or "1Y" or "3Y" or "Max" ? range : "1Y";
        var catalogue = (await investments.GetSchemesAsync()).OrderBy(s => s.IsStock).ThenBy(s => s.SchemeName).ToList();
        var chosen = ids.Distinct().Select(id => catalogue.FirstOrDefault(s => s.SchemeId == id)).OfType<MutualFundScheme>().Take(CompareViewModel.MaxItems).ToList();
        var model = new CompareViewModel { Range = range, Catalogue = catalogue };
        if (chosen.Count == 0) return model;

        var profile = await clients.GetProfileAsync(clientId);
        var holdings = await investments.GetHoldingsAsync(clientId);
        var asOf = chosen.Min(s => s.NavDate);
        var from = range switch
        {
            "1M" => asOf.AddMonths(-1), "6M" => asOf.AddMonths(-6), "1Y" => asOf.AddYears(-1), "3Y" => asOf.AddYears(-3), _ => NavGenerator.SeriesStart,
        };
        var histories = new List<List<NavPoint>>();
        foreach (var s in chosen)
            histories.Add(await investments.GetNavHistoryAsync(s.SchemeId, NavGenerator.SeriesStart, asOf));

        // Every synthetic series has a point on every business day, so the first instrument's dates line up with the rest.
        var dates = histories[0].Where(p => p.NavDate >= from).Select(p => p.NavDate).ToList();
        var step = Math.Max(1, dates.Count / 260);   // about 260 points at most
        dates = dates.Where((_, i) => i % step == 0 || i == dates.Count - 1).ToList();
        model.Labels = dates.Select(d => d.ToString("dd MMM yy")).ToList();
        for (var i = 0; i < chosen.Count; i++)
        {
            var s = chosen[i];
            var byDate = histories[i].ToDictionary(p => p.NavDate.Date, p => p.Nav);
            var base0 = histories[i].First(p => p.NavDate >= from).Nav;
            var rebased = dates.Select(d => Math.Round((byDate.TryGetValue(d.Date, out var nav) ? nav : base0) / base0 * 100, 2)).ToList();
            var full = histories[i];
            var returns = new SchemeReturns(s.SchemeName, s.NavDate, s.Nav,
                PointToPoint(full, asOf, 1), PointToPoint(full, asOf, 6), PointToPoint(full, asOf, 12), PointToPoint(full, asOf, 36));
            model.Items.Add(new CompareItem(s, returns, holdings.Where(h => h.SchemeId == s.SchemeId).Sum(h => h.CurrentValue),
                RiskProfiler.IsSuitable(profile?.Client.RiskProfile, s.RiskLevel), rebased));
        }
        return model;
    }

    public async Task<InsightsViewModel?> GetInsightsAsync(int clientId)
    {
        var portfolio = await GetPortfolioAsync(clientId);
        if (portfolio is null) return null;
        var catalogue = await investments.GetSchemesAsync();
        var suggestions = SuggestionEngine.Build(portfolio, catalogue, await ReturnsAsync(investments, catalogue), simulation, CurrentYear);
        var (contributors, detractors) = PortfolioAnalytics.Movers(portfolio.Holdings);
        return new InsightsViewModel
        {
            Portfolio = portfolio,
            Performance = await GetPerformanceAsync(clientId),
            Health = PortfolioHealth.Evaluate(portfolio, catalogue, suggestions),
            Suggestions = suggestions,
            Contributors = contributors,
            Detractors = detractors,
        };
    }

    public async Task<PortfolioPerformance> GetPerformanceAsync(int clientId)
    {
        var transactions = await investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: int.MaxValue));
        if (transactions.Count == 0) return PortfolioPerformance.Empty;
        var holdings = await investments.GetHoldingsAsync(clientId);
        var from = transactions.Min(t => t.NavDate).Date.AddDays(-10);
        var navs = new Dictionary<int, IReadOnlyList<NavPoint>>();
        foreach (var schemeId in transactions.Select(t => t.SchemeId).Distinct())
            navs[schemeId] = (await investments.GetNavHistoryAsync(schemeId, from, Today.AddDays(1))).OrderBy(p => p.NavDate).ToList();

        var asOf = navs.Values.Where(l => l.Count > 0).Select(l => l[^1].NavDate).DefaultIfEmpty(Today).Max();
        var current = holdings.Sum(h => h.CurrentValue);
        var today = PortfolioAnalytics.TodayChange(holdings, navs);
        return new PortfolioPerformance(
            PortfolioAnalytics.ValueSeries(transactions, navs, asOf),
            PortfolioAnalytics.Xirr(PortfolioAnalytics.CashFlows(transactions, current, asOf)),
            today?.Amount, today?.Percent, asOf);
    }

    public async Task<SchemeListViewModel> GetSchemesAsync(int clientId, string instrumentType = InstrumentTypes.MutualFund, SchemeFilter? filter = null)
    {
        filter ??= new SchemeFilter();
        var profile = await clients.GetProfileAsync(clientId);
        var holdings = await investments.GetHoldingsAsync(clientId);
        var schemes = (await investments.GetSchemesAsync()).Where(s => s.InstrumentType == instrumentType).ToList();
        var rows = new List<SchemeRow>();
        foreach (var s in schemes)
        {
            var history = await investments.GetNavHistoryAsync(s.SchemeId, s.NavDate.AddYears(-3).AddDays(-10), s.NavDate);
            rows.Add(new SchemeRow(s, RiskProfiler.IsSuitable(profile?.Client.RiskProfile, s.RiskLevel),
                holdings.Where(h => h.SchemeId == s.SchemeId).Sum(h => h.CurrentValue), PointToPoint(history, s.NavDate, 12), PointToPoint(history, s.NavDate, 36)));
        }

        var q = filter.Q?.Trim();
        var shown = rows.Where(r =>
                (string.IsNullOrEmpty(q) || $"{r.Scheme.SchemeName} {r.Scheme.Category} {r.Scheme.FundHouse} {r.Scheme.SchemeCode} {r.Scheme.AssetClass}".Contains(q, StringComparison.OrdinalIgnoreCase))
                && (string.IsNullOrEmpty(filter.AssetClass) || r.Scheme.AssetClass == filter.AssetClass)
                && (string.IsNullOrEmpty(filter.Risk) || r.Scheme.RiskLevel == filter.Risk)
                && (string.IsNullOrEmpty(filter.House) || r.Scheme.FundHouse == filter.House)
                && (string.IsNullOrEmpty(filter.Category) || r.Scheme.Category == filter.Category))
            .ToList();
        shown = filter.Sort switch
        {
            "return3y" => shown.OrderByDescending(r => r.ThreeYearReturnPercent ?? decimal.MinValue).ToList(),
            "expense" => shown.OrderBy(r => r.Scheme.ExpenseRatio).ThenBy(r => r.Scheme.SchemeName).ToList(),
            "risk" => shown.OrderBy(r => Array.IndexOf(RiskLevels.Ordered, r.Scheme.RiskLevel)).ThenBy(r => r.Scheme.SchemeName).ToList(),
            "name" => shown.OrderBy(r => r.Scheme.SchemeName).ToList(),
            _ => shown.OrderByDescending(r => r.OneYearReturnPercent ?? decimal.MinValue).ToList(),
        };

        return new SchemeListViewModel
        {
            RiskProfile = profile?.Client.RiskProfile,
            CanInvest = profile?.Onboarding.Status == OnboardingStatuses.InvestmentReady,
            BlockedReason = BlockedReason(profile),
            Schemes = shown,
            Filter = filter,
            TotalCount = rows.Count,
            AssetClasses = schemes.Select(s => s.AssetClass).Distinct().OrderBy(a => a).ToList(),
            RiskLevels = RiskLevels.Ordered.Where(r => schemes.Any(s => s.RiskLevel == r)).ToList(),
            FundHouses = schemes.Select(s => s.FundHouse).Distinct().OrderBy(h => h).ToList(),
            Categories = schemes.Select(s => s.Category).Distinct().OrderBy(c => c).ToList(),
        };
    }

    public async Task<SchemeDetailViewModel?> GetSchemeAsync(int clientId, int schemeId, string range)
    {
        var scheme = await investments.GetSchemeAsync(schemeId);
        if (scheme is null) return null;
        var profile = await clients.GetProfileAsync(clientId);
        range = range is "1M" or "6M" or "1Y" or "3Y" or "Max" ? range : "1Y";
        var from = range switch
        {
            "1M" => scheme.NavDate.AddMonths(-1),
            "6M" => scheme.NavDate.AddMonths(-6),
            "1Y" => scheme.NavDate.AddYears(-1),
            "3Y" => scheme.NavDate.AddYears(-3),
            _ => NavGenerator.SeriesStart,
        };
        var full = await investments.GetNavHistoryAsync(schemeId, NavGenerator.SeriesStart, scheme.NavDate);
        var holding = (await investments.GetHoldingsAsync(clientId)).FirstOrDefault(h => h.SchemeId == schemeId);
        var isSuitable = RiskProfiler.IsSuitable(profile?.Client.RiskProfile, scheme.RiskLevel);
        var peerSchemes = (await investments.GetSchemesAsync())
            .Where(s => s.SchemeId != schemeId && s.InstrumentType == scheme.InstrumentType && (scheme.IsStock || s.AssetClass == scheme.AssetClass)).ToList();
        var peerReturns = await ReturnsAsync(investments, peerSchemes);
        var own = new SchemeReturns(scheme.SchemeName, scheme.NavDate, scheme.Nav,
            PointToPoint(full, scheme.NavDate, 1), PointToPoint(full, scheme.NavDate, 6), PointToPoint(full, scheme.NavDate, 12), PointToPoint(full, scheme.NavDate, 36));
        return new SchemeDetailViewModel
        {
            Perspective = FundPerspective.Build(scheme, own, peerSchemes.Select(s => (s, peerReturns[s.SchemeId])).ToList(), isSuitable, profile?.Client.RiskProfile),
            Scheme = scheme,
            History = full.Where(p => p.NavDate >= from).ToList(),
            Range = range,
            Returns = [("1 month", PointToPoint(full, scheme.NavDate, 1)), ("6 months", PointToPoint(full, scheme.NavDate, 6)),
                       ("1 year", PointToPoint(full, scheme.NavDate, 12)), ("3 years (a year)", PointToPoint(full, scheme.NavDate, 36))],
            HeldUnits = holding?.Units ?? 0,
            HeldValue = holding?.CurrentValue ?? 0,
            IsSuitable = RiskProfiler.IsSuitable(profile?.Client.RiskProfile, scheme.RiskLevel),
            CanInvest = profile?.Onboarding.Status == OnboardingStatuses.InvestmentReady,
            RiskProfile = profile?.Client.RiskProfile,
        };
    }

    public async Task<TradeInput?> GetTradeFormAsync(int clientId, int schemeId, string transactionType)
    {
        var scheme = await investments.GetSchemeAsync(schemeId);
        var profile = await clients.GetProfileAsync(clientId);
        if (scheme is null || profile is null) return null;
        var holding = (await investments.GetHoldingsAsync(clientId)).FirstOrDefault(h => h.SchemeId == schemeId);
        var redeem = transactionType == TransactionTypes.Redemption;
        return new TradeInput
        {
            SchemeId = schemeId,
            TransactionType = redeem ? TransactionTypes.Redemption : TransactionTypes.Purchase,
            Scheme = scheme,
            HeldValue = holding?.CurrentValue ?? 0,
            HeldUnits = holding?.Units ?? 0,
            RiskProfile = profile.Client.RiskProfile,
            IsSuitable = RiskProfiler.IsSuitable(profile.Client.RiskProfile, scheme.RiskLevel),
            Amount = redeem ? holding?.CurrentValue ?? 0 : scheme.MinInvestment,
            Quantity = scheme.IsStock ? (redeem ? (int)(holding?.Units ?? 0) : 1) : null,
        };
    }

    public async Task<ServiceResult> TradeAsync(int clientId, TradeInput input)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (BlockedReason(profile) is { } blocked) return ServiceResult.Fail(blocked);

        var scheme = await investments.GetSchemeAsync(input.SchemeId);
        if (scheme is null || !scheme.IsActive) return ServiceResult.Fail("This scheme is not open for investment.");

        // A stock is traded in whole shares: the amount is shares x today's price, so the units bought are exactly the shares.
        if (scheme.IsStock && !(input.TransactionType == TransactionTypes.Redemption && input.RedeemAll))
        {
            if (input.Quantity is not ({ } shares and >= 1)) return ServiceResult.Fail("Enter a whole number of shares: at least 1 share.");
            if (input.TransactionType == TransactionTypes.Redemption)
            {
                var held = (await investments.GetHoldingsAsync(clientId)).FirstOrDefault(h => h.SchemeId == scheme.SchemeId)?.Units ?? 0;
                if (shares > held) return ServiceResult.Fail($"You hold {held:0} shares of {scheme.SchemeName}, so you can sell at most {held:0} shares.");
            }
            input.Amount = Math.Round(shares * scheme.Nav, 2);
        }

        if (input.TransactionType == TransactionTypes.Purchase)
        {
            if (input.Amount < scheme.MinInvestment) return ServiceResult.Fail($"The minimum investment in this scheme is {Inr.Format(scheme.MinInvestment)}.");
            if (!RiskProfiler.IsSuitable(profile!.Client.RiskProfile, scheme.RiskLevel) && !input.AcknowledgeRisk)
                return ServiceResult.Fail($"This scheme's risk ({scheme.RiskLevel}) is above your {profile.Client.RiskProfile} profile. Tick the box to confirm you understand the risk.");
        }
        else if (input.TransactionType == TransactionTypes.Redemption)
        {
            if (!input.RedeemAll && input.Amount <= 0) return ServiceResult.Fail("Enter the amount to redeem, or choose to redeem all units.");
        }
        else return ServiceResult.Fail("Choose buy or redeem.");

        try
        {
            await investments.ExecuteTradeAsync(new TradeRequest(clientId, scheme.SchemeId, input.TransactionType, input.Amount, Now, input.RedeemAll));
            return ServiceResult.Ok;
        }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
    }

    public async Task<SipPageViewModel> GetSipPageAsync(int clientId)
    {
        var profile = await clients.GetProfileAsync(clientId);
        var plans = await investments.GetSipPlansAsync(clientId);
        return new SipPageViewModel
        {
            Plans = plans,
            Schemes = (await investments.GetSchemesAsync()).Where(s => !s.IsStock).ToList(),
            Input = new SipInput { StartDate = Today.AddDays(1) },
            DueInstalments = plans.Where(p => p.Status == SipStatuses.Active).Sum(p => DueCount(p.NextInstalmentDate)),
            CanInvest = profile?.Onboarding.Status == OnboardingStatuses.InvestmentReady,
            BlockedReason = BlockedReason(profile),
            RiskProfile = profile?.Client.RiskProfile,
        };
    }

    public async Task<ServiceResult> CreateSipAsync(int clientId, SipInput input)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (BlockedReason(profile) is { } blocked) return ServiceResult.Fail(blocked);
        var scheme = await investments.GetSchemeAsync(input.SchemeId);
        if (scheme is null || !scheme.IsActive) return ServiceResult.Fail("Choose a scheme that is open for investment.");
        if (scheme.IsStock) return ServiceResult.Fail("SIPs are for mutual funds. Buy shares with a one-off order on the Stocks page.");
        if (input.MonthlyAmount < scheme.MinSipAmount) return ServiceResult.Fail($"The minimum SIP in this scheme is {Inr.Format(scheme.MinSipAmount)} a month.");
        if (input.DayOfMonth is < 1 or > 28) return ServiceResult.Fail("Choose a day from 1 to 28.");
        if (input.StartDate is not { } start || start.Date < Today) return ServiceResult.Fail("The first instalment can't be in the past.");
        if (start.Date > Today.AddYears(1)) return ServiceResult.Fail("Start the SIP within the next 12 months.");
        if (!RiskProfiler.IsSuitable(profile!.Client.RiskProfile, scheme.RiskLevel) && !input.AcknowledgeRisk)
            return ServiceResult.Fail($"This scheme's risk ({scheme.RiskLevel}) is above your {profile.Client.RiskProfile} profile. Tick the box to confirm you understand the risk.");

        // The first instalment falls on the chosen day of the month, on or after the start date.
        var first = new DateTime(start.Year, start.Month, input.DayOfMonth);
        if (first < start.Date) first = first.AddMonths(1);
        await investments.CreateSipPlanAsync(new SipPlan
        {
            ClientId = clientId, SchemeId = scheme.SchemeId, MonthlyAmount = input.MonthlyAmount, DayOfMonth = input.DayOfMonth,
            StartDate = first, NextInstalmentDate = first, CreatedAt = Now,
        });
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SetSipStatusAsync(int clientId, int sipPlanId, string status)
    {
        if (status is not (SipStatuses.Active or SipStatuses.Paused or SipStatuses.Cancelled)) return ServiceResult.Fail("Unknown SIP status.");
        try
        {
            await investments.UpdateSipStatusAsync(clientId, sipPlanId, status, Now);
            return ServiceResult.Ok;
        }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
    }

    public async Task<(int Paid, string? Error)> RunDueInstalmentsAsync(int clientId)
    {
        var profile = await clients.GetProfileAsync(clientId);
        if (BlockedReason(profile) is { } blocked) return (0, blocked);
        var paid = 0;
        // A plan can be several months behind (if nobody signed in for a while), so keep going until nothing is due.
        for (var guard = 0; guard < 240; guard++)
        {
            var due = await investments.GetDueSipPlansAsync(clientId, Today);
            if (due.Count == 0) break;
            foreach (var plan in due)
            {
                try
                {
                    await investments.ExecuteTradeAsync(new TradeRequest(clientId, plan.SchemeId, TransactionTypes.Sip, plan.MonthlyAmount,
                        plan.NextInstalmentDate.Date.AddHours(9), SipPlanId: plan.SipPlanId));
                    paid++;
                }
                catch (ConcurrencyException) { /* already paid by another request; the next loop sees the new date */ }
                catch (BusinessRuleException ex) { return (paid, ex.Message); }
            }
        }
        return (paid, null);
    }

    public async Task<TransactionListViewModel> GetTransactionsAsync(int clientId, DateTime? from, DateTime? to, string? type) => new()
    {
        Transactions = await investments.GetTransactionsAsync(new TransactionFilter(clientId, from, to,
            TransactionTypes.All.Contains(type) ? type : null)),
        From = from,
        To = to,
        Type = TransactionTypes.All.Contains(type) ? type : null,
    };

    public Task<List<Transaction>> GetRecentTransactionsAsync(int clientId, int take = 100) =>
        investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: take));

    public async Task<Suggestions> GetSuggestionsAsync(int clientId)
    {
        var portfolio = await GetPortfolioAsync(clientId) ?? throw new InvalidOperationException($"Client {clientId} not found.");
        var catalogue = await investments.GetSchemesAsync();
        return SuggestionEngine.Build(portfolio, catalogue, await ReturnsAsync(investments, catalogue), simulation, CurrentYear);
    }

    /// <summary>Each scheme's or stock's point-to-point returns from its synthetic price history (1, 6, 12 and 36 months).</summary>
    public static async Task<Dictionary<int, SchemeReturns>> ReturnsAsync(IInvestmentRepository investments, IEnumerable<MutualFundScheme> schemes, CancellationToken ct = default)
    {
        var returns = new Dictionary<int, SchemeReturns>();
        foreach (var s in schemes)
        {
            var history = await investments.GetNavHistoryAsync(s.SchemeId, s.NavDate.AddYears(-3).AddDays(-10), s.NavDate, ct);
            returns[s.SchemeId] = new SchemeReturns(s.SchemeName, s.NavDate, s.Nav,
                PointToPoint(history, s.NavDate, 1), PointToPoint(history, s.NavDate, 6), PointToPoint(history, s.NavDate, 12), PointToPoint(history, s.NavDate, 36));
        }
        return returns;
    }

    public async Task<ServiceResult> SaveRiskProfileAsync(int clientId, RiskProfileInput input)
    {
        if (new[] { input.Horizon, input.Reaction, input.Experience, input.IncomeStability, input.Goal }.Any(a => a is < 1 or > 4))
            return ServiceResult.Fail("Answer every question.");
        await clients.SaveRiskProfileAsync(clientId, RiskProfiler.FromScore(input.Score), input.Score, Now);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveGoalAsync(int clientId, GoalInput input)
    {
        if (input.TargetYear <= CurrentYear) return ServiceResult.Fail($"Pick a target year after {CurrentYear}.");
        if (input.GoalId != 0 && await investments.GetGoalAsync(clientId, input.GoalId) is null) return ServiceResult.Fail("Goal not found.");
        await investments.SaveGoalAsync(new Goal
        {
            GoalId = input.GoalId, ClientId = clientId, Name = input.Name.Trim(), TargetAmountToday = input.TargetAmountToday,
            TargetYear = input.TargetYear, InflationPercent = input.InflationPercent, MonthlySip = input.MonthlySip,
            StepUpPercent = input.StepUpPercent, EarmarkPercent = input.EarmarkPercent,
        });
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> DeleteGoalAsync(int clientId, int goalId)
    {
        if (await investments.GetGoalAsync(clientId, goalId) is null) return ServiceResult.Fail("Goal not found.");
        await investments.DeleteGoalAsync(clientId, goalId);
        return ServiceResult.Ok;
    }

    public async Task<GoalPlanViewModel?> PlanGoalAsync(int clientId, int goalId, WhatIf whatIf)
    {
        var goal = await investments.GetGoalAsync(clientId, goalId);
        var portfolio = goal is null ? null : await GetPortfolioAsync(clientId);
        if (goal is null || portfolio is null) return null;

        // An empty portfolio has no mix of its own, so plan it on the profile's model mix.
        var useModel = whatIf.UseModelAllocation || portfolio.Allocation.Count == 0;
        var allocation = useModel ? GoalPlanner.ModelAllocation(portfolio.RiskProfile) : portfolio.Allocation;
        var assumptions = simulation.AssumptionsFor(allocation);
        var simInput = GoalPlanner.BuildInput(goal, portfolio.CurrentValue, assumptions, whatIf, CurrentYear);

        decimal? required;
        try { required = simulation.RequiredMonthlySip(simInput); }
        catch (InvalidOperationException) { required = null; }

        return new GoalPlanViewModel
        {
            Goal = goal, Projection = simulation.ProjectGoal(simInput), RequiredMonthlySip = required, Assumptions = assumptions,
            AllocationUsed = allocation, UsesModelAllocation = useModel, WhatIf = whatIf, RiskProfile = portfolio.RiskProfile,
            CorpusToday = simInput.CurrentCorpus, StartYear = CurrentYear,
        };
    }

    public async Task<StressResult> StressTestAsync(int clientId, string scenario) =>
        simulation.StressTest(await investments.GetHoldingsAsync(clientId), scenario);

    /// <summary>Why this client can't invest yet, or null when they can.</summary>
    private static string? BlockedReason(ClientProfile? p) => p switch
    {
        null => "Client not found.",
        { Onboarding.Status: not OnboardingStatuses.InvestmentReady } =>
            "Simulated investing opens once operations marks your account investment-ready. " +
            $"Your onboarding status is '{OnboardingStatuses.Label(p.Onboarding.Status)}'.",
        { Client.RiskProfile: null } => "Complete the short risk questionnaire first, so the simulator can flag schemes riskier than your profile.",
        _ => null,
    };

    private int DueCount(DateTime next)
    {
        var count = 0;
        for (var d = next.Date; d <= Today && count < 240; d = d.AddMonths(1)) count++;
        return count;
    }

    /// <summary>Return from the NAV <paramref name="months"/> months before <paramref name="asOf"/>; annualised when longer than a year.</summary>
    public static decimal? PointToPoint(IReadOnlyList<NavPoint> history, DateTime asOf, int months)
    {
        var end = history.LastOrDefault(p => p.NavDate <= asOf);
        var start = history.LastOrDefault(p => p.NavDate <= asOf.AddMonths(-months));
        if (end is null || start is null || start.Nav == 0 || start.NavDate < asOf.AddMonths(-months).AddDays(-7)) return null;
        var growth = (double)(end.Nav / start.Nav);
        var r = months > 12 ? Math.Pow(growth, 12.0 / months) - 1 : growth - 1;
        return Math.Round((decimal)r * 100, 2);
    }
}
