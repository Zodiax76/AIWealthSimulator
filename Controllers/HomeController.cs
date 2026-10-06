using System.Diagnostics;
using AIWealthSimulator.Models;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>The public landing page (with the two sign-in options), the assumptions page and the error page.</summary>
public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole(Roles.Admin)) return RedirectToAction("Index", "Admin");
        if (User.IsInRole(Roles.Client)) return RedirectToAction("Dashboard", "Client");
        return View();
    }

    public IActionResult Privacy() => View();

    /// <summary>The design system: every colour, type style and component on one page, in light and dark.</summary>
    public IActionResult Design() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });

    /// <summary>The page shown for a 404, 403 or other error status (UseStatusCodePagesWithReExecute), instead of a blank one.</summary>
    [Route("/Home/Status/{code:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int code)
    {
        if (code is >= 400 and <= 599 && Response.StatusCode == StatusCodes.Status200OK) Response.StatusCode = code;
        return View(code);
    }
}
