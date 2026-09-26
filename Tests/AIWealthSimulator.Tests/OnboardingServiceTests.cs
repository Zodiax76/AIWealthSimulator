using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

public class OnboardingServiceTests
{
    private readonly InMemoryDb _db = new();
    private OnboardingService Sut() => new(_db, _db, new ReadinessService(), FixedClock.Demo);

    private static PersonalDetailsInput Personal(DateTime dob) => new()
    {
        FirstName = " Priya ", LastName = "Sharma", DateOfBirth = dob, Gender = "Female", AddressLine = "12 Lake View",
        City = "Pune", State = "Maharashtra", Pincode = "411045", Occupation = "Salaried", AnnualIncomeBand = "15-25 Lakh",
    };

    private static KycInput Kyc(string pan = "akpps4821l") => new() { PAN = pan, AadhaarLast4 = "4821", Consent = true };

    private static BankInput Bank() => new()
    {
        AccountHolderName = "Priya Sharma", BankName = "Demo Bank", AccountNumber = "123456786604", ConfirmAccountNumber = "123456786604",
        IFSC = "demo0001234", AccountType = "Savings",
    };

    private static NomineeInput Nominee(decimal share = 100) => new() { FullName = "Meera Sharma", Relationship = "Mother", DateOfBirth = new DateTime(1962, 7, 2), SharePercent = share };

    private static RiskQuestionnaireInput Risk(int each) => new() { Q1 = each, Q2 = each, Q3 = each, Q4 = each, Q5 = each };

    [Fact]
    public async Task Applicants_under_18_are_turned_away()
    {
        var c = _db.AddClient();

        var result = await Sut().SavePersonalAsync(c.ClientId, Personal(new DateTime(2009, 1, 1)));

        Assert.False(result.Succeeded);
        Assert.Equal("You must be at least 18 years old to invest.", result.Error);
    }

    [Fact]
    public async Task Saving_personal_details_trims_input_and_moves_on_to_KYC()
    {
        var c = _db.AddClient();

        var result = await Sut().SavePersonalAsync(c.ClientId, Personal(new DateTime(1989, 3, 14)));

        Assert.True(result.Succeeded);
        Assert.Equal("Priya", _db.Personal[c.ClientId].FirstName);
        Assert.Equal((int)OnboardingStep.Kyc, _db.Onboardings[c.ClientId].CurrentStep);
    }

    [Fact]
    public async Task PAN_is_stored_in_upper_case()
    {
        var c = _db.AddClient();

        await Sut().SaveKycAsync(c.ClientId, Kyc());

        Assert.Equal("AKPPS4821L", _db.Kyc[c.ClientId].PAN);
    }

    [Fact]
    public async Task Only_individual_PANs_are_accepted()
    {
        var c = _db.AddClient();

        var result = await Sut().SaveKycAsync(c.ClientId, Kyc("AKPCS4821L"));

        Assert.False(result.Succeeded);
        Assert.Equal("Use an individual PAN. Its fourth character is P.", result.Error);
    }

    [Fact]
    public async Task A_PAN_already_used_by_another_client_is_reported()
    {
        var first = _db.AddClient();
        var second = _db.AddClient("Rahul");
        await Sut().SaveKycAsync(first.ClientId, Kyc());

        var result = await Sut().SaveKycAsync(second.ClientId, Kyc());

        Assert.False(result.Succeeded);
        Assert.Equal("This PAN is already registered with another account.", result.Error);
    }

    [Fact]
    public async Task Only_the_last_four_account_digits_are_kept()
    {
        var c = _db.AddClient();

        await Sut().SaveBankAsync(c.ClientId, Bank());

        var bank = _db.Banks.Single();
        Assert.Equal("6604", bank.AccountNumberLast4);
        Assert.Equal("DEMO0001234", bank.IFSC);
    }

