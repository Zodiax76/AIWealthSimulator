using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>
/// The server-side readiness check (docs/DESIGN.md §8). It is worked out from the saved data every time, never taken
/// from the browser, and the same checklist is shown to the admin, so they see exactly what is still missing.
/// </summary>
public static class ReadinessService
{
    public static ReadinessResult Evaluate(ClientProfile p, DateTime today)
    {
        var type = p.Client.ClientType;
        var sections = OnboardingRequirements.Evaluate(p, today);
        var applicable = sections.Where(s => s.Applies).ToList();
        SectionState S(string code) => sections.First(s => s.Code == code);

        ReadinessCheck FromSection(string code, string label, string? notNeeded = null)
        {
            var s = S(code);
            if (!s.Applies) return new ReadinessCheck(code, label, true, notNeeded ?? "Not needed for this client type.");
            return new ReadinessCheck(code, label, s.IsComplete, s.IsComplete ? "Complete." : "Missing: " + string.Join("; ", s.MissingItems) + ".");
        }

        // 4. The type-specific part: joint holders, NRI details or guardian, whichever applies.
        var typeSections = new[] { Sections.JointHolders, Sections.Nri, Sections.Guardian }.Select(S).Where(s => s.Applies).ToList();
        var typeCheck = type is null
            ? new ReadinessCheck("TypeSpecific", "Client-type details", false, "The client type hasn't been chosen yet.")
            : typeSections.Count == 0
                ? new ReadinessCheck("TypeSpecific", "Client-type details", true, $"Nothing extra is needed for {ClientTypes.Label(type)} clients.")
                : new ReadinessCheck("TypeSpecific", $"{string.Join(", ", typeSections.Select(s => s.Label))}", typeSections.All(s => s.IsComplete),
                    typeSections.All(s => s.IsComplete) ? "Complete." : "Missing: " + string.Join("; ", typeSections.SelectMany(s => s.MissingItems)) + ".");

        // 7. Every mandatory document uploaded and accepted.
        var required = OnboardingRequirements.RequiredDocuments(type);
        var notAccepted = required.Where(d => p.Document(d)?.ReviewStatus != DocumentReviewStatuses.Accepted).Select(DocumentTypes.Label).ToList();
        var documents = new ReadinessCheck(Sections.Documents, "Mandatory documents uploaded and accepted", type is not null && notAccepted.Count == 0,
            type is null ? "The client type decides which documents are needed." : notAccepted.Count == 0 ? "All accepted." : "Not yet accepted: " + string.Join(", ", notAccepted) + ".");

        // 8. No open corrections: nothing sent back for changes, and no assisted edit waiting for the client to confirm.
        var needingChanges = applicable.Where(s => s.Review.ReviewStatus == ReviewStatuses.ChangesRequired).Select(s => s.Label).ToList();
        var awaiting = applicable.Where(s => s.Review.AwaitingClientConfirmation).Select(s => s.Label).ToList();
        var corrections = new ReadinessCheck("Corrections", "No open corrections", needingChanges.Count == 0 && awaiting.Count == 0,
            needingChanges.Count == 0 && awaiting.Count == 0 ? "None."
                : string.Join(" ", new[]
                {
                    needingChanges.Count > 0 ? "Changes required: " + string.Join(", ", needingChanges) + "." : null,
                    awaiting.Count > 0 ? "Waiting for the client to confirm: " + string.Join(", ", awaiting) + "." : null,
                }.Where(x => x is not null)));

        // 9. Every applicable section verified by an admin.
        var unverified = applicable.Where(s => s.Review.ReviewStatus != ReviewStatuses.Verified).Select(s => s.Label).ToList();
        var verified = new ReadinessCheck("SectionsVerified", "Every section verified by an admin", type is not null && unverified.Count == 0,
            unverified.Count == 0 && type is not null ? "All verified." : "Not yet verified: " + string.Join(", ", unverified) + ".");

        // 10. The account itself has been verified (a separate admin action from marking it investment-ready).
        var status = p.Onboarding.Status;
        var statusCheck = new ReadinessCheck("Status", "Client verified", status is OnboardingStatuses.Verified or OnboardingStatuses.InvestmentReady,
            status is OnboardingStatuses.Verified or OnboardingStatuses.InvestmentReady
                ? $"Verified{(p.Onboarding.VerifiedBy is { } by ? " by " + by : "")}."
                : $"The status is '{OnboardingStatuses.Label(status)}'. Use Verify Client first.");

        List<ReadinessCheck> checks =
        [
            FromSection(Sections.Registration, "Registration details"),
            FromSection(Sections.Kyc, "KYC details for the client type"),
            FromSection(Sections.Personal, "Personal details"),
            typeCheck,
            FromSection(Sections.Nominees, "Nominee decision recorded", "Nomination isn't allowed on a minor's account."),
            FromSection(Sections.Bank, "Demo bank details"),
            documents,
            corrections,
            verified,
            statusCheck,
        ];

        var complete = applicable.Count(s => s.IsComplete);
        var allComplete = type is not null && applicable.All(s => s.IsComplete);
        var canVerify = allComplete && documents.Met && corrections.Met && verified.Met;
        return new ReadinessResult
        {
            Checks = checks,
            Sections = sections,
            Score = applicable.Count == 0 ? 0 : (int)Math.Round(100.0 * complete / applicable.Count),
            AllSectionsComplete = allComplete,
            CanVerify = canVerify && status == OnboardingStatuses.VerificationInProgress,
            CanMarkInvestmentReady = canVerify && status == OnboardingStatuses.Verified,
            IsReadyToInvest = status == OnboardingStatuses.InvestmentReady,
            NextAction = NextActionFor(p, sections, status),
        };
    }

