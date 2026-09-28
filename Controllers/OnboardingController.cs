using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The client's onboarding wizard, steps 2 to 7 (step 1 is registration). The client id always comes from the sign-in
/// cookie, so a client can only ever see and change their own application. The rules are in OnboardingService.
/// </summary>
[Authorize(Roles = Roles.Client)]
public class OnboardingController(IOnboardingService onboarding, IClientRepository clients, OnboardingPageBuilder pages, TimeProvider clock) : Controller
{
    private int ClientId => User.GetClientId() ?? throw new InvalidOperationException("Signed-in client has no client id.");
    private Editor Me => Editor.Client(User.GetUserId());

    /// <summary>Opens the first step that still needs something, or the review page.</summary>
    public async Task<IActionResult> Index()
    {
        var page = await pages.ReviewAsync(ClientId, false);
        if (page is null) return NotFound();
        if (!page.CanEdit) return RedirectToAction(nameof(Review));
        var first = page.Readiness.Sections.FirstOrDefault(s => s.Applies && !s.IsComplete);
        return first is null ? RedirectToAction(nameof(Review)) : RedirectToAction(OnboardingPage.StepPages.First(p => p.Step == Sections.StepOf(first.Code)).Action);
    }

    // ---------------- step 2: KYC ----------------

    public async Task<IActionResult> Kyc() => View(await pages.KycAsync(ClientId, false));

    [HttpPost]
    public async Task<IActionResult> Kyc([Bind(Prefix = "Input")] KycInput input) =>
        ModelState.IsValid
            ? Done(await onboarding.SaveKycAsync(ClientId, input, Me), nameof(Personal), "KYC details saved.", nameof(Kyc))
            : View(await pages.KycAsync(ClientId, false, input));

    // ---------------- step 3: personal details, joint holders, NRI details, guardian ----------------

    public async Task<IActionResult> Personal() => View(await pages.PersonalAsync(ClientId, false));

    [HttpPost]
    public async Task<IActionResult> Personal([Bind(Prefix = "Input")] PersonalInput input)
    {
        if (!ModelState.IsValid) return View(await pages.PersonalAsync(ClientId, false, posted: input));
        var result = await onboarding.SavePersonalAsync(ClientId, input, Me);
        if (!result.Succeeded) return Fail(result, await pages.PersonalAsync(ClientId, false, posted: input));
        TempData["Success"] = "Personal details saved.";
        // Joint, NRE/NRO and Minor accounts have more to fill in on this page.
        var p = (await clients.GetProfileAsync(ClientId))!;
        var more = new[] { Sections.JointHolders, Sections.Nri, Sections.Guardian }.Any(s => OnboardingRequirements.Applies(s, p.Client.ClientType) && !OnboardingRequirements.IsComplete(p, s, IndiaTime.Today(clock)));
        return RedirectToAction(more ? nameof(Personal) : NextAfterPersonal(p));
    }

    [HttpPost]
    public async Task<IActionResult> SaveHolder([Bind(Prefix = "Holder")] HolderInput holder)
    {
        if (!ModelState.IsValid) return View(nameof(Personal), await pages.PersonalAsync(ClientId, false, postedHolder: holder));
        var result = await onboarding.SaveHolderAsync(ClientId, holder, Me);
        if (!result.Succeeded) return Fail(result, await pages.PersonalAsync(ClientId, false, postedHolder: holder), nameof(Personal));
        TempData["Success"] = $"{OnboardingService.HolderLabel(holder.HolderRole)} saved.";
        return RedirectToAction(nameof(Personal));
    }

    [HttpPost]
    public async Task<IActionResult> RemoveHolder(string role) =>
        Done(await onboarding.RemoveHolderAsync(ClientId, role, Me), nameof(Personal), $"{OnboardingService.HolderLabel(role)} removed.", nameof(Personal));

    [HttpPost]
    public async Task<IActionResult> Nri([Bind(Prefix = "Nri")] NriInput nri)
    {
        if (!ModelState.IsValid) return View(nameof(Personal), await pages.PersonalAsync(ClientId, false, postedNri: nri));
        var result = await onboarding.SaveNriAsync(ClientId, nri, Me);
        if (!result.Succeeded) return Fail(result, await pages.PersonalAsync(ClientId, false, postedNri: nri), nameof(Personal));
        TempData["Success"] = "NRE/NRO details saved.";
        return RedirectToAction(nameof(Personal));
    }

    // ---------------- step 4: nominees ----------------

    public async Task<IActionResult> Nominees(int? edit) => View(await pages.NomineesAsync(ClientId, false, editId: edit));

