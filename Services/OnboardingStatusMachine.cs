using AIWealthSimulator.Models;
using static AIWealthSimulator.Models.OnboardingStatuses;

namespace AIWealthSimulator.Services;

/// <summary>
/// The allowed onboarding status moves (docs/DESIGN.md §5). Any move not listed here is refused, whoever asks.
/// </summary>
public static class OnboardingStatusMachine
{
    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        [NotStarted] = [InProgress, Rejected],
        [InProgress] = [SubmittedForVerification, Rejected],
        [SubmittedForVerification] = [VerificationInProgress, ChangesRequested, Rejected],
        [VerificationInProgress] = [ChangesRequested, Verified, Rejected],
        [ChangesRequested] = [SubmittedForVerification, VerificationInProgress, Rejected],
        [Verified] = [InvestmentReady, VerificationInProgress, Rejected],
        [InvestmentReady] = [VerificationInProgress],
        [Rejected] = [],
    };

    public static bool CanMove(string from, string to) => Allowed.TryGetValue(from, out var next) && next.Contains(to);

    public static IReadOnlyList<string> NextStatuses(string from) => Allowed.TryGetValue(from, out var next) ? next : [];

    /// <summary>The whole table, for the documentation page and the tests.</summary>
    public static IReadOnlyDictionary<string, string[]> Table => Allowed;

    public static void EnsureCanMove(string from, string to)
    {
        if (!CanMove(from, to))
            throw new BusinessRuleException($"An application that is '{Label(from)}' can't be moved to '{Label(to)}'.");
    }
}
