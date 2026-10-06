using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The simulated investment platform (brief §13): schemes with synthetic NAV history, buy and redeem, SIPs,
/// transactions, the risk questionnaire, goals, the Monte Carlo planner, stress tests and the SIP calculator.
/// Nothing here reaches a real exchange, bank or payment system.
/// </summary>
[Authorize(Roles = Roles.Client)]
public class InvestmentController(IPortfolioService portfolios, TimeProvider clock) : Controller
{
    private int ClientId => User.GetClientId()!.Value;

    /// <summary>Explore funds: search, filters and sort come from the query string, so a search can be bookmarked.</summary>
    public async Task<IActionResult> Schemes([FromQuery] SchemeFilter filter) => View(await portfolios.GetSchemesAsync(ClientId, InstrumentTypes.MutualFund, filter));

    /// <summary>The synthetic listed companies, bought and sold in whole shares.</summary>
    public async Task<IActionResult> Stocks([FromQuery] SchemeFilter filter) => View(await portfolios.GetSchemesAsync(ClientId, InstrumentTypes.Stock, filter));

    /// <summary>Compare up to three funds or stocks (ids from the query string, so a comparison can be bookmarked).</summary>
    public async Task<IActionResult> Compare([FromQuery] string[]? ids, string range = "1Y") =>
        View(await portfolios.CompareAsync(ClientId, (ids ?? []).Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0), range));

    /// <summary>AI insights: the portfolio health check, movers and performance, all worked out on the server.</summary>
    public async Task<IActionResult> Insights()
    {
        var model = await portfolios.GetInsightsAsync(ClientId);
        return model is null ? NotFound() : View(model);
    }

    /// <summary>The AI suggestions: fund picks, rebalancing, SIP per goal and stocks, worked out by fixed rules.</summary>
    public async Task<IActionResult> Suggestions() => View(await portfolios.GetSuggestionsAsync(ClientId));

    public async Task<IActionResult> Scheme(int id, string range = "1Y")
    {
        var page = await portfolios.GetSchemeAsync(ClientId, id, range);
        return page is null ? NotFound() : View(page);
    }

    [HttpGet]
    public async Task<IActionResult> Trade(int schemeId, string type = TransactionTypes.Purchase, decimal? amount = null, int? quantity = null)
    {
        var form = await portfolios.GetTradeFormAsync(ClientId, schemeId, type);
        if (form is null) return NotFound();
        // A suggestion links here with its amount or share count filled in; the order is still checked when placed.
        if (amount is > 0 && !form.Scheme!.IsStock) form.Amount = Math.Min(amount.Value, 10_000_000);
        if (quantity is > 0 && form.Scheme!.IsStock) form.Quantity = Math.Min(quantity.Value, 1_000_000);
        return View(form);
    }

    [HttpPost]
    public async Task<IActionResult> Trade(TradeInput input)
    {
        if (ModelState.IsValid)
        {
            var result = await portfolios.TradeAsync(ClientId, input);
            if (result.Succeeded)
            {
                TempData["Success"] = input.Quantity is { } shares && !input.RedeemAll
                    ? $"{(input.TransactionType == TransactionTypes.Redemption ? "Sold" : "Bought")} {shares} share{(shares == 1 ? "" : "s")} for {Inr.Format(input.Amount)} at today's price (simulated)."
                    : input.TransactionType == TransactionTypes.Redemption
                    ? input.RedeemAll ? "All units redeemed at today's NAV (simulated)." : $"Redemption of {Inr.Format(input.Amount)} done at today's NAV (simulated)."
                    : $"Purchase of {Inr.Format(input.Amount)} done at today's NAV (simulated).";
                return RedirectToAction(nameof(Holdings));
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        var form = await portfolios.GetTradeFormAsync(ClientId, input.SchemeId, input.TransactionType);
        if (form is null) return NotFound();
        form.Amount = input.Amount;
        form.Quantity = input.Quantity ?? form.Quantity;
        form.RedeemAll = input.RedeemAll;
        form.AcknowledgeRisk = input.AcknowledgeRisk;
        return View(form);
    }

    public async Task<IActionResult> Holdings()
    {
        var portfolio = await portfolios.GetPortfolioAsync(ClientId);
        if (portfolio is null) return NotFound();
        ViewData["Performance"] = await portfolios.GetPerformanceAsync(ClientId);
        return View(portfolio);
    }

    public async Task<IActionResult> Transactions(DateTime? from, DateTime? to, string? type, int page = 1)
    {
        var model = await portfolios.GetTransactionsAsync(ClientId, from, to, type);
        model.Page = Math.Clamp(page, 1, model.PageCount);
        return View(model);
    }

    // ---------------- SIPs ----------------

    public async Task<IActionResult> Sip() => View(await portfolios.GetSipPageAsync(ClientId));

    [HttpPost]
    public async Task<IActionResult> CreateSip([Bind(Prefix = "Input")] SipInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Sip));
        }
        var result = await portfolios.CreateSipAsync(ClientId, input);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? $"SIP of {Inr.Format(input.MonthlyAmount)} a month set up." : result.Error;
        return RedirectToAction(nameof(Sip));
    }

    [HttpPost]
    public async Task<IActionResult> SipStatus(int id, string status)
    {
        var result = await portfolios.SetSipStatusAsync(ClientId, id, status);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? $"SIP {status.ToLowerInvariant()}." : result.Error;
        return RedirectToAction(nameof(Sip));
    }

    /// <summary>The simulator has no clock ticking in the background, so due instalments are paid when asked.</summary>
    [HttpPost]
    public async Task<IActionResult> RunSip()
    {
        var (paid, error) = await portfolios.RunDueInstalmentsAsync(ClientId);
        TempData[error is null ? "Success" : "Error"] = error ?? (paid == 0 ? "No instalments were due." : $"{paid} SIP instalment{(paid == 1 ? "" : "s")} paid, each at its own day's NAV.");
        return RedirectToAction(nameof(Sip));
    }

    // ---------------- risk profile ----------------

    [HttpGet]
    public IActionResult RiskProfile() => View(new RiskProfileInput());

    [HttpPost]
    public async Task<IActionResult> RiskProfile(RiskProfileInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var result = await portfolios.SaveRiskProfileAsync(ClientId, input);
        if (!result.Succeeded) { ModelState.AddModelError(string.Empty, result.Error!); return View(input); }
        TempData["Success"] = $"Your risk profile is {RiskProfiler.FromScore(input.Score)} (score {input.Score} of 20). Schemes riskier than that will ask you to confirm.";
        return RedirectToAction(nameof(Schemes));
    }

    // ---------------- goals, planner, stress tests, calculator ----------------

    [HttpGet]
    public async Task<IActionResult> Goals(int? edit = null)
    {
        var portfolio = await portfolios.GetPortfolioAsync(ClientId);
        if (portfolio is null) return NotFound();
        var goal = portfolio.Goals.FirstOrDefault(g => g.GoalId == edit);
        ViewBag.Form = goal is null
            ? new GoalInput { TargetYear = IndiaTime.Today(clock).Year + 10 }
            : new GoalInput
            {
                GoalId = goal.GoalId, Name = goal.Name, TargetAmountToday = goal.TargetAmountToday, TargetYear = goal.TargetYear,
                InflationPercent = goal.InflationPercent, MonthlySip = goal.MonthlySip, StepUpPercent = goal.StepUpPercent, EarmarkPercent = goal.EarmarkPercent,
            };
        // The chance and the SIP for an 80% chance come from the same Monte Carlo runs as the AI suggestions.
        IReadOnlyList<SipSuggestion> sips = portfolio.Goals.Count == 0 ? [] : (await portfolios.GetSuggestionsAsync(ClientId)).Sips;
        ViewData["Cards"] = portfolio.Goals.Select(g =>
        {
            var s = sips.FirstOrDefault(x => x.GoalId == g.GoalId);
            return GoalCards.Build(g, portfolio.CurrentValue, IndiaTime.Today(clock).Year, s?.ProbabilityPercent, s?.RequiredSip);
        }).ToList();
        return View(portfolio);
    }

    [HttpPost]
    public async Task<IActionResult> SaveGoal(GoalInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
            return RedirectToAction(nameof(Goals));
        }
        var result = await portfolios.SaveGoalAsync(ClientId, input);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? $"Saved \"{input.Name}\"." : result.Error;
        return RedirectToAction(nameof(Goals));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteGoal(int id)
    {
        var result = await portfolios.DeleteGoalAsync(ClientId, id);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Goal deleted." : result.Error;
        return RedirectToAction(nameof(Goals));
    }

    /// <summary>Monte Carlo goal planner. The what-if values travel in the query string so a scenario can be bookmarked.</summary>
    [HttpGet]
    public async Task<IActionResult> Planner(int id, decimal extraSip = 0, double haircut = 0, bool model = false)
    {
        var plan = await portfolios.PlanGoalAsync(ClientId, id,
            new WhatIf(Math.Clamp(extraSip, 0, AdvisorToolbox.MaxExtraSip), Math.Clamp(haircut, 0, AdvisorToolbox.MaxHaircut), model));
        return plan is null ? NotFound() : View(plan);
    }

    [HttpGet]
    public async Task<IActionResult> StressTest()
    {
        List<StressResult> results = [];
        foreach (var s in SimulationService.Scenarios)
            results.Add(await portfolios.StressTestAsync(ClientId, s.Key));
        return View(results);
    }

    /// <summary>The SIP calculator with an assumed return (brief §14): deterministic C#, no AI and no randomness.</summary>
    [HttpGet]
    public IActionResult Calculator(ScenarioInput? input)
    {
        input ??= new ScenarioInput();
        if (!ModelState.IsValid) return View(new CalculatorViewModel(input, null));
        return View(new CalculatorViewModel(input, ScenarioCalculator.Calculate(input)));
    }

    /// <summary>The same calculation as JSON, so the calculator page can update as the inputs change. Still worked out here, on the server.</summary>
    [HttpGet]
    public IActionResult CalculatorData(ScenarioInput input)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).Distinct() });
        var r = ScenarioCalculator.Calculate(input);
        return Json(new
        {
            r.TotalInvested, r.FinalValue, r.Gain, r.RequiredSip, r.TargetReachedInYear, r.PrincipalPercent, r.MonthlyRatePercent,
            years = r.Years.Select(y => new { y.Year, y.MonthlySip, invested = y.InvestedToDate, y.Value, y.Gain }),
        });
    }
}

public record CalculatorViewModel(ScenarioInput Input, ScenarioResult? Result);