    [Fact]
    public async Task A_single_nominee_must_receive_the_full_share()
    {
        var c = _db.AddClient();

        var result = await Sut().SaveNomineeAsync(c.ClientId, Nominee(60));

        Assert.False(result.Succeeded);
        Assert.Equal("A single nominee must receive 100% of the holdings.", result.Error);
    }

    [Fact]
    public async Task The_questionnaire_score_sets_the_risk_profile()
    {
        var c = _db.AddClient();

        await Sut().SaveRiskAsync(c.ClientId, Risk(3));

        Assert.Equal(RiskProfiles.Growth, _db.Clients.Single().RiskProfile);
        Assert.Equal(15, _db.Clients.Single().RiskScore);
    }

    [Fact]
    public async Task Submitting_with_steps_missing_names_them()
    {
        var c = _db.AddClient();
        await Sut().SavePersonalAsync(c.ClientId, Personal(new DateTime(1989, 3, 14)));
        await Sut().SaveKycAsync(c.ClientId, Kyc());

        var result = await Sut().SubmitAsync(c.ClientId);

        Assert.False(result.Succeeded);
        Assert.Equal("Complete these steps first: Bank account, Nominee, Risk profile.", result.Error);
    }

    [Fact]
    public async Task A_complete_application_can_be_submitted_and_is_then_locked()
    {
        var c = _db.AddClient();
        var sut = Sut();
        await sut.SavePersonalAsync(c.ClientId, Personal(new DateTime(1989, 3, 14)));
        await sut.SaveKycAsync(c.ClientId, Kyc());
        await sut.SaveBankAsync(c.ClientId, Bank());
        await sut.SaveNomineeAsync(c.ClientId, Nominee());
        await sut.SaveRiskAsync(c.ClientId, Risk(3));

        var submitted = await sut.SubmitAsync(c.ClientId);
        var editAfter = await sut.SaveBankAsync(c.ClientId, Bank());

        Assert.True(submitted.Succeeded);
        Assert.Equal(OnboardingStatuses.Submitted, _db.Onboardings[c.ClientId].Status);
        Assert.False(editAfter.Succeeded);
        Assert.Equal("Your application is under review and can't be changed.", editAfter.Error);
    }

    [Fact]
    public async Task Rejecting_an_application_needs_a_reason()
    {
        var c = _db.AddReadyClient();
        _db.Onboardings[c.ClientId].Status = OnboardingStatuses.Submitted;

        var result = await Sut().ReviewAsync(new ReviewInput { ClientId = c.ClientId, Decision = "reject" }, reviewerUserId: 99);

        Assert.False(result.Succeeded);
        Assert.Equal("Give the client a reason for the rejection.", result.Error);
    }

    [Fact]
    public async Task Only_submitted_applications_can_be_reviewed()
    {
        var c = _db.AddClient();

        var result = await Sut().ReviewAsync(new ReviewInput { ClientId = c.ClientId, Decision = "approve" }, reviewerUserId: 99);

        Assert.False(result.Succeeded);
        Assert.Equal("Only submitted applications can be reviewed.", result.Error);
    }

    [Fact]
    public async Task Approval_verifies_KYC_and_makes_the_client_ready_to_invest()
    {
        var c = _db.AddReadyClient();
        _db.Onboardings[c.ClientId].Status = OnboardingStatuses.Submitted;
        _db.Kyc[c.ClientId].KycStatus = KycStatuses.Submitted;

        await Sut().ReviewAsync(new ReviewInput { ClientId = c.ClientId, Decision = "approve" }, reviewerUserId: 99);
        var vm = await Sut().GetAsync(c.ClientId);

        Assert.True(vm!.Readiness.IsReadyToInvest);
    }

    [Fact]
    public async Task The_wizard_opens_on_the_clients_current_step()
    {
        var c = _db.AddClient(step: 3);

        var vm = await Sut().GetAsync(c.ClientId);

        Assert.Equal(OnboardingStep.Bank, vm!.ActiveStep);
    }

    [Fact]
    public async Task Getting_an_unknown_client_returns_null()
    {
        Assert.Null(await Sut().GetAsync(404));
    }
}
