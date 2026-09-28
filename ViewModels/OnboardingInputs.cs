using System.ComponentModel.DataAnnotations;
using System.Reflection;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.ViewModels;

// The forms of onboarding steps 2 to 6. The same forms are used by clients and by admins assisting them.
// DataAnnotations check the format of each field on the page; OnboardingService re-checks the business rules on the
// server (ages, PAN rules, allowed types), because a browser can send anything.

public class KycInput
{
    [Required, OneOf(typeof(ClientTypes), nameof(ClientTypes.All)), Display(Name = "Client type")]
    public string ClientType { get; set; } = ClientTypes.Individual;

    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Full name (as on PAN)")]
    public string FullName { get; set; } = "";

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Required, OneOf(typeof(Genders), nameof(Genders.All))]
    public string Gender { get; set; } = "";

    [RegularExpression("^[A-Za-z]{5}[0-9]{4}[A-Za-z]$", ErrorMessage = "A demo PAN looks like ABCDE1234F: 5 letters, 4 digits, 1 letter.")]
    [Display(Name = "Demo PAN")]
    public string? PanDemo { get; set; }

    [Display(Name = "Mode of holding (joint accounts)")]
    [OneOf(typeof(HoldingModesList), nameof(HoldingModesList.Joint))]
    public string? HoldingMode { get; set; }
}

public class PersonalInput
{
    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Father's or spouse's name")]
    public string FatherOrSpouseName { get; set; } = "";

    [Required, OneOf(typeof(Occupations), nameof(Occupations.All))]
    public string Occupation { get; set; } = "";

    [Required, OneOf(typeof(IncomeBands), nameof(IncomeBands.All)), Display(Name = "Annual income")]
    public string AnnualIncomeBand { get; set; } = "";

    [StringLength(200), Display(Name = "Address line 1")]
    public string? AddressLine1 { get; set; }

    [StringLength(200), Display(Name = "Address line 2")]
    public string? AddressLine2 { get; set; }

    [StringLength(80)]
    public string? City { get; set; }

    [StringLength(80), OneOf(typeof(IndianStates), nameof(IndianStates.All))]
    public string? State { get; set; }

    [RegularExpression("^[1-9][0-9]{5}$", ErrorMessage = "A PIN code is 6 digits and doesn't start with 0.")]
    [Display(Name = "PIN code")]
    public string? Pincode { get; set; }

    [Required, OneOf(typeof(TaxResidencies), nameof(TaxResidencies.All)), Display(Name = "Tax resident in")]
    public string TaxResidency { get; set; } = "India";
}

/// <summary>A joint holder (second or third) or a minor's guardian.</summary>
public class HolderInput
{
    [Required, OneOf(typeof(HolderRolesList), nameof(HolderRolesList.Others))]
    public string HolderRole { get; set; } = HolderRoles.Second;

    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Full name (as on PAN)")]
    public string FullName { get; set; } = "";

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Required, OneOf(typeof(Genders), nameof(Genders.All))]
    public string Gender { get; set; } = "";

    [Required, RegularExpression("^[A-Za-z]{5}[0-9]{4}[A-Za-z]$", ErrorMessage = "A demo PAN looks like ABCDE1234F: 5 letters, 4 digits, 1 letter.")]
    [Display(Name = "Demo PAN")]
    public string PanDemo { get; set; } = "";

    [Required, StringLength(30), Display(Name = "Relationship to the primary holder")]
    public string RelationshipToPrimary { get; set; } = "";

    [RegularExpression(@"^[6-9]\d{9}$", ErrorMessage = "Enter a 10-digit Indian mobile number.")]
    public string? Mobile { get; set; }

    [EmailAddress, StringLength(256)]
    public string? Email { get; set; }
}

public class NriInput
{
    [Required, OneOf(typeof(NriAccountTypes), nameof(NriAccountTypes.All)), Display(Name = "Account type")]
    public string NriAccountType { get; set; } = "NRE";

    [Required, StringLength(60), Display(Name = "Country of residence")]
    public string CountryOfResidence { get; set; } = "";

    [Required, StringLength(250, MinimumLength = 5), Display(Name = "Overseas address")]
    public string OverseasAddress { get; set; } = "";

    [Required, StringLength(80), Display(Name = "Overseas city")]
    public string OverseasCity { get; set; } = "";

    [Required, RegularExpression("^[A-Za-z][0-9]{7}$", ErrorMessage = "A demo passport number is 1 letter and 7 digits, for example Z1234567.")]
    [Display(Name = "Demo passport number")]
    public string PassportNumberDemo { get; set; } = "";
}

