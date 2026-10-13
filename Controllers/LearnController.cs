using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The learning assistant: questions about investing and the simulator, answered only from the knowledge base with
/// checked citations (POST /AI/Learn does the work). Open to every client, whether or not they can invest yet.
/// </summary>
[Authorize(Roles = Roles.Client)]
public class LearnController(IAIService ai) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewData["Live"] = await ai.IsAvailableAsync(ct);
        return View();
    }
}
