using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>
/// The requirements matrix (docs/DESIGN.md §4.1): which sections and documents each client type needs, and what is
/// still missing. The forms, the review page, the readiness check and the admin screens all ask this one class, so
/// each rule is written once. These are educational assumptions, not regulatory requirements.
/// </summary>
public static class OnboardingRequirements
{
    public const int MaxNominees = 3;
    public const int MaxJointHolders = 2;
    public const int AdultAge = 18;

    /// <summary>Whether a section applies to a client type. The type-specific sections apply to nobody until a type is chosen.</summary>
    public static bool Applies(string section, string? clientType) => section switch
    {
        Sections.JointHolders => clientType == ClientTypes.Joint,
        Sections.Nri => clientType == ClientTypes.Nri,
        Sections.Guardian => clientType == ClientTypes.Minor,
        Sections.Nominees => clientType != ClientTypes.Minor,   // nomination isn't allowed on a minor's folio
        _ => true,
    };

    public static IReadOnlyDictionary<string, bool> SectionApplies(string clientType) =>
        Sections.All.ToDictionary(s => s, s => Applies(s, clientType));

    public static IEnumerable<string> ApplicableSections(string? clientType) => Sections.All.Where(s => Applies(s, clientType));

    /// <summary>Mandatory documents for the client type.</summary>
    public static IReadOnlyList<string> RequiredDocuments(string? clientType)
    {
        List<string> docs = [DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph];
        switch (clientType)
        {
            case ClientTypes.Joint: docs.Add(DocumentTypes.JointHolderIdentityProof); break;
            case ClientTypes.Nri: docs.AddRange([DocumentTypes.PassportCopy, DocumentTypes.OverseasAddressProof]); break;
            case ClientTypes.Minor: docs.AddRange([DocumentTypes.MinorAgeProof, DocumentTypes.GuardianIdentityProof]); break;
        }
        return docs;
    }

    /// <summary>Documents the client may upload: the mandatory ones plus the optional bank proof.</summary>
    public static IReadOnlyList<string> AllowedDocuments(string? clientType) => [.. RequiredDocuments(clientType), DocumentTypes.BankProof];

    public static IReadOnlyList<string> AllowedBankAccountTypes(string? clientType) => clientType switch
    {
        ClientTypes.Nri => [BankAccountTypes.Nre, BankAccountTypes.Nro],
        ClientTypes.Minor => [BankAccountTypes.Savings],
        _ => [BankAccountTypes.Savings, BankAccountTypes.Current],
    };

    /// <summary>A minor's own PAN is optional; everyone else on an account needs one.</summary>
    public static bool PanRequired(string holderRole, string? clientType) => !(holderRole == HolderRoles.Primary && clientType == ClientTypes.Minor);

    public static bool IsValidPan(string? pan) => pan is { Length: 10 } && pan[..5].All(char.IsAsciiLetterUpper) && pan[5..9].All(char.IsAsciiDigit) && char.IsAsciiLetterUpper(pan[9]);

