using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

[Authorize(Roles = Roles.Admin)]
public class ReportsController(IReportRepository reports) : Controller
{
    public async Task<IActionResult> Index() => View(new ReportsViewModel
    {
        AumByAssetClass = await reports.GetAumByAssetClassAsync(),
        Funnel = await reports.GetOnboardingFunnelAsync(),
        TopFunds = await reports.GetTopFundsAsync(),
    });
}
