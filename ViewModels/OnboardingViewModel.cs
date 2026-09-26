using System.ComponentModel.DataAnnotations;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;

namespace AIWealthSimulator.ViewModels;

/// <summary>Everything the onboarding wizard and the admin review screen show.</summary>
public class OnboardingViewModel
{
    public int ClientId { get; set; }
    public string ClientCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public Onboarding Onboarding { get; set; } = new();
    public OnboardingStep ActiveStep { get; set; } = OnboardingStep.PersonalDetails;

    public PersonalDetailsInput? Personal { get; set; }
    public ClientKYC? Kyc { get; set; }
    public BankDetails? Bank { get; set; }
    public List<Nominee> Nominees { get; set; } = [];
    public string? RiskProfile { get; set; }
    public int? RiskScore { get; set; }
    public ReadinessResult Readiness { get; set; } = new();

    public bool CanEdit => !Onboarding.IsLocked;

    public static readonly (OnboardingStep Step, string Title)[] Steps =
    [
        (OnboardingStep.PersonalDetails, "Personal details"),
        (OnboardingStep.Kyc, "KYC"),
        (OnboardingStep.Bank, "Bank account"),
        (OnboardingStep.Nominee, "Nominee"),
        (OnboardingStep.RiskProfile, "Risk profile"),
        (OnboardingStep.Review, "Review and submit"),
    ];

    public static readonly string[] Genders = ["Female", "Male", "Other"];
    public static readonly string[] Occupations = ["Salaried", "Self-employed", "Business", "Professional", "Retired", "Student", "Homemaker"];
    public static readonly string[] IncomeBands = ["Below 5 Lakh", "5-10 Lakh", "10-15 Lakh", "15-25 Lakh", "25-50 Lakh", "50 Lakh+"];
    public static readonly string[] Relationships = ["Spouse", "Son", "Daughter", "Father", "Mother", "Brother", "Sister", "Other"];
    public static readonly string[] AccountTypes = ["Savings", "Current"];
}

/// <summary>One wizard page: the shared context plus the form for that step (bound with the "Input" prefix).</summary>
public record OnboardingStepPage<T>(OnboardingViewModel Context, T Input);

/// <summary>
/// Restricts a dropdown field to one of the option lists on <see cref="OnboardingViewModel"/>, so a crafted
/// POST is rejected on the form instead of by a database CHECK constraint.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OneOfAttribute(string optionListName) : ValidationAttribute("Choose one of the listed options.")
{
    private readonly string[] _options = (string[])(typeof(OnboardingViewModel).GetField(optionListName)?.GetValue(null)
        ?? throw new ArgumentException($"OnboardingViewModel has no option list named {optionListName}."));

    public override bool IsValid(object? value) => value is null || (value is string s && (s.Length == 0 || _options.Contains(s)));
}

public class PersonalDetailsInput
{
    [Required, StringLength(75), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required, StringLength(75), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Required, OneOf(nameof(OnboardingViewModel.Genders))]
    public string Gender { get; set; } = "";

    [Required, StringLength(250), Display(Name = "Address")]
    public string AddressLine { get; set; } = "";

    [Required, StringLength(80)]
    public string City { get; set; } = "";

    [Required, StringLength(80)]
    public string State { get; set; } = "";

    [Required, RegularExpression(@"^[1-9]\d{5}$", ErrorMessage = "Enter a 6-digit PIN code.")]
    [Display(Name = "PIN code")]
    public string Pincode { get; set; } = "";

    [Required, OneOf(nameof(OnboardingViewModel.Occupations))]
    public string Occupation { get; set; } = "";

    [Required, OneOf(nameof(OnboardingViewModel.IncomeBands)), Display(Name = "Annual income")]
    public string AnnualIncomeBand { get; set; } = "";
}

public class KycInput
{
    [Required, RegularExpression(@"^[A-Za-z]{5}\d{4}[A-Za-z]$", ErrorMessage = "PAN looks like ABCDE1234F.")]
    public string PAN { get; set; } = "";

    [Required, RegularExpression(@"^\d{4}$", ErrorMessage = "Enter only the last 4 digits.")]
    [Display(Name = "Last 4 digits of Aadhaar")]
    public string AadhaarLast4 { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Consent is required to verify KYC.")]
    [Display(Name = "I consent to KYC verification against the KRA records")]
    public bool Consent { get; set; }
}

public class BankInput
{
    [Required, StringLength(150), Display(Name = "Account holder name")]
    public string AccountHolderName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Bank name")]
    public string BankName { get; set; } = "";

    [Required, RegularExpression(@"^\d{9,18}$", ErrorMessage = "Account numbers have 9 to 18 digits.")]
    [Display(Name = "Account number")]
    public string AccountNumber { get; set; } = "";

    [Required, Compare(nameof(AccountNumber), ErrorMessage = "Account numbers do not match.")]
    [Display(Name = "Confirm account number")]
    public string ConfirmAccountNumber { get; set; } = "";

    [Required, RegularExpression(@"^[A-Za-z]{4}0[A-Za-z0-9]{6}$", ErrorMessage = "IFSC looks like ABCD0123456.")]
    public string IFSC { get; set; } = "";

    [Required, OneOf(nameof(OnboardingViewModel.AccountTypes)), Display(Name = "Account type")]
    public string AccountType { get; set; } = "Savings";
}

public class NomineeInput
{
    [Required, StringLength(150), Display(Name = "Nominee name")]
    public string FullName { get; set; } = "";

    [Required, OneOf(nameof(OnboardingViewModel.Relationships))]
    public string Relationship { get; set; } = "";

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Range(1, 100), Display(Name = "Share (%)")]
    public decimal SharePercent { get; set; } = 100;
}

public class RiskQuestionnaireInput
{
    public static readonly (string Question, string[] Answers)[] Questions =
    [
        ("How long do you plan to stay invested?", ["Under 1 year", "1 to 3 years", "3 to 7 years", "More than 7 years"]),
        ("If your portfolio fell 20% in a month, what would you do?", ["Sell everything", "Sell some", "Hold", "Invest more"]),
        ("What is your main goal for this money?", ["Protect capital", "Regular income", "Balanced growth", "Maximum growth"]),
        ("How much investing experience do you have?", ["None", "Fixed deposits only", "Some mutual funds", "Stocks and equity funds"]),
        ("How many months of expenses do you hold as an emergency fund?", ["None", "Under 3 months", "3 to 6 months", "More than 6 months"]),
    ];

    [Range(1, 4)] public int Q1 { get; set; }
    [Range(1, 4)] public int Q2 { get; set; }
    [Range(1, 4)] public int Q3 { get; set; }
    [Range(1, 4)] public int Q4 { get; set; }
    [Range(1, 4)] public int Q5 { get; set; }

    public int Score => Q1 + Q2 + Q3 + Q4 + Q5;
}
