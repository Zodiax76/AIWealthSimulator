using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

public interface IOnboardingService
{
    Task<OnboardingViewModel?> GetAsync(int clientId);
    Task<ServiceResult> SavePersonalAsync(int clientId, PersonalDetailsInput input);
    Task<ServiceResult> SaveKycAsync(int clientId, KycInput input);
    Task<ServiceResult> SaveBankAsync(int clientId, BankInput input);
    Task<ServiceResult> SaveNomineeAsync(int clientId, NomineeInput input);
    Task<ServiceResult> SaveRiskAsync(int clientId, RiskQuestionnaireInput input);
    Task<ServiceResult> SubmitAsync(int clientId);
    Task<ServiceResult> ReviewAsync(ReviewInput input, int reviewerUserId);
}

/// <summary>
/// The six-step KYC onboarding wizard and the operations review that ends it.
/// Every save moves the wizard forward; nothing can change once an application is under review.
/// </summary>
public sealed class OnboardingService(IOnboardingRepository onboarding, IClientRepository clients, IReadinessService readiness, TimeProvider clock)
    : IOnboardingService
{
    // India has one time zone and no daylight saving, so a fixed +05:30 offset is exact.
    private static readonly TimeSpan Ist = TimeSpan.FromMinutes(330);
    private DateTime Today => clock.GetUtcNow().ToOffset(Ist).Date;

    public async Task<OnboardingViewModel?> GetAsync(int clientId)
    {
        var client = await clients.GetByIdAsync(clientId);
        if (client is null) return null;

        var state = await onboarding.GetAsync(clientId) ?? new Onboarding { ClientId = clientId };
        var personal = await onboarding.GetPersonalDetailsAsync(clientId);
        var kyc = await onboarding.GetKycAsync(clientId);
        var bank = await onboarding.GetPrimaryBankAsync(clientId);
        var nominees = await onboarding.GetNomineesAsync(clientId);

        return new OnboardingViewModel
        {
            ClientId = clientId,
            ClientCode = client.ClientCode,
            FullName = client.FullName,
            Email = client.Email,
            Mobile = client.Mobile,
            Onboarding = state,
            ActiveStep = (OnboardingStep)Math.Clamp(state.CurrentStep, 1, 6),
            Personal = personal is null ? null : ToInput(personal),
            Kyc = kyc,
            Bank = bank,
            Nominees = nominees,
            RiskProfile = client.RiskProfile,
            RiskScore = client.RiskScore,
            Readiness = readiness.Evaluate(new ReadinessInput(personal, kyc, bank, nominees, client.RiskProfile, state.Status)),
        };
    }

    public async Task<ServiceResult> SavePersonalAsync(int clientId, PersonalDetailsInput input)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        var dob = input.DateOfBirth!.Value.Date;
        if (dob.AddYears(18) > Today) return ServiceResult.Fail("You must be at least 18 years old to invest.");
        if (dob.AddYears(110) < Today) return ServiceResult.Fail("Check the date of birth.");

        await onboarding.SavePersonalDetailsAsync(new ClientPersonalDetails
        {
            ClientId = clientId,
            FirstName = input.FirstName.Trim(),
            LastName = input.LastName.Trim(),
            DateOfBirth = dob,
            Gender = input.Gender,
            AddressLine = input.AddressLine.Trim(),
            City = input.City.Trim(),
            State = input.State.Trim(),
            Pincode = input.Pincode.Trim(),
            Occupation = input.Occupation,
            AnnualIncomeBand = input.AnnualIncomeBand,
        });
        await onboarding.AdvanceStepAsync(clientId, OnboardingStep.Kyc);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveKycAsync(int clientId, KycInput input)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        var pan = input.PAN.Trim().ToUpperInvariant();
        // The fourth PAN character is the holder type; P is an individual.
        if (pan.Length != 10 || pan[3] != 'P') return ServiceResult.Fail("Use an individual PAN. Its fourth character is P.");

        try
        {
            await onboarding.SaveKycAsync(new ClientKYC { ClientId = clientId, PAN = pan, AadhaarLast4 = input.AadhaarLast4.Trim() });
        }
        catch (DuplicateValueException ex)
        {
            return ServiceResult.Fail(ex.Message);
        }
        await onboarding.AdvanceStepAsync(clientId, OnboardingStep.Bank);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveBankAsync(int clientId, BankInput input)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        var accountNumber = input.AccountNumber.Trim();
        await onboarding.SavePrimaryBankAsync(new BankDetails
        {
            ClientId = clientId,
            AccountHolderName = input.AccountHolderName.Trim(),
            BankName = input.BankName.Trim(),
            AccountNumberLast4 = accountNumber[^4..],
            IFSC = input.IFSC.Trim().ToUpperInvariant(),
            AccountType = input.AccountType,
        });
        await onboarding.AdvanceStepAsync(clientId, OnboardingStep.Nominee);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveNomineeAsync(int clientId, NomineeInput input)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        if (input.SharePercent != 100) return ServiceResult.Fail("A single nominee must receive 100% of the holdings.");
        if (input.DateOfBirth!.Value.Date > Today) return ServiceResult.Fail("The nominee's date of birth can't be in the future.");

        await onboarding.ReplaceNomineesAsync(clientId,
        [
            new Nominee { ClientId = clientId, FullName = input.FullName.Trim(), Relationship = input.Relationship, DateOfBirth = input.DateOfBirth.Value.Date, SharePercent = 100 },
        ]);
        await onboarding.AdvanceStepAsync(clientId, OnboardingStep.RiskProfile);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SaveRiskAsync(int clientId, RiskQuestionnaireInput input)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        string profile;
        try
        {
            profile = RiskProfiler.FromScore(input.Score);
        }
        catch (ArgumentOutOfRangeException)
        {
            return ServiceResult.Fail("Answer every question.");
        }
        await clients.UpdateRiskProfileAsync(clientId, profile, input.Score);
        await onboarding.AdvanceStepAsync(clientId, OnboardingStep.Review);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> SubmitAsync(int clientId)
    {
        if (await EnsureEditableAsync(clientId) is { } blocked) return blocked;

        var vm = (await GetAsync(clientId))!;
        var kycSubmitted = vm.Kyc?.KycStatus is KycStatuses.Submitted or KycStatuses.Verified;
        var missing = vm.Readiness.Items
            .Where(i => !i.Done && !(i.Name == "KYC verified" && kycSubmitted))
            .Select(i => i.Name == "KYC verified" ? "KYC" : i.Name)
            .ToList();
        if (missing.Count > 0) return ServiceResult.Fail($"Complete these steps first: {string.Join(", ", missing)}.");

        await onboarding.SubmitAsync(clientId);
        return ServiceResult.Ok;
    }

    public async Task<ServiceResult> ReviewAsync(ReviewInput input, int reviewerUserId)
    {
        var state = await onboarding.GetAsync(input.ClientId);
        if (state?.Status != OnboardingStatuses.Submitted) return ServiceResult.Fail("Only submitted applications can be reviewed.");

        var approve = input.Decision == "approve";
        if (!approve && string.IsNullOrWhiteSpace(input.Remarks)) return ServiceResult.Fail("Give the client a reason for the rejection.");

        return await onboarding.ReviewAsync(input.ClientId, approve, input.Remarks?.Trim(), reviewerUserId)
            ? ServiceResult.Ok
            : ServiceResult.Fail("Someone else has already reviewed this application.");
    }

    private async Task<ServiceResult?> EnsureEditableAsync(int clientId)
    {
        var state = await onboarding.GetAsync(clientId);
        if (state is null) return ServiceResult.Fail("Client not found.");
        return state.IsLocked ? ServiceResult.Fail("Your application is under review and can't be changed.") : null;
    }

    private static PersonalDetailsInput ToInput(ClientPersonalDetails d) => new()
    {
        FirstName = d.FirstName, LastName = d.LastName, DateOfBirth = d.DateOfBirth, Gender = d.Gender, AddressLine = d.AddressLine,
        City = d.City, State = d.State, Pincode = d.Pincode, Occupation = d.Occupation, AnnualIncomeBand = d.AnnualIncomeBand,
    };
}
