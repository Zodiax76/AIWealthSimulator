using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace AIWealthSimulator.ViewComponents;

/// <summary>
/// The "Ask AI" drawer on every client page: the AI assistant (_Copilot) for a client whose account is investment-ready.
/// Nothing for anyone else, so the assistant never answers for an account that can't invest yet.
/// </summary>
public class AiDrawerViewComponent(IClientRepository clients, IInvestmentRepository investments, IAIService ai, IMemoryCache cache) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var clientId = UserClaimsPrincipal.IsInRole(Roles.Client) ? UserClaimsPrincipal.GetClientId() : null;
        if (clientId is not { } id) return Content("");
        var profile = await clients.GetProfileAsync(id);
        if (profile is null || profile.Onboarding.InvestmentReadyAt is null && profile.Onboarding.Status != OnboardingStatuses.InvestmentReady)
            return Content("");

        // Asking the local AI whether it's running can take up to 3 seconds; ask at most every 30 seconds.
        var live = await cache.GetOrCreateAsync("ai-available", e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
            return ai.IsAvailableAsync(HttpContext.RequestAborted);
        });
        var goals = await investments.GetGoalsAsync(id);
        return View(new CopilotViewModel(live, goals.Select(g => g.Name).ToList()));
    }
}
