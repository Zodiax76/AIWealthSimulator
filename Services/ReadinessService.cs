using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

public interface IReadinessService
{
    ReadinessResult Evaluate(ReadinessInput input);
}

public record ReadinessInput(
    ClientPersonalDetails? Personal,
    ClientKYC? Kyc,
    BankDetails? Bank,
    IReadOnlyList<Nominee> Nominees,
    string? RiskProfile,
    string OnboardingStatus);

public class ReadinessResult
{
    public int Score { get; init; }
    public bool IsReadyToInvest { get; init; }
    public string? NextAction { get; init; }
    public List<ReadinessItem> Items { get; init; } = [];
}

public record ReadinessItem(string Name, bool Done, int Weight, string Hint);

/// <summary>
/// Scores how complete a client's account is and decides whether they may transact.
/// Investing needs verified KYC, a bank account, a risk profile and operations approval.
/// </summary>
public sealed class ReadinessService : IReadinessService
{
    private const int KycWeight = 30;

    public ReadinessResult Evaluate(ReadinessInput input)
    {
        var kycVerified = input.Kyc?.KycStatus == KycStatuses.Verified;
        var kycHint = input.Kyc?.KycStatus switch
        {
            KycStatuses.Submitted => "Waiting for operations to verify your KYC.",
            KycStatuses.Rejected => "Your KYC was rejected. Correct your PAN details and resubmit.",
            _ => "Complete your KYC with your PAN.",
        };
        var nomineeDone = input.Nominees.Count > 0 && input.Nominees.Sum(n => n.SharePercent) == 100m;

        List<ReadinessItem> items =
        [
            new("Personal details", input.Personal is not null, 20, "Add your personal details."),
            new("KYC verified", kycVerified, KycWeight, kycHint),
            new("Bank account", input.Bank is not null, 20, "Link a bank account for payments and payouts."),
            new("Nominee", nomineeDone, 10, "Add a nominee. Shares must add up to 100%."),
            new("Risk profile", !string.IsNullOrEmpty(input.RiskProfile), 20, "Answer the risk questionnaire."),
        ];

        var score = items.Where(i => i.Done).Sum(i => i.Weight);
        if (!kycVerified && input.Kyc?.KycStatus == KycStatuses.Submitted)
            score += KycWeight / 2;

        var approved = input.OnboardingStatus == OnboardingStatuses.Approved;
        var ready = approved && kycVerified && input.Bank is not null && !string.IsNullOrEmpty(input.RiskProfile);

        var nextAction = items.FirstOrDefault(i => !i.Done)?.Hint ?? input.OnboardingStatus switch
        {
            OnboardingStatuses.Approved => null,
            OnboardingStatuses.Submitted => "Waiting for operations to approve your account.",
            _ => "Submit your application for review.",
        };

        return new ReadinessResult { Score = score, IsReadyToInvest = ready, NextAction = nextAction, Items = items };
    }
}
