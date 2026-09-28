using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// Assist Client (brief §9): an admin fills in or corrects a client's onboarding details on their behalf. It uses the
/// same pages and the same OnboardingService methods as the client, with an admin Editor that must carry a reason, so
/// every change is checked by the same rules and logged field by field. There is no way here to see or set a password,
/// to sign in as the client, or to mark anything verified.
/// </summary>
[Authorize(Roles = Roles.Admin)]
[Route("Admin/Assist/{clientId:int}")]
public class AssistController(IOnboardingService onboarding, OnboardingPageBuilder pages) : Controller
{
    private Editor Admin(AssistInput assist) => Editor.Admin(User.GetUserId(), assist.Reason, assist.RequireClientConfirmation);

    [HttpGet("")]
    public IActionResult Index(int clientId) => RedirectToAction(nameof(Kyc), new { clientId });

    // ---------------- registration details (name and mobile; the email is the login and isn't changed here) ----------------

    [HttpGet("Registration")]
    public async Task<IActionResult> Registration(int clientId)
    {
        var page = await pages.BuildAsync<RegistrationPage>(clientId, 1, true, (pg, p) => { pg.FullName = p.Client.FullName; pg.Mobile = p.Client.Mobile ?? ""; });
        return page is null ? NotFound() : View("~/Views/Onboarding/Registration.cshtml", page);
    }

    [HttpPost("Registration")]
    public async Task<IActionResult> Registration(int clientId, string fullName, string mobile, [Bind(Prefix = "Assist")] AssistInput assist) =>
        await After(clientId, Sections.Registration, await onboarding.SaveRegistrationAsync(clientId, fullName ?? "", mobile ?? "", Admin(assist)), nameof(Registration));

    // ---------------- step 2: KYC ----------------

    [HttpGet("Kyc")]
    public async Task<IActionResult> Kyc(int clientId) => Page(await pages.KycAsync(clientId, true), "Kyc");

