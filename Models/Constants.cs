namespace AIWealthSimulator.Models;

// The text values here must match the CHECK constraints in SQL Scripts/02_CreateTables.sql.

public static class Roles
{
    public const string Admin = "Admin";
    public const string Client = "Client";
    public const byte AdminId = 1;
    public const byte ClientId = 2;
}

/// <summary>Who entered or changed a piece of information: the client, or an admin assisting them.</summary>
public static class EditorRoles
{
    public const string Client = "Client";
    public const string Admin = "Admin";
}

public static class ClientTypes
{
    public const string Individual = "Individual";
    public const string Joint = "Joint";
    public const string Nri = "NRI";          // shown as "NRE/NRO"
    public const string Minor = "Minor";
    public static readonly string[] All = [Individual, Joint, Nri, Minor];

    public static string Label(string? type) => type switch
    {
        Individual => "Individual",
        Joint => "Joint",
        Nri => "NRE/NRO",
        Minor => "Minor",
        _ => "Not chosen yet",
    };
}

public static class HoldingModes
{
    public const string Single = "Single";
    public const string Jointly = "Jointly";
    public const string AnyoneOrSurvivor = "AnyoneOrSurvivor";

    public static string Label(string? mode) => mode switch
    {
        Jointly => "Jointly",
        AnyoneOrSurvivor => "Anyone or survivor",
        Single => "Single",
        _ => "",
    };
}

public static class HolderRoles
{
    public const string Primary = "Primary";
    public const string Second = "Second";
    public const string Third = "Third";
    public const string Guardian = "Guardian";
}

/// <summary>The eight onboarding statuses from the brief (§6). Allowed moves are in Services/OnboardingStatusMachine.cs.</summary>
public static class OnboardingStatuses
{
    public const string NotStarted = "NotStarted";
    public const string InProgress = "InProgress";
    public const string SubmittedForVerification = "SubmittedForVerification";
    public const string VerificationInProgress = "VerificationInProgress";
    public const string ChangesRequested = "ChangesRequested";
    public const string Verified = "Verified";
    public const string InvestmentReady = "InvestmentReady";
    public const string Rejected = "Rejected";

    public static readonly string[] All =
        [NotStarted, InProgress, SubmittedForVerification, VerificationInProgress, ChangesRequested, Verified, InvestmentReady, Rejected];

    public static string Label(string status) => status switch
    {
        NotStarted => "Not started",
        InProgress => "In progress",
        SubmittedForVerification => "Submitted for verification",
        VerificationInProgress => "Verification in progress",
        ChangesRequested => "Changes requested",
        Verified => "Verified",
        InvestmentReady => "Investment ready",
        Rejected => "Rejected",
        _ => status,
    };

    /// <summary>The client may edit their details only in these statuses.</summary>
    public static bool ClientCanEdit(string status) => status is NotStarted or InProgress or ChangesRequested;
}

/// <summary>The sections an admin reviews. The onboarding step that collects each one is in <see cref="Sections.StepOf"/>.</summary>
public static class Sections
{
    public const string Registration = "Registration";
    public const string Kyc = "Kyc";
    public const string Personal = "Personal";
    public const string JointHolders = "JointHolders";
    public const string Nri = "Nri";
    public const string Guardian = "Guardian";
    public const string Nominees = "Nominees";
    public const string Bank = "Bank";
    public const string Documents = "Documents";

    public static readonly string[] All = [Registration, Kyc, Personal, JointHolders, Nri, Guardian, Nominees, Bank, Documents];

    public static string Label(string section) => section switch
    {
        Registration => "Registration",
        Kyc => "KYC",
        Personal => "Personal details",
        JointHolders => "Joint holders",
        Nri => "NRE/NRO details",
        Guardian => "Guardian",
        Nominees => "Nominees",
        Bank => "Bank account",
        Documents => "Documents",
        _ => section,
    };

    public static int StepOf(string section) => section switch
    {
        Registration => 1,
        Kyc => 2,
        Personal or JointHolders or Nri or Guardian => 3,
        Nominees => 4,
        Bank => 5,
        Documents => 6,
        _ => 7,
    };
}

public static class ReviewStatuses
{
    public const string PendingReview = "PendingReview";
    public const string Verified = "Verified";
    public const string ChangesRequired = "ChangesRequired";
    public const string NotApplicable = "NotApplicable";

    public static string Label(string status) => status switch
    {
        PendingReview => "Pending review",
        Verified => "Verified",
        ChangesRequired => "Changes required",
        NotApplicable => "Not applicable",
        _ => status,
    };
}

public static class NomineeDecisions
{
    public const string Nominate = "Nominate";
    public const string OptOut = "OptOut";
}

