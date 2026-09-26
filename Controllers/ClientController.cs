using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

[Authorize(Roles = Roles.Client)]
public class ClientController(IPortfolioService portfolios, IAIService ai) : Controller
{
    public async Task<IActionResult> Dashboard()
    {
        var clientId = User.GetClientId()!.Value;
        var portfolio = await portfolios.GetPortfolioAsync(clientId);
        if (portfolio is null) return NotFound();

        List<GoalPlanViewModel> plans = [];
        foreach (var goal in portfolio.Goals)
            if (await portfolios.PlanGoalAsync(clientId, goal.GoalId, new WhatIf()) is { } plan) plans.Add(plan);

        ViewBag.Plans = plans;
        ViewBag.AiConfigured = await ai.IsAvailableAsync(HttpContext.RequestAborted);
        return View(portfolio);
    }
}