    /// <summary>What the client should do next, in one sentence.</summary>
    private static string? NextActionFor(ClientProfile p, List<SectionState> sections, string status)
    {
        var awaiting = sections.FirstOrDefault(s => s.Applies && s.Review.AwaitingClientConfirmation);
        if (awaiting is not null) return $"Please confirm the change operations made to your {awaiting.Label.ToLowerInvariant()}.";

        switch (status)
        {
            case OnboardingStatuses.NotStarted or OnboardingStatuses.InProgress:
                var first = sections.FirstOrDefault(s => s.Applies && !s.IsComplete);
                return first is null
                    ? "Review your application and submit it for verification (step 7)."
                    : $"Complete step {Models.Sections.StepOf(first.Code)} ({first.Label.ToLowerInvariant()}): {first.MissingItems[0]}.";
            case OnboardingStatuses.ChangesRequested:
                var toFix = sections.Where(s => s.Applies && (s.Review.ReviewStatus == ReviewStatuses.ChangesRequired || !s.IsComplete)).Select(s => s.Label.ToLowerInvariant()).ToList();
                return toFix.Count == 0
                    ? "Your corrections are done. Resubmit your application from the review page."
                    : $"Operations asked for changes to your {string.Join(", ", toFix)}. Fix them, then resubmit.";
            case OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress:
                return "Nothing to do for now: operations is reviewing your application.";
            case OnboardingStatuses.Verified:
                return "Your details are verified. Operations will switch on investing shortly.";
            case OnboardingStatuses.Rejected:
                return "Your application was not accepted" + (p.Onboarding.RejectionReason is { } r ? ": " + r : ".");
            default:
                return null;   // InvestmentReady: nothing to do
        }
    }
}

public record ReadinessCheck(string Code, string Label, bool Met, string Detail);

public class ReadinessResult
{
    public List<ReadinessCheck> Checks { get; set; } = [];
    public List<SectionState> Sections { get; set; } = [];
    /// <summary>Share of applicable sections that are complete, 0 to 100.</summary>
    public int Score { get; set; }
    public bool AllSectionsComplete { get; set; }
    /// <summary>Checks 1 to 9 pass and the status is VerificationInProgress, so Verify Client is allowed.</summary>
    public bool CanVerify { get; set; }
    /// <summary>All ten checks pass and the status is Verified, so Mark Investment Ready is allowed.</summary>
    public bool CanMarkInvestmentReady { get; set; }
    /// <summary>Only an InvestmentReady client may use the simulated investment features.</summary>
    public bool IsReadyToInvest { get; set; }
    public string? NextAction { get; set; }

    public IEnumerable<ReadinessCheck> Unmet => Checks.Where(c => !c.Met);
}
