using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>Fund catalogue, simulated transactions, goals and the what-if simulators.</summary>
[Authorize(Roles = Roles.Client)]
public class InvestmentController(IPortfolioService portfolios) : Controller
{
    private int ClientId => User.GetClientId()!.Value;

    public async Task<IActionResult> Funds() => View(await portfolios.GetFundsAsync(ClientId));

    [HttpGet]
    public async Task<IActionResult> Transact(int fundId, string type = TransactionTypes.Purchase)
    {
        var form = await portfolios.GetTransactionFormAsync(ClientId, fundId, type);
        return form is null ? NotFound() : View(form);
    }

    [HttpPost]
    public async Task<IActionResult> Transact(InvestmentViewModel input)
    {
        if (ModelState.IsValid)
        {
            var result = await portfolios.TransactAsync(ClientId, input);
            if (result.Succeeded)
            {
                TempData["Success"] = input.TransactionType == TransactionTypes.Redemption
                    ? $"Redemption of {Inr.Format(input.Amount)} placed."
                    : $"{input.TransactionType} of {Inr.Format(input.Amount)} placed at today's NAV.";
                return RedirectToAction("Dashboard", "Client");
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }

        var form = await portfolios.GetTransactionFormAsync(ClientId, input.FundId, input.TransactionType);
        if (form is null) return NotFound();
        form.Amount = input.Amount;
        form.AcknowledgeRisk = input.AcknowledgeRisk;
        return View(form);
    }

    public async Task<IActionResult> Transactions()
    {
        var portfolio = await portfolios.GetPortfolioAsync(ClientId);
        if (portfolio is null) return NotFound();
        portfolio.RecentTransactions = await portfolios.GetTransactionsAsync(ClientId);
        return View(portfolio);
    }

    [HttpGet]
    public async Task<IActionResult> Goals(int? edit = null)
    {
        var portfolio = await portfolios.GetPortfolioAsync(ClientId);
        if (portfolio is null) return NotFound();
        var goal = portfolio.Goals.FirstOrDefault(g => g.GoalId == edit);
        ViewBag.Form = goal is null
            ? new GoalInput { TargetYear = DateTime.Today.Year + 10 }
            : new GoalInput
            {
                GoalId = goal.GoalId, Name = goal.Name, TargetAmountToday = goal.TargetAmountToday, TargetYear = goal.TargetYear,
                InflationPercent = goal.InflationPercent, MonthlySip = goal.MonthlySip, StepUpPercent = goal.StepUpPercent, EarmarkPercent = goal.EarmarkPercent,
            };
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
        await portfolios.DeleteGoalAsync(ClientId, id);
        TempData["Success"] = "Goal deleted.";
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
}