    /// <summary>Age in whole years on a date (a birthday counts from that day).</summary>
    public static int Age(DateTime dateOfBirth, DateTime today)
    {
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth.Date > today.AddYears(-age)) age--;
        return age;
    }

    /// <summary>What still needs to be filled in for a section, in words the client understands. Empty means complete.</summary>
    public static List<string> Missing(ClientProfile p, string section, DateTime today)
    {
        var type = p.Client.ClientType;
        List<string> missing = [];
        if (!Applies(section, type)) return missing;

        switch (section)
        {
            case Sections.Registration:
                if (string.IsNullOrWhiteSpace(p.Client.FullName)) missing.Add("full name");
                if (string.IsNullOrWhiteSpace(p.Client.Email)) missing.Add("email");
                if (string.IsNullOrWhiteSpace(p.Client.Mobile)) missing.Add("mobile number");
                break;

            case Sections.Kyc:
                if (type is null) { missing.Add("client type"); break; }
                if (p.Primary is not { } primary) { missing.Add("date of birth and demo PAN"); break; }
                if (PanRequired(HolderRoles.Primary, type) && !IsValidPan(primary.PanDemo)) missing.Add("demo PAN");
                var age = Age(primary.DateOfBirth, today);
                if (type == ClientTypes.Minor && age >= AdultAge) missing.Add("a date of birth under 18 (a minor's account is for someone under 18)");
                if (type != ClientTypes.Minor && age < AdultAge) missing.Add("a date of birth showing you are 18 or older");
                if (type == ClientTypes.Joint && p.Client.HoldingMode is not (HoldingModes.Jointly or HoldingModes.AnyoneOrSurvivor)) missing.Add("mode of holding");
                break;

            case Sections.Personal:
                if (p.Personal is not { } d) { missing.Add("personal details"); break; }
                if (string.IsNullOrWhiteSpace(d.FatherOrSpouseName)) missing.Add("father's or spouse's name");
                if (string.IsNullOrWhiteSpace(d.Occupation)) missing.Add("occupation");
                if (string.IsNullOrWhiteSpace(d.AnnualIncomeBand)) missing.Add("income band");
                if (type != ClientTypes.Nri && (string.IsNullOrWhiteSpace(d.AddressLine1) || string.IsNullOrWhiteSpace(d.City)
                    || string.IsNullOrWhiteSpace(d.State) || string.IsNullOrWhiteSpace(d.Pincode)))
                    missing.Add("address in India");
                break;

            case Sections.JointHolders:
                var joint = p.JointHolders.ToList();
                if (joint.Count == 0) { missing.Add("at least one joint holder"); break; }
                foreach (var h in joint)
                {
                    var who = h.HolderRole == HolderRoles.Second ? "second holder" : "third holder";
                    if (Age(h.DateOfBirth, today) < AdultAge) missing.Add($"{who}: must be 18 or older");
                    if (!IsValidPan(h.PanDemo)) missing.Add($"{who}: demo PAN");
                    if (string.IsNullOrWhiteSpace(h.RelationshipToPrimary)) missing.Add($"{who}: relationship");
                }
                var pans = p.Holders.Select(h => h.PanDemo).Where(x => x is not null).ToList();
                if (pans.Count != pans.Distinct().Count()) missing.Add("each holder needs a different PAN");
                break;

            case Sections.Nri:
                if (p.Nri is not { } nri) { missing.Add("NRE/NRO details"); break; }
                if (string.IsNullOrWhiteSpace(nri.CountryOfResidence) || nri.CountryOfResidence.Trim().Equals("India", StringComparison.OrdinalIgnoreCase))
                    missing.Add("country of residence outside India");
                if (string.IsNullOrWhiteSpace(nri.OverseasAddress) || string.IsNullOrWhiteSpace(nri.OverseasCity)) missing.Add("overseas address");
                if (string.IsNullOrWhiteSpace(nri.PassportNumberDemo)) missing.Add("demo passport number");
                break;

            case Sections.Guardian:
                if (p.Guardian is not { } g) { missing.Add("guardian details"); break; }
                if (Age(g.DateOfBirth, today) < AdultAge) missing.Add("guardian: must be 18 or older");
                if (!IsValidPan(g.PanDemo)) missing.Add("guardian: demo PAN");
                if (!Relationships.Guardian.Contains(g.RelationshipToPrimary)) missing.Add("guardian: relationship");
                break;

            case Sections.Nominees:
                if (p.Onboarding.NomineeDecision is null) { missing.Add("add a nominee or choose to opt out"); break; }
                if (p.Onboarding.NomineeDecision == NomineeDecisions.OptOut) break;
                if (p.Nominees.Count == 0) missing.Add("at least one nominee (or opt out)");
                else if (p.Nominees.Sum(n => n.SharePercent) != 100) missing.Add($"nominee shares add up to {p.Nominees.Sum(n => n.SharePercent):0.##}%, not 100%");
                foreach (var n in p.Nominees.Where(n => Age(n.DateOfBirth, today) < AdultAge && string.IsNullOrWhiteSpace(n.GuardianName)))
                    missing.Add($"a guardian for {n.FullName}, who is under 18");
                break;

            case Sections.Bank:
                if (p.Bank is not { } bank) { missing.Add("bank account"); break; }
                if (!AllowedBankAccountTypes(type).Contains(bank.AccountType))
                    missing.Add($"an account type allowed for {ClientTypes.Label(type)} clients ({string.Join(" or ", AllowedBankAccountTypes(type))})");
                else if (type == ClientTypes.Nri && p.Nri is { } n2 && bank.AccountType != n2.NriAccountType)
                    missing.Add($"a bank account of the same type as your NRI details ({n2.NriAccountType})");
                break;

            case Sections.Documents:
                foreach (var doc in RequiredDocuments(type))
                {
                    var uploaded = p.Document(doc);
                    if (uploaded is null) missing.Add(DocumentTypes.Label(doc));
                    else if (uploaded.ReviewStatus == DocumentReviewStatuses.Rejected) missing.Add($"a new {DocumentTypes.Label(doc).ToLowerInvariant()} (the last one was rejected)");
                }
                break;
        }
        return missing;
    }

    public static bool IsComplete(ClientProfile p, string section, DateTime today) => Missing(p, section, today).Count == 0;

    /// <summary>Completeness of every section, in onboarding order.</summary>
    public static List<SectionState> Evaluate(ClientProfile p, DateTime today) =>
        Sections.All.Select(s => new SectionState(
            s,
            Applies(s, p.Client.ClientType),
            Missing(p, s, today),
            p.Section(s))).ToList();

    /// <summary>The seven onboarding steps and whether each is done (step 7, review, is done once submitted).</summary>
    public static List<StepState> Steps(ClientProfile p, DateTime today)
    {
        var sections = Evaluate(p, today);
        bool Done(int step) => sections.Where(s => s.Applies && Models.Sections.StepOf(s.Code) == step).All(s => s.IsComplete);
        var submitted = p.Onboarding.SubmittedAt is not null && p.Onboarding.Status is not (OnboardingStatuses.NotStarted or OnboardingStatuses.InProgress);
        return
        [
            new(1, "Registration", Done(1)),
            new(2, "KYC", Done(2)),
            new(3, "Personal details", Done(3) && Done(2)),
            new(4, "Nominees", p.Client.ClientType == ClientTypes.Minor || (Done(4) && p.Client.ClientType is not null)),
            new(5, "Bank account", Done(5)),
            new(6, "Documents", Done(6) && p.Client.ClientType is not null),
            new(7, "Review and submit", submitted && p.Onboarding.Status != OnboardingStatuses.ChangesRequested),
        ];
    }
}

public record SectionState(string Code, bool Applies, IReadOnlyList<string> MissingItems, SectionReview Review)
{
    public bool IsComplete => !Applies || MissingItems.Count == 0;
    public string Label => Sections.Label(Code);
}

public record StepState(int Number, string Title, bool IsComplete);
