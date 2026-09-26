using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class ReadinessServiceTests
{
    private readonly ReadinessService _sut = new();

    private static readonly ClientPersonalDetails Personal = new() { ClientId = 1, FirstName = "Priya", LastName = "Sharma" };
    private static readonly BankDetails Bank = new() { ClientId = 1, IFSC = "DEMO0001234", AccountNumberLast4 = "6604" };
    private static ClientKYC Kyc(string status) => new() { ClientId = 1, PAN = "AKPPS4821L", KycStatus = status };
    private static Nominee Nominee(decimal share) => new() { ClientId = 1, FullName = "Meera", SharePercent = share };

    [Fact]
    public void A_new_client_scores_zero_and_is_asked_for_personal_details_first()
    {
        var result = _sut.Evaluate(new ReadinessInput(null, null, null, [], null, OnboardingStatuses.InProgress));

        Assert.Equal(0, result.Score);
        Assert.False(result.IsReadyToInvest);
        Assert.Equal("Add your personal details.", result.NextAction);
    }

    [Fact]
    public void A_fully_onboarded_and_approved_client_is_ready_with_full_score()
    {
        var result = _sut.Evaluate(new ReadinessInput(Personal, Kyc(KycStatuses.Verified), Bank, [Nominee(100)], "Balanced", OnboardingStatuses.Approved));

        Assert.Equal(100, result.Score);
        Assert.True(result.IsReadyToInvest);
        Assert.Null(result.NextAction);
    }

    [Fact]
    public void Submitted_but_unverified_KYC_earns_half_the_KYC_weight_and_blocks_investing()
    {
        var result = _sut.Evaluate(new ReadinessInput(Personal, Kyc(KycStatuses.Submitted), Bank, [Nominee(100)], "Balanced", OnboardingStatuses.Submitted));

        Assert.Equal(85, result.Score);
        Assert.False(result.IsReadyToInvest);
        Assert.Equal("Waiting for operations to verify your KYC.", result.NextAction);
    }

    [Fact]
    public void Nominee_shares_must_add_up_to_100_percent()
    {
        var result = _sut.Evaluate(new ReadinessInput(Personal, Kyc(KycStatuses.Verified), Bank, [Nominee(60)], "Balanced", OnboardingStatuses.InProgress));

        Assert.False(result.Items.Single(i => i.Name == "Nominee").Done);
        Assert.Equal(90, result.Score);
    }

    [Fact]
    public void Complete_details_that_are_not_yet_submitted_prompt_the_client_to_submit()
    {
        var result = _sut.Evaluate(new ReadinessInput(Personal, Kyc(KycStatuses.Verified), Bank, [Nominee(100)], "Balanced", OnboardingStatuses.InProgress));

        Assert.False(result.IsReadyToInvest);
        Assert.Equal("Submit your application for review.", result.NextAction);
    }

    [Fact]
    public void Item_weights_add_up_to_100()
    {
        var result = _sut.Evaluate(new ReadinessInput(null, null, null, [], null, OnboardingStatuses.InProgress));

        Assert.Equal(100, result.Items.Sum(i => i.Weight));
    }
}
