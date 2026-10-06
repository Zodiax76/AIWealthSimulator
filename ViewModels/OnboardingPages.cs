using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

/// <summary>
/// What every onboarding page shows. The same pages serve the client (steps 2 to 7) and an admin assisting them:
/// when <see cref="IsAssist"/> is true the page shows the "editing on behalf of" banner and a reason box, and its
/// forms post to the admin's assist routes instead of the client's.
/// </summary>
public abstract class OnboardingPage
{
    public ClientProfile Profile { get; set; } = new();
    public List<StepState> Steps { get; set; } = [];
    public ReadinessResult Readiness { get; set; } = new();
    public int ActiveStep { get; set; }
    public bool IsAssist { get; set; }
    public AssistInput Assist { get; set; } = new();
    /// <summary>Where the page's forms post: "/Onboarding" for the client, "/Admin/Assist/{clientId}" for an admin.</summary>
    public string FormBase { get; set; } = "/Onboarding";
    public bool CanEdit { get; set; }

    public string Url(string action) => $"{FormBase}/{action}";
    public string? ClientType => Profile.Client.ClientType;
    public SectionReview Section(string code) => Profile.Section(code);

    public static readonly (int Step, string Action, string Title)[] StepPages =
    [
        (1, "Registration", "Registration"),
        (2, "Kyc", "KYC"),
        (3, "Personal", "Personal details"),
        (4, "Nominees", "Nominees"),
        (5, "Bank", "Bank account"),
        (6, "Documents", "Documents"),
        (7, "Review", "Review and submit"),
    ];

    public string Title => StepPages.First(s => s.Step == ActiveStep).Title;
}

public sealed class RegistrationPage : OnboardingPage
{
    public string FullName { get; set; } = "";
    public string Mobile { get; set; } = "";
}

public sealed class KycPage : OnboardingPage
{
    public KycInput Input { get; set; } = new();
}

public sealed class PersonalPage : OnboardingPage
{
    public PersonalInput Input { get; set; } = new();
    public NriInput Nri { get; set; } = new();
    public HolderInput Guardian { get; set; } = new() { HolderRole = HolderRoles.Guardian };
    /// <summary>A blank form for the next joint holder, or null when there are already two.</summary>
    public HolderInput? NewJointHolder { get; set; }
    public List<HolderInput> JointHolders { get; set; } = [];
}

public sealed class NomineesPage : OnboardingPage
{
    public NomineeInput Input { get; set; } = new();
    public decimal SharesUsed => Profile.Nominees.Where(n => n.NomineeId != Input.NomineeId).Sum(n => n.SharePercent);
}

public sealed class BankPage : OnboardingPage
{
    public BankInput Input { get; set; } = new();
}

public sealed class DocumentsPage : OnboardingPage
{
    public IReadOnlyList<string> Required => OnboardingRequirements.RequiredDocuments(ClientType);
    public IReadOnlyList<string> Allowed => OnboardingRequirements.AllowedDocuments(ClientType);
}

public sealed class ReviewPage : OnboardingPage
{
    public List<VerificationEvent> History { get; set; } = [];
    /// <summary>Assisted changes the client still has to confirm or dispute, grouped by save.</summary>
    public List<IGrouping<Guid, AssistanceEntry>> PendingConfirmations { get; set; } = [];
}

public sealed class ClientDashboardViewModel
{
    public ClientProfile Profile { get; set; } = new();
    public ReadinessResult Readiness { get; set; } = new();
    public List<StepState> Steps { get; set; } = [];
    public List<VerificationEvent> History { get; set; } = [];
    public List<IGrouping<Guid, AssistanceEntry>> PendingConfirmations { get; set; } = [];
    public PortfolioViewModel? Portfolio { get; set; }
    public bool AiAvailable { get; set; }
    /// <summary>Value over time, XIRR and today's change; empty until the client invests.</summary>
    public PortfolioPerformance Performance { get; set; } = PortfolioPerformance.Empty;
    /// <summary>The portfolio health check for the AI insight card; null until the client can invest.</summary>
    public HealthReport? Health { get; set; }
    /// <summary>"Good morning", "Good afternoon" or "Good evening", in India time.</summary>
    public string Greeting { get; set; } = "Hello";