public static class DocumentTypes
{
    public const string IdentityProof = "IdentityProof";
    public const string AddressProof = "AddressProof";
    public const string Photograph = "Photograph";
    public const string BankProof = "BankProof";
    public const string JointHolderIdentityProof = "JointHolderIdentityProof";
    public const string PassportCopy = "PassportCopy";
    public const string OverseasAddressProof = "OverseasAddressProof";
    public const string MinorAgeProof = "MinorAgeProof";
    public const string GuardianIdentityProof = "GuardianIdentityProof";

    public static readonly string[] All =
        [IdentityProof, AddressProof, Photograph, BankProof, JointHolderIdentityProof, PassportCopy, OverseasAddressProof, MinorAgeProof, GuardianIdentityProof];

    public static string Label(string type) => type switch
    {
        IdentityProof => "Identity proof",
        AddressProof => "Address proof",
        Photograph => "Photograph",
        BankProof => "Bank proof (cancelled cheque)",
        JointHolderIdentityProof => "Joint holder identity proof",
        PassportCopy => "Passport copy",
        OverseasAddressProof => "Overseas address proof",
        MinorAgeProof => "Minor's age proof (birth certificate)",
        GuardianIdentityProof => "Guardian identity proof",
        _ => type,
    };
}

public static class DocumentReviewStatuses
{
    public const string Pending = "Pending";
    public const string Accepted = "Accepted";
    public const string Rejected = "Rejected";
}

public static class HistoryEvents
{
    public const string StatusChanged = "StatusChanged";
    public const string SectionReviewed = "SectionReviewed";
    public const string DocumentReviewed = "DocumentReviewed";
    public const string AssistedEdit = "AssistedEdit";
    public const string ClientConfirmed = "ClientConfirmed";
    public const string ClientDisputed = "ClientDisputed";
}

public static class AdminActions
{
    public const string Note = "Note";
    public const string ViewedClient = "ViewedClient";
    public const string ExportedReport = "ExportedReport";
    public const string AiSummary = "AiSummary";
    public const string ViewedDocument = "ViewedDocument";
}

public static class InstrumentTypes
{
    /// <summary>A mutual fund scheme, bought by amount (units = amount / NAV).</summary>
    public const string MutualFund = "MutualFund";
    /// <summary>A listed share, bought by whole quantity (amount = shares x price). Synthetic, like every price here.</summary>
    public const string Stock = "Stock";
    public static readonly string[] All = [MutualFund, Stock];
}

public static class TransactionTypes
{
    public const string Purchase = "Purchase";
    public const string Redemption = "Redemption";
    public const string Sip = "SIP";
    public static readonly string[] All = [Purchase, Redemption, Sip];
}

public static class SipStatuses
{
    public const string Active = "Active";
    public const string Paused = "Paused";
    public const string Cancelled = "Cancelled";
}

public static class BankAccountTypes
{
    public const string Savings = "Savings";
    public const string Current = "Current";
    public const string Nre = "NRE";
    public const string Nro = "NRO";
    public static readonly string[] All = [Savings, Current, Nre, Nro];
}

public static class Occupations
{
    public static readonly string[] All = ["Salaried", "SelfEmployed", "Business", "Professional", "Student", "Retired", "Homemaker", "Other"];

    public static string Label(string value) => value == "SelfEmployed" ? "Self-employed" : value;
}

public static class IncomeBands
{
    public static readonly string[] All = ["Below 5 Lakh", "5-15 Lakh", "15-25 Lakh", "25-50 Lakh", "Above 50 Lakh"];
}

public static class Relationships
{
    public static readonly string[] Nominee = ["Spouse", "Son", "Daughter", "Father", "Mother", "Brother", "Sister", "Other"];
    public static readonly string[] JointHolder = ["Spouse", "Son", "Daughter", "Father", "Mother", "Brother", "Sister", "Business partner", "Other"];
    public static readonly string[] Guardian = ["Father", "Mother", "Court-appointed"];
}

public static class RiskProfiles
{
    public const string Conservative = "Conservative";
    public const string Moderate = "Moderate";
    public const string Balanced = "Balanced";
    public const string Growth = "Growth";
    public const string Aggressive = "Aggressive";
}

public static class RiskLevels
{
    // SEBI riskometer, lowest to highest.
    public static readonly string[] Ordered = ["Low", "Low to Moderate", "Moderate", "Moderately High", "High", "Very High"];
}

public static class AiFeatures
{
    public const string ClientAssistant = "ClientAssistant";
    public const string Insights = "Insights";
    public const string AdminSummary = "AdminSummary";
}

public static class AiModes
{
    public const string LocalModel = "LocalModel";
    public const string Mock = "Mock";
}
