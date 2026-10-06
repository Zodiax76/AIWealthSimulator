using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The admin portal (brief §7, §8, §10): dashboard, client search, the client detail page with section-by-section
/// review, and the verification actions. Every action is protected by [Authorize(Roles = "Admin")] on the class, and
/// every rule is enforced in VerificationService; a disabled button only saves a click.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class AdminController(IAdminService admin, IVerificationService verification, IAuthService auth) : Controller
{
    private int AdminId => User.GetUserId();

    public async Task<IActionResult> Index() => View(await admin.GetDashboardAsync());

    /// <summary>Everything that happened across clients: status changes, reviews, assisted edits, notes and exports.</summary>
    public async Task<IActionResult> Activity([FromQuery] ActivityPageViewModel filter) => View(await admin.GetActivityPageAsync(filter));

    /// <summary>Client search. The filters are in the query string, so a search can be bookmarked or shared with a colleague.</summary>
    public async Task<IActionResult> Clients(ClientSearchViewModel search)
    {
        search.Results = await admin.SearchAsync(search.ToCriteria());
        return View(search);
    }

    /// <summary>The client record. On the "onboarding" tab, <paramref name="section"/> shows one section on its own.</summary>
    public async Task<IActionResult> Client(int id, string tab = "overview", string? section = null)
    {
        var model = await admin.GetClientAsync(id, AdminId, tab);
        if (model is null) return NotFound();
        ViewData["Section"] = section is not null && model.Readiness.Sections.Any(s => s.Code == section && s.Applies) ? section : null;
        return View(model);
    }

    public async Task<IActionResult> Document(int clientId, int id)
    {
        var file = await admin.GetDocumentAsync(clientId, id, AdminId);
        return file is null ? NotFound() : File(file.Content, file.ContentType, file.FileName);
    }

    // ---------------- review actions ----------------

    [HttpPost]
    public async Task<IActionResult> StartReview(int id) =>
        Back(id, await verification.StartReviewAsync(id, AdminId), "Review started.", "onboarding");

    [HttpPost]
    public async Task<IActionResult> ReviewSection(int id, string section, string decision, string? remarks) =>
        Back(id, await verification.ReviewSectionAsync(id, section, decision == "verify", remarks, AdminId),
            decision == "verify" ? $"{Sections.Label(section)} verified." : $"{Sections.Label(section)} marked as needing changes.", "onboarding", section);

    [HttpPost]
    public async Task<IActionResult> ReviewDocument(int id, int documentId, string decision, string? remarks) =>
        Back(id, await verification.ReviewDocumentAsync(id, documentId, decision == "accept", remarks, AdminId),
            decision == "accept" ? "Document accepted." : "Document rejected; the client has been asked for a new one.", "onboarding", Sections.Documents);

    [HttpPost]
    public async Task<IActionResult> RequestChanges(int id, string? remarks) =>
        Back(id, await verification.RequestChangesAsync(id, remarks, AdminId), "Sent back to the client with the corrections needed.", "overview");

    [HttpPost]
    public async Task<IActionResult> ResumeReview(int id) =>
        Back(id, await verification.ResumeReviewAsync(id, AdminId), "Review resumed.", "overview");

    [HttpPost]
    public async Task<IActionResult> Verify(int id, string? remarks) =>
        Back(id, await verification.VerifyClientAsync(id, remarks, AdminId), "Client verified. Mark them investment-ready when you're satisfied.", "overview");

    [HttpPost]
    public async Task<IActionResult> MarkReady(int id, string notes) =>
        Back(id, await verification.MarkInvestmentReadyAsync(id, notes, AdminId), "Client is investment-ready. Simulated investing is now open to them.", "overview");

    [HttpPost]
    public async Task<IActionResult> Reject(int id, string reason) =>
        Back(id, await verification.RejectAsync(id, reason, AdminId), "Application rejected.", "overview");

    [HttpPost]
    public async Task<IActionResult> AddNote(int id, string note) =>
        Back(id, await verification.AddNoteAsync(id, note, AdminId), "Note added.", "activity");

    /// <summary>A client forgot their password: a one-time temporary password, shown to this admin once (TempData) and never stored in clear.</summary>
    [HttpPost]
    public async Task<IActionResult> ResetPassword(int id)
    {
        var (result, temporary) = await auth.ResetClientPasswordAsync(id, AdminId);
        if (temporary is not null) TempData["TemporaryPassword"] = temporary;
        return Back(id, result, "Password reset. The client's old password no longer works.", "overview");
    }

    private IActionResult Back(int id, ServiceResult result, string success, string tab, string? anchor = null)
    {
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? success : result.Error;
        // A section review comes back to that section's own tab.
        return tab == "onboarding" && anchor is not null
            ? RedirectToAction(nameof(Client), null, new { id, tab, section = anchor }, anchor)
            : RedirectToAction(nameof(Client), null, new { id, tab }, anchor);
    }
}