    public string Status => Profile.Onboarding.Status;
    public bool IsReady => Readiness.IsReadyToInvest;
    public IEnumerable<SectionState> Corrections => Readiness.Sections.Where(s => s.Applies && s.Review.ReviewStatus == ReviewStatuses.ChangesRequired);
    public IEnumerable<ClientDocument> RejectedDocuments => Profile.Documents.Where(d => d.ReviewStatus == DocumentReviewStatuses.Rejected);
}

/// <summary>
/// How the shared "_ProfileSections" partial shows an application: the client's review (with Edit links), the admin's
/// record (with a review box and Assist link per section), or a read-only report.
/// </summary>
/// <param name="Only">Show just this section (the admin's per-section tabs); null shows them all.</param>
public sealed record SectionsView(ClientProfile Profile, ReadinessResult Readiness, SectionsMode Mode, bool CanEdit = false, bool CanReview = false, bool CanAssist = false, string? Only = null);

public enum SectionsMode { ClientReview, Admin, Report }

/// <summary>Maps saved data back into the forms, so a page opens with what is already there.</summary>
public static class OnboardingForms
{
    public static KycInput Kyc(ClientProfile p) => new()
    {
        ClientType = p.Client.ClientType ?? ClientTypes.Individual,
        FullName = p.Primary?.FullName ?? p.Client.FullName,
        DateOfBirth = p.Primary?.DateOfBirth,
        Gender = p.Primary?.Gender ?? "",
        PanDemo = p.Primary?.PanDemo,
        HoldingMode = p.Client.HoldingMode is HoldingModes.Jointly or HoldingModes.AnyoneOrSurvivor ? p.Client.HoldingMode : null,
    };

    public static PersonalInput Personal(ClientProfile p) => p.Personal is not { } d
        ? new PersonalInput { TaxResidency = p.Client.ClientType == ClientTypes.Nri ? "Abroad" : "India" }
        : new PersonalInput
        {
            FatherOrSpouseName = d.FatherOrSpouseName, Occupation = d.Occupation, AnnualIncomeBand = d.AnnualIncomeBand,
            AddressLine1 = d.AddressLine1, AddressLine2 = d.AddressLine2, City = d.City, State = d.State, Pincode = d.Pincode, TaxResidency = d.TaxResidency,
        };

    public static HolderInput Holder(ClientHolder h) => new()
    {
        HolderRole = h.HolderRole, FullName = h.FullName, DateOfBirth = h.DateOfBirth, Gender = h.Gender ?? "", PanDemo = h.PanDemo ?? "",
        RelationshipToPrimary = h.RelationshipToPrimary ?? "", Mobile = h.Mobile, Email = h.Email,
    };

    public static NriInput Nri(ClientProfile p) => p.Nri is not { } n ? new NriInput() : new NriInput
    {
        NriAccountType = n.NriAccountType, CountryOfResidence = n.CountryOfResidence, OverseasAddress = n.OverseasAddress,
        OverseasCity = n.OverseasCity, PassportNumberDemo = n.PassportNumberDemo,
    };

    public static NomineeInput Nominee(Nominee n) => new()
    {
        NomineeId = n.NomineeId, FullName = n.FullName, Relationship = n.Relationship, DateOfBirth = n.DateOfBirth,
        SharePercent = n.SharePercent, GuardianName = n.GuardianName,
    };

    /// <summary>The bank form never shows the saved account number (only its last 4 digits are kept).</summary>
    public static BankInput Bank(ClientProfile p) => p.Bank is not { } b
        ? new BankInput { AccountHolderName = p.Primary?.FullName ?? p.Client.FullName, AccountType = OnboardingRequirements.AllowedBankAccountTypes(p.Client.ClientType)[0] }
        : new BankInput { AccountHolderName = b.AccountHolderName, BankName = b.BankName, Ifsc = b.Ifsc, AccountType = b.AccountType };
}
