using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The client dashboard (brief §6): onboarding status, steps done and pending, verification, corrections asked for,
/// the next action, whether investing is available and, once it is, the portfolio.
/// </summary>
[Authorize(Roles = Roles.Client)]
public class ClientController(IClientRepository clients, IOnboardingRepository onboarding, IPortfolioService portfolios, IAIService ai, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var clientId = User.GetClientId()!.Value;
        var profile = await clients.GetProfileAsync(clientId, ct);
        if (profile is null) return NotFound();
        var today = IndiaTime.Today(clock);
        var readiness = ReadinessService.Evaluate(profile, today);
        var investing = readiness.IsReadyToInvest || profile.Onboarding.InvestmentReadyAt is not null;
        var insights = investing ? await portfolios.GetInsightsAsync(clientId) : null;
        var hour = clock.GetUtcNow().UtcDateTime.Add(IndiaTime.Offset).Hour;
        return View(new ClientDashboardViewModel
        {
            Greeting = hour < 12 ? "Good morning" : hour < 17 ? "Good afternoon" : "Good evening",
            Performance = insights?.Performance ?? PortfolioPerformance.Empty,
            Health = insights?.Health,
            Profile = profile,
            Readiness = readiness,
            Steps = OnboardingRequirements.Steps(profile, today),
            History = (await onboarding.GetHistoryAsync(clientId, ct)).Take(8).ToList(),
            PendingConfirmations = OnboardingPageBuilder.PendingConfirmations(await onboarding.GetAssistanceAsync(clientId, ct)),
            Portfolio = insights?.Portfolio,
            AiAvailable = await ai.IsAvailableAsync(ct),
        });
    }
}
