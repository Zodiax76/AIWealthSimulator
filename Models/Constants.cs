namespace AIWealthSimulator.Models;

// String values match the CHECK constraints in SQL Scripts/02_CreateTables.sql.

public static class Roles
{
    public const string Client = "Client";
    public const string Admin = "Admin";
}

public static class KycStatuses
{
    public const string Pending = "Pending";
    public const string Submitted = "Submitted";
    public const string Verified = "Verified";
    public const string Rejected = "Rejected";
    public static readonly string[] All = [Pending, Submitted, Verified, Rejected];
}

public static class OnboardingStatuses
{
    public const string InProgress = "InProgress";
    public const string Submitted = "Submitted";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public static readonly string[] All = [InProgress, Submitted, Approved, Rejected];
}

public static class TransactionTypes
{
    public const string Purchase = "Purchase";
    public const string Redemption = "Redemption";
    public const string Sip = "SIP";
}

public enum OnboardingStep
{
    PersonalDetails = 1,
    Kyc = 2,
    Bank = 3,
    Nominee = 4,
    RiskProfile = 5,
    Review = 6,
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