    [HttpPost]
    public async Task<IActionResult> SaveNominee([Bind(Prefix = "Input")] NomineeInput input)
    {
        if (!ModelState.IsValid) return View(nameof(Nominees), await pages.NomineesAsync(ClientId, false, input));
        var result = await onboarding.SaveNomineeAsync(ClientId, input, Me);
        if (!result.Succeeded) return Fail(result, await pages.NomineesAsync(ClientId, false, input), nameof(Nominees));
        TempData["Success"] = "Nominee saved.";
        return RedirectToAction(nameof(Nominees));
    }

    [HttpPost]
    public async Task<IActionResult> RemoveNominee(int id) =>
        Done(await onboarding.RemoveNomineeAsync(ClientId, id, Me), nameof(Nominees), "Nominee removed.", nameof(Nominees));

    [HttpPost]
    public async Task<IActionResult> OptOut() =>
        Done(await onboarding.OptOutOfNominationAsync(ClientId, Me), nameof(Bank), "Your choice not to add a nominee is recorded.", nameof(Nominees));

    // ---------------- step 5: bank ----------------

    public async Task<IActionResult> Bank() => View(await pages.BankAsync(ClientId, false));

    [HttpPost]
    public async Task<IActionResult> Bank([Bind(Prefix = "Input")] BankInput input) =>
        ModelState.IsValid
            ? Done(await onboarding.SaveBankAsync(ClientId, input, Me), nameof(Documents), "Bank details saved. Only the last 4 digits of the account number are kept.", nameof(Bank))
            : View(await pages.BankAsync(ClientId, false, input));

    // ---------------- step 6: documents ----------------

    public async Task<IActionResult> Documents() => View(await pages.DocumentsAsync(ClientId, false));

    [HttpPost, RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> Upload(string documentType, IFormFile? file)
    {
        if (file is null || file.Length == 0) return Done(ServiceResult.Fail("Choose a file to upload."), nameof(Documents), "", nameof(Documents));
        var bytes = await ReadAsync(file);
        if (bytes is null) return Done(ServiceResult.Fail("The file is larger than 2 MB."), nameof(Documents), "", nameof(Documents));
        return Done(await onboarding.UploadDocumentAsync(ClientId, documentType, file.FileName, bytes, Me), nameof(Documents), $"{DocumentTypes.Label(documentType)} uploaded.", nameof(Documents));
    }

    /// <summary>A client can download only their own documents: the query includes their client id.</summary>
    public async Task<IActionResult> Document(int id)
    {
        var file = await clients.GetDocumentFileAsync(ClientId, id);
        return file is null ? NotFound() : File(file.Content, file.ContentType, file.FileName);
    }

    // ---------------- step 7: review and submit ----------------

    public async Task<IActionResult> Review() => View(await pages.ReviewAsync(ClientId, false));

    [HttpPost]
    public async Task<IActionResult> Submit()
    {
        var result = await onboarding.SubmitAsync(ClientId, User.GetUserId());
        if (!result.Succeeded) { TempData["Error"] = result.Error; return RedirectToAction(nameof(Review)); }
        TempData["Success"] = "Submitted for verification. Operations will review each section; you'll see progress on your dashboard.";
        return RedirectToAction("Dashboard", "Client");
    }

    /// <summary>The client confirms or disputes a change operations made on their behalf (brief §9).</summary>
    [HttpPost]
    public async Task<IActionResult> Respond(Guid batchId, bool confirmed, string? comment)
    {
        var result = await onboarding.RespondToAssistanceAsync(ClientId, batchId, confirmed, comment, User.GetUserId());
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? confirmed ? "Thank you. Operations can now verify that section." : "Your comment has been sent to operations."
            : result.Error;
        return RedirectToAction("Dashboard", "Client");
    }

    // ---------------- helpers ----------------

    private IActionResult Done(ServiceResult result, string nextAction, string success, string sameAction)
    {
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? success : result.Error;
        return RedirectToAction(result.Succeeded ? nextAction : sameAction);
    }

    private IActionResult Fail(ServiceResult result, OnboardingPage? page, string? view = null)
    {
        ModelState.AddModelError(string.Empty, result.Error!);
        return view is null ? View(page) : View(view, page);
    }

    private static string NextAfterPersonal(ClientProfile p) => p.Client.ClientType == ClientTypes.Minor ? nameof(Bank) : nameof(Nominees);

    /// <summary>Reads an upload into memory, refusing anything over the 2 MB limit without reading all of it.</summary>
    public static async Task<byte[]?> ReadAsync(IFormFile file)
    {
        if (file.Length > DocumentValidator.MaxBytes) return null;
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer);
        return buffer.Length > DocumentValidator.MaxBytes ? null : buffer.ToArray();
    }
}