    [HttpPost("Kyc")]
    public async Task<IActionResult> Kyc(int clientId, [Bind(Prefix = "Input")] KycInput input, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.KycAsync(clientId, true, input), "Kyc", assist);
        var result = await onboarding.SaveKycAsync(clientId, input, Admin(assist));
        return result.Succeeded ? Saved(clientId, Sections.Kyc) : Page(await pages.KycAsync(clientId, true, input), "Kyc", assist, result);
    }

    // ---------------- step 3 ----------------

    [HttpGet("Personal")]
    public async Task<IActionResult> Personal(int clientId) => Page(await pages.PersonalAsync(clientId, true), "Personal");

    [HttpPost("Personal")]
    public async Task<IActionResult> Personal(int clientId, [Bind(Prefix = "Input")] PersonalInput input, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.PersonalAsync(clientId, true, posted: input), "Personal", assist);
        var result = await onboarding.SavePersonalAsync(clientId, input, Admin(assist));
        return result.Succeeded ? Saved(clientId, Sections.Personal) : Page(await pages.PersonalAsync(clientId, true, posted: input), "Personal", assist, result);
    }

    [HttpPost("SaveHolder")]
    public async Task<IActionResult> SaveHolder(int clientId, [Bind(Prefix = "Holder")] HolderInput holder, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.PersonalAsync(clientId, true, postedHolder: holder), "Personal", assist);
        var result = await onboarding.SaveHolderAsync(clientId, holder, Admin(assist));
        return result.Succeeded
            ? Saved(clientId, holder.HolderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders)
            : Page(await pages.PersonalAsync(clientId, true, postedHolder: holder), "Personal", assist, result);
    }

    [HttpPost("RemoveHolder")]
    public async Task<IActionResult> RemoveHolder(int clientId, string role, [Bind(Prefix = "Assist")] AssistInput assist) =>
        await After(clientId, role == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders, await onboarding.RemoveHolderAsync(clientId, role, Admin(assist)), nameof(Personal));

    [HttpPost("Nri")]
    public async Task<IActionResult> Nri(int clientId, [Bind(Prefix = "Nri")] NriInput nri, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.PersonalAsync(clientId, true, postedNri: nri), "Personal", assist);
        var result = await onboarding.SaveNriAsync(clientId, nri, Admin(assist));
        return result.Succeeded ? Saved(clientId, Sections.Nri) : Page(await pages.PersonalAsync(clientId, true, postedNri: nri), "Personal", assist, result);
    }

    // ---------------- step 4 ----------------

    [HttpGet("Nominees")]
    public async Task<IActionResult> Nominees(int clientId, int? edit) => Page(await pages.NomineesAsync(clientId, true, editId: edit), "Nominees");

    [HttpPost("SaveNominee")]
    public async Task<IActionResult> SaveNominee(int clientId, [Bind(Prefix = "Input")] NomineeInput input, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.NomineesAsync(clientId, true, input), "Nominees", assist);
        var result = await onboarding.SaveNomineeAsync(clientId, input, Admin(assist));
        return result.Succeeded ? Saved(clientId, Sections.Nominees) : Page(await pages.NomineesAsync(clientId, true, input), "Nominees", assist, result);
    }

    [HttpPost("RemoveNominee")]
    public async Task<IActionResult> RemoveNominee(int clientId, int id, [Bind(Prefix = "Assist")] AssistInput assist) =>
        await After(clientId, Sections.Nominees, await onboarding.RemoveNomineeAsync(clientId, id, Admin(assist)), nameof(Nominees));

    [HttpPost("OptOut")]
    public async Task<IActionResult> OptOut(int clientId, [Bind(Prefix = "Assist")] AssistInput assist) =>
        await After(clientId, Sections.Nominees, await onboarding.OptOutOfNominationAsync(clientId, Admin(assist)), nameof(Nominees));

    // ---------------- step 5 ----------------

    [HttpGet("Bank")]
    public async Task<IActionResult> Bank(int clientId) => Page(await pages.BankAsync(clientId, true), "Bank");

    [HttpPost("Bank")]
    public async Task<IActionResult> Bank(int clientId, [Bind(Prefix = "Input")] BankInput input, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (!ModelState.IsValid) return Page(await pages.BankAsync(clientId, true, input), "Bank", assist);
        var result = await onboarding.SaveBankAsync(clientId, input, Admin(assist));
        return result.Succeeded ? Saved(clientId, Sections.Bank) : Page(await pages.BankAsync(clientId, true, input), "Bank", assist, result);
    }

    // ---------------- step 6 ----------------

    [HttpGet("Documents")]
    public async Task<IActionResult> Documents(int clientId) => Page(await pages.DocumentsAsync(clientId, true), "Documents");

    [HttpPost("Upload"), RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> Upload(int clientId, string documentType, IFormFile? file, [Bind(Prefix = "Assist")] AssistInput assist)
    {
        if (file is null || file.Length == 0) return await After(clientId, Sections.Documents, ServiceResult.Fail("Choose a file to upload."), nameof(Documents));
        var bytes = await OnboardingController.ReadAsync(file);
        if (bytes is null) return await After(clientId, Sections.Documents, ServiceResult.Fail("The file is larger than 2 MB."), nameof(Documents));
        return await After(clientId, Sections.Documents, await onboarding.UploadDocumentAsync(clientId, documentType, file.FileName, bytes, Admin(assist)), nameof(Documents));
    }

    // ---------------- helpers ----------------

    private IActionResult Page(OnboardingPage? page, string view, AssistInput? assist = null, ServiceResult? failure = null)
    {
        if (page is null) return NotFound();
        if (assist is not null) page.Assist = assist;
        if (failure is { Error: { } error }) ModelState.AddModelError(string.Empty, error);
        return View($"~/Views/Onboarding/{view}.cshtml", page);
    }

    private IActionResult Saved(int clientId, string section)
    {
        TempData["Success"] = $"{Sections.Label(section)} updated on the client's behalf. The change and your reason are in the audit log, and the section is waiting for review.";
        return RedirectToAction("Client", "Admin", new { id = clientId, tab = "onboarding" }, fragment: section);
    }

    private Task<IActionResult> After(int clientId, string section, ServiceResult result, string backTo)
    {
        if (result.Succeeded) return Task.FromResult(Saved(clientId, section));
        TempData["Error"] = result.Error;
        return Task.FromResult<IActionResult>(RedirectToAction(backTo, new { clientId }));
    }
}
