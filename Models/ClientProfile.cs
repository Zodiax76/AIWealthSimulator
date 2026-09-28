namespace AIWealthSimulator.Models;

// Tables in the "Client profile" group of 02_CreateTables.sql, plus ClientProfile, which gathers one client's rows.

/// <summary>A client account (dbo.Clients). Name, email and mobile come from the linked login in dbo.Users.</summary>
public class Client
{
    public int ClientId { get; set; }
    public int UserId { get; set; }
    /// <summary>Unique client code allotted by the system, for example AIW100045. Synthetic.</summary>
    public string DemoUcc { get; set; } = "";
    public string? ClientType { get; set; }
    public string? HoldingMode { get; set; }
    public string? RiskProfile { get; set; }
    public int? RiskScore { get; set; }
    public DateTime? RiskProfiledAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Mobile { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>A person on the account: the primary holder, a joint holder or a minor's guardian (dbo.ClientHolders).</summary>
public class ClientHolder
{
    public int HolderId { get; set; }
    public int ClientId { get; set; }
    public string HolderRole { get; set; } = HolderRoles.Primary;
    public string FullName { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public string? Gender { get; set; }
    /// <summary>Synthetic PAN-like identifier (AAAAA9999A). Never checked against a real database.</summary>
    public string? PanDemo { get; set; }
    public string? RelationshipToPrimary { get; set; }
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public string EnteredByRole { get; set; } = EditorRoles.Client;
    public DateTime UpdatedAt { get; set; }
}

public class ClientPersonalDetails
{
    public int ClientId { get; set; }
    public string FatherOrSpouseName { get; set; } = "";
    public string Occupation { get; set; } = "";
    public string AnnualIncomeBand { get; set; } = "";
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Pincode { get; set; }
    /// <summary>"India" or "Abroad".</summary>
    public string TaxResidency { get; set; } = "India";
    public string EnteredByRole { get; set; } = EditorRoles.Client;
    public DateTime UpdatedAt { get; set; }
}

public class ClientNriDetails
{
    public int ClientId { get; set; }
    /// <summary>NRE (repatriable) or NRO (income earned in India).</summary>
    public string NriAccountType { get; set; } = "NRE";
    public string CountryOfResidence { get; set; } = "";
    public string OverseasAddress { get; set; } = "";
    public string OverseasCity { get; set; } = "";
    public string PassportNumberDemo { get; set; } = "";
    public string EnteredByRole { get; set; } = EditorRoles.Client;
    public DateTime UpdatedAt { get; set; }
}

public class Nominee
{
    public int NomineeId { get; set; }
    public int ClientId { get; set; }
    public string FullName { get; set; } = "";
    public string Relationship { get; set; } = "";
    public DateTime DateOfBirth { get; set; }
    public decimal SharePercent { get; set; }
    /// <summary>Required when the nominee is under 18.</summary>
    public string? GuardianName { get; set; }
    public string EnteredByRole { get; set; } = EditorRoles.Client;
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A synthetic bank account. Only the last four digits of the account number are ever stored.</summary>
public class BankDetails
{
    public int BankDetailsId { get; set; }
    public int ClientId { get; set; }
    public string AccountHolderName { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumberLast4 { get; set; } = "";
    public string Ifsc { get; set; } = "";
    public string AccountType { get; set; } = BankAccountTypes.Savings;
    public string EnteredByRole { get; set; } = EditorRoles.Client;
    public DateTime UpdatedAt { get; set; }

    public string MaskedAccountNumber => "XXXXXX" + AccountNumberLast4;
}

/// <summary>Details of an uploaded demo document. The file's bytes are loaded separately (<see cref="DocumentFile"/>).</summary>
public class ClientDocument
{
    public int DocumentId { get; set; }
    public int ClientId { get; set; }
    public string DocumentType { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public int SizeBytes { get; set; }
    public bool IsCurrent { get; set; } = true;
    public string ReviewStatus { get; set; } = DocumentReviewStatuses.Pending;
    public string? ReviewRemarks { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string UploadedByRole { get; set; } = EditorRoles.Client;
    public DateTime UploadedAt { get; set; }
}

public record DocumentFile(string FileName, string ContentType, byte[] Content);

public record NewDocument(string DocumentType, string OriginalFileName, string ContentType, byte[] Content);

/// <summary>
/// Everything about one client, loaded in one database round trip. The onboarding rules, the readiness check, the
/// review page and the admin detail page all read this one object.
/// </summary>
public class ClientProfile
{
    public Client Client { get; set; } = new();
    public ClientOnboarding Onboarding { get; set; } = new();
    public List<ClientHolder> Holders { get; set; } = [];
    public ClientPersonalDetails? Personal { get; set; }
    public ClientNriDetails? Nri { get; set; }
    public List<Nominee> Nominees { get; set; } = [];
    public BankDetails? Bank { get; set; }
    /// <summary>Current documents only (replaced ones are kept in the database for history).</summary>
    public List<ClientDocument> Documents { get; set; } = [];
    public Dictionary<string, SectionReview> Sections { get; set; } = [];

    public int ClientId => Client.ClientId;
    public ClientHolder? Primary => Holders.FirstOrDefault(h => h.HolderRole == HolderRoles.Primary);
    public ClientHolder? Guardian => Holders.FirstOrDefault(h => h.HolderRole == HolderRoles.Guardian);
    public IEnumerable<ClientHolder> JointHolders => Holders.Where(h => h.HolderRole is HolderRoles.Second or HolderRoles.Third).OrderBy(h => h.HolderRole == HolderRoles.Third);
    public ClientDocument? Document(string type) => Documents.FirstOrDefault(d => d.DocumentType == type);
    public SectionReview Section(string code) => Sections.TryGetValue(code, out var s) ? s : new SectionReview { SectionCode = code };
}
