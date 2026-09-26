using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AIWealthSimulator.Controllers;

/// <summary>JSON endpoints behind the co-pilot panel. Both need the antiforgery header.</summary>
[Authorize(Roles = Roles.Client)]
[EnableRateLimiting("ai")]
public class AIController(IAIService ai) : Controller
{
    // Generous for 12 turns of 4,000 characters, far below what could run up a large API bill.
    private const int MaxBodyBytes = 64 * 1024;

    [HttpPost]
    public async Task<IActionResult> Insights(CancellationToken ct) =>
        Json(await ai.GetInsightsAsync(User.GetClientId()!.Value, ct));

    [HttpPost, RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Ask([FromBody] AskRequest? request, CancellationToken ct)
    {
        // RequestSizeLimit stops Kestrel reading huge bodies; this also covers hosts that ignore it.
        if (request?.History?.Sum(t => t.Text?.Length ?? 0) > MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "That conversation is too long. Start a new one." });
        if (request is null || !ModelState.IsValid) return BadRequest(new { error = "Ask a question of up to 1,000 characters." });

        return Json(await ai.AskAsync(User.GetClientId()!.Value, request.Question.Trim(), ChatHistory.Sanitize(request.History), ct));
    }
}

public class AskRequest
{
    [Required, StringLength(1000, MinimumLength = 2)]
    public string Question { get; set; } = "";

    [MaxLength(20)]
    public List<ChatTurn>? History { get; set; }
}
