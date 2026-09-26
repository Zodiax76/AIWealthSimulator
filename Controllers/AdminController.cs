using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>Operations back office: find clients and review onboarding applications.</summary>
[Authorize(Roles = Roles.Admin)]
public class AdminController(IClientRepository clients, IOnboardingService onboarding, IPortfolioService portfolios) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(AdminClientSearchViewModel query)
    {
        query.Page = Math.Max(1, query.Page);
        query.PageSize = Math.Clamp(query.PageSize, 1, 100); // same bounds as usp_SearchClients
        (query.Results, query.TotalCount) = await clients.SearchAsync(query);
        return View(query);
    }

    [HttpGet]
    public async Task<IActionResult> Client(int id)
    {
        var application = await onboarding.GetAsync(id);
        if (application is null) return NotFound();
        return View(new AdminClientDetailViewModel
        {
            Onboarding = application,
            Portfolio = await portfolios.GetPortfolioAsync(id),
            Review = new ReviewInput { ClientId = id },
        });
    }

    [HttpPost]
    public async Task<IActionResult> Review([Bind(Prefix = "Review")] ReviewInput input)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Choose approve or reject.";
            return RedirectToAction(nameof(Client), new { id = input.ClientId });
        }
        var result = await onboarding.ReviewAsync(input, User.GetUserId());
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? (input.Decision == "approve" ? "Application approved. KYC is now verified." : "Application rejected. The client can correct and resubmit.")
            : result.Error;
        return RedirectToAction(nameof(Client), new { id = input.ClientId });
    }
}
