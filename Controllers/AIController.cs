using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.Services.Pipeline;
using AIWealthSimulator.Services.Tutor;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// JSON endpoints behind the AI panels (brief §14). Every request needs the antiforgery header. A client's AI only ever
/// sees that client's data (the id comes from their cookie); an admin summary is read-only and can't approve anything.
/// </summary>
[Authorize]
[EnableRateLimiting("ai")]
public class AIController(IAIService ai) : Controller
{
    // Room for 12 turns of 4,000 characters.
    private const int MaxBodyBytes = 64 * 1024;

    /// <summary>Who is asking, from the sign-in cookie. The AI pipeline's authorization hook checks it against the request.</summary>
    private AiCaller Caller => new(User.GetUserId(), User.IsInRole(Roles.Admin) ? Roles.Admin : Roles.Client, User.GetClientId());

    [HttpPost, Authorize(Roles = Roles.Client)]
    public async Task<IActionResult> Insights(CancellationToken ct) =>
        Json(await ai.GetInsightsAsync(User.GetClientId()!.Value, User.GetUserId(), ct, Caller));

    [HttpPost, Authorize(Roles = Roles.Client), RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Ask([FromBody] AskRequest? request, CancellationToken ct)
    {
        // RequestSizeLimit stops Kestrel reading huge bodies; this also covers hosts that ignore it.
        if (request?.History?.Sum(t => t.Text?.Length ?? 0) > MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "That conversation is too long. Start a new one." });
        if (request is null || !ModelState.IsValid) return BadRequest(new { error = "Ask a question of up to 1,000 characters." });

        return Json(await ai.AskAsync(User.GetClientId()!.Value, User.GetUserId(), request.Question.Trim(), ChatHistory.Sanitize(request.History), ct, Caller));
    }

    /// <summary>The learning assistant: a cited answer from the knowledge base, or an abstention.</summary>
    [HttpPost, Authorize(Roles = Roles.Client), RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Learn([FromBody] AskRequest? request, CancellationToken ct)
    {
        if (request?.History?.Sum(t => t.Text?.Length ?? 0) > MaxBodyBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "That conversation is too long. Start a new one." });
        if (request is null || !ModelState.IsValid) return BadRequest(new { error = "Ask a question of up to 1,000 characters." });

        return Json(await ai.LearnAsync(User.GetClientId()!.Value, User.GetUserId(), request.Question.Trim(), ChatHistory.Sanitize(request.History), ct, Caller,
            request.Mode ?? LearnModes.Ask, request.Level));
    }

    [HttpPost, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> ClientSummary(int id, CancellationToken ct)
    {
        try
        {
            return Json(await ai.SummariseClientAsync(id, User.GetUserId(), ct, Caller));
        }
        catch (InvalidOperationException)
        {
            return NotFound(new { error = "Client not found." });
        }
    }
}

public class AskRequest
{
    [Required, StringLength(1000, MinimumLength = 2)]
    public string Question { get; set; } = "";

    [MaxLength(20)]
    public List<ChatTurn>? History { get; set; }

    /// <summary>The learning assistant's mode (ask, quiz, socratic) and a quiz's Bloom's level; unknown values fall back.</summary>
    [StringLength(12)]
    public string? Mode { get; set; }

    [StringLength(12)]
    public string? Level { get; set; }
}