public class NomineeInput
{
    public int NomineeId { get; set; }

    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Nominee's full name")]
    public string FullName { get; set; } = "";

    [Required, OneOf(typeof(Relationships), nameof(Relationships.Nominee))]
    public string Relationship { get; set; } = "";

    [Required, DataType(DataType.Date), Display(Name = "Date of birth")]
    public DateTime? DateOfBirth { get; set; }

    [Range(0.01, 100, ErrorMessage = "The share must be between 0.01% and 100%."), Display(Name = "Share (%)")]
    public decimal SharePercent { get; set; } = 100;

    [StringLength(150), Display(Name = "Guardian's name (if the nominee is under 18)")]
    public string? GuardianName { get; set; }
}

public class BankInput
{
    [Required, StringLength(150, MinimumLength = 3), Display(Name = "Account holder's name")]
    public string AccountHolderName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Bank name")]
    public string BankName { get; set; } = "";

    /// <summary>A synthetic account number. Only its last 4 digits are stored.</summary>
    [Required, RegularExpression(@"^\d{9,18}$", ErrorMessage = "A demo account number is 9 to 18 digits.")]
    [Display(Name = "Demo account number")]
    public string AccountNumber { get; set; } = "";

    [Required, Compare(nameof(AccountNumber), ErrorMessage = "The account numbers don't match."), Display(Name = "Confirm account number")]
    public string ConfirmAccountNumber { get; set; } = "";

    [Required, RegularExpression("^[A-Za-z]{4}0[A-Za-z0-9]{6}$", ErrorMessage = "An IFSC is 4 letters, a zero, then 6 letters or digits (for example DEMO0001234).")]
    [Display(Name = "IFSC")]
    public string Ifsc { get; set; } = "";

    [Required, OneOf(typeof(BankAccountTypes), nameof(BankAccountTypes.All)), Display(Name = "Account type")]
    public string AccountType { get; set; } = BankAccountTypes.Savings;
}

/// <summary>What an admin adds when changing a client's details on their behalf (brief §9).</summary>
public class AssistInput
{
    [Required(ErrorMessage = "Give a reason for the change; it is shown to the client and kept in the audit log.")]
    [StringLength(500, MinimumLength = 5, ErrorMessage = "The reason must be 5 to 500 characters.")]
    public string Reason { get; set; } = "";

    [Display(Name = "Ask the client to confirm this change")]
    public bool RequireClientConfirmation { get; set; }
}

// Option lists used by the forms and by [OneOf].
public static class Genders { public static readonly string[] All = ["Female", "Male", "Other"]; }
public static class TaxResidencies { public static readonly string[] All = ["India", "Abroad"]; }
public static class NriAccountTypes { public static readonly string[] All = ["NRE", "NRO"]; }
public static class HoldingModesList { public static readonly string[] Joint = [HoldingModes.Jointly, HoldingModes.AnyoneOrSurvivor]; }
public static class HolderRolesList { public static readonly string[] Others = [HolderRoles.Second, HolderRoles.Third, HolderRoles.Guardian]; }

public static class IndianStates
{
    public static readonly string[] All =
    [
        "Andhra Pradesh", "Arunachal Pradesh", "Assam", "Bihar", "Chhattisgarh", "Goa", "Gujarat", "Haryana", "Himachal Pradesh",
        "Jharkhand", "Karnataka", "Kerala", "Madhya Pradesh", "Maharashtra", "Manipur", "Meghalaya", "Mizoram", "Nagaland", "Odisha",
        "Punjab", "Rajasthan", "Sikkim", "Tamil Nadu", "Telangana", "Tripura", "Uttar Pradesh", "Uttarakhand", "West Bengal",
        "Andaman and Nicobar Islands", "Chandigarh", "Dadra and Nagar Haveli and Daman and Diu", "Delhi", "Jammu and Kashmir",
        "Ladakh", "Lakshadweep", "Puducherry",
    ];
}

/// <summary>
/// Restricts a field to one of a fixed list (a public static string[] field), so a crafted POST is rejected on the
/// form instead of reaching a database CHECK constraint. An empty value passes; use [Required] to demand one.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OneOfAttribute(Type type, string listName) : ValidationAttribute("Choose one of the listed options.")
{
    private readonly string[] _options = (string[])(type.GetField(listName, BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
        ?? throw new ArgumentException($"{type.Name} has no public static list named {listName}."));

    public IReadOnlyList<string> Options => _options;

    public override bool IsValid(object? value) => value is null || (value is string s && (s.Length == 0 || _options.Contains(s)));
}
