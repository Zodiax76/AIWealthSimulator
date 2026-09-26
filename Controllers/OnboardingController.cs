using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AIWealthSimulator.Controllers;

/// <summary>The six-step onboarding wizard. A client can revisit earlier steps but not skip ahead.</summary>
[Authorize(Roles = Roles.Client)]
public class OnboardingController(IOnboardingService onboarding) : Controller
{
    private int ClientId => User.GetClientId()!.Value;

    public async Task<IActionResult> Index()
    {
        var vm = await onboarding.GetAsync(ClientId);
        if (vm is null) return NotFound();
        if (vm.Onboarding.Status == OnboardingStatuses.Approved) return RedirectToAction("Dashboard", "Client");
        return RedirectToStep(vm.Onboarding.IsLocked ? OnboardingStep.Review : vm.ActiveStep);
    }

    [HttpGet] public Task<IActionResult> Personal() => ShowAsync(OnboardingStep.PersonalDetails, vm => vm.Personal ?? new PersonalDetailsInput());
    [HttpPost] public Task<IActionResult> Personal([Bind(Prefix = "Input")] PersonalDetailsInput input) => SaveAsync(OnboardingStep.PersonalDetails, input, () => onboarding.SavePersonalAsync(ClientId, input));

    [HttpGet] public Task<IActionResult> Kyc() => ShowAsync(OnboardingStep.Kyc, vm => new KycInput { PAN = vm.Kyc?.PAN ?? "", AadhaarLast4 = vm.Kyc?.AadhaarLast4 ?? "" });
    [HttpPost] public Task<IActionResult> Kyc([Bind(Prefix = "Input")] KycInput input) => SaveAsync(OnboardingStep.Kyc, input, () => onboarding.SaveKycAsync(ClientId, input));

    [HttpGet] public Task<IActionResult> Bank() => ShowAsync(OnboardingStep.Bank, vm => new BankInput
    {
        AccountHolderName = vm.Bank?.AccountHolderName ?? vm.FullName, BankName = vm.Bank?.BankName ?? "", IFSC = vm.Bank?.IFSC ?? "", AccountType = vm.Bank?.AccountType ?? "Savings",
    });
    [HttpPost] public Task<IActionResult> Bank([Bind(Prefix = "Input")] BankInput input) => SaveAsync(OnboardingStep.Bank, input, () => onboarding.SaveBankAsync(ClientId, input));

    [HttpGet] public Task<IActionResult> Nominee() => ShowAsync(OnboardingStep.Nominee, vm => vm.Nominees.FirstOrDefault() is { } n
        ? new NomineeInput { FullName = n.FullName, Relationship = n.Relationship, DateOfBirth = n.DateOfBirth, SharePercent = n.SharePercent }
        : new NomineeInput());
    [HttpPost] public Task<IActionResult> Nominee([Bind(Prefix = "Input")] NomineeInput input) => SaveAsync(OnboardingStep.Nominee, input, () => onboarding.SaveNomineeAsync(ClientId, input));

    [HttpGet] public Task<IActionResult> Risk() => ShowAsync(OnboardingStep.RiskProfile, _ => new RiskQuestionnaireInput());
    [HttpPost] public Task<IActionResult> Risk([Bind(Prefix = "Input")] RiskQuestionnaireInput input) => SaveAsync(OnboardingStep.RiskProfile, input, () => onboarding.SaveRiskAsync(ClientId, input));

    [HttpGet]
    public async Task<IActionResult> Review()
    {
        var vm = await onboarding.GetAsync(ClientId);
        if (vm is null) return NotFound();
        if (vm.Onboarding.CurrentStep < (int)OnboardingStep.Review && !vm.Onboarding.IsLocked) return RedirectToStep(vm.ActiveStep);
        vm.ActiveStep = OnboardingStep.Review;
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Submit()
    {
        var result = await onboarding.SubmitAsync(ClientId);
        if (result.Succeeded) TempData["Success"] = "Application submitted. Operations usually review within one working day.";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Review));
    }

    private async Task<IActionResult> ShowAsync<T>(OnboardingStep step, Func<OnboardingViewModel, T> input)
    {
        var vm = await onboarding.GetAsync(ClientId);
        if (vm is null) return NotFound();
        if ((int)step > vm.Onboarding.CurrentStep) return RedirectToStep(vm.ActiveStep);
        vm.ActiveStep = step;
        return View(StepView(step), new OnboardingStepPage<T>(vm, input(vm)));
    }

    private async Task<IActionResult> SaveAsync<T>(OnboardingStep step, T input, Func<Task<ServiceResult>> save)
    {
        // POSTs get the same no-skipping rule as GETs.
        var current = await onboarding.GetAsync(ClientId);
        if (current is null) return NotFound();
        if ((int)step > current.Onboarding.CurrentStep) return RedirectToStep(current.ActiveStep);

        if (ModelState.IsValid)
        {
            var result = await save();
            if (result.Succeeded) return RedirectToStep(step + 1);
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        var vm = await onboarding.GetAsync(ClientId);
        if (vm is null) return NotFound();
        vm.ActiveStep = step;
        return View(StepView(step), new OnboardingStepPage<T>(vm, input));
    }

    private static string StepView(OnboardingStep step) => step switch
    {
        OnboardingStep.PersonalDetails => nameof(Personal),
        OnboardingStep.Kyc => nameof(Kyc),
        OnboardingStep.Bank => nameof(Bank),
        OnboardingStep.Nominee => nameof(Nominee),
        OnboardingStep.RiskProfile => nameof(Risk),
        _ => nameof(Review),
    };

    private RedirectToActionResult RedirectToStep(OnboardingStep step) => RedirectToAction(StepView(step));
}
