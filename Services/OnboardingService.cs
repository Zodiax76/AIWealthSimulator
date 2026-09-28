using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

/// <summary>Who is changing onboarding data: the client themselves, or an admin assisting them (with a reason).</summary>
public record Editor(int UserId, string Role, string? Reason = null, bool RequireConfirmation = false)
{
    public bool IsAdmin => Role == EditorRoles.Admin;
    public static Editor Client(int userId) => new(userId, EditorRoles.Client);
    public static Editor Admin(int userId, string reason, bool requireConfirmation) => new(userId, EditorRoles.Admin, reason?.Trim(), requireConfirmation);
}

public interface IOnboardingService
{
    Task<ClientProfile?> GetProfileAsync(int clientId);
    Task<ServiceResult> SaveKycAsync(int clientId, KycInput input, Editor editor);
    Task<ServiceResult> SavePersonalAsync(int clientId, PersonalInput input, Editor editor);
    Task<ServiceResult> SaveHolderAsync(int clientId, HolderInput input, Editor editor);
    Task<ServiceResult> RemoveHolderAsync(int clientId, string holderRole, Editor editor);
    Task<ServiceResult> SaveNriAsync(int clientId, NriInput input, Editor editor);
    Task<ServiceResult> SaveNomineeAsync(int clientId, NomineeInput input, Editor editor);
    Task<ServiceResult> RemoveNomineeAsync(int clientId, int nomineeId, Editor editor);
    Task<ServiceResult> OptOutOfNominationAsync(int clientId, Editor editor);
    Task<ServiceResult> SaveBankAsync(int clientId, BankInput input, Editor editor);
    Task<ServiceResult> UploadDocumentAsync(int clientId, string documentType, string fileName, byte[] content, Editor editor);
    Task<ServiceResult> SaveRegistrationAsync(int clientId, string fullName, string mobile, Editor editor);
    /// <summary>Step 7: the client submits (or resubmits after corrections) for verification.</summary>
    Task<ServiceResult> SubmitAsync(int clientId, int userId);
    Task<ServiceResult> RespondToAssistanceAsync(int clientId, Guid batchId, bool confirmed, string? comment, int userId);
    ReadinessResult Readiness(ClientProfile profile);
}

/// <summary>
/// Onboarding steps 2 to 7. Clients and admins use the same methods, so an assisted edit gets exactly the same checks
/// as the client's own. For an admin (brief §9) every change is compared field by field with what was there before,
/// and the old and new values, the reason and the admin are saved in the same transaction as the change.
/// </summary>
public sealed class OnboardingService(IClientRepository clients, IOnboardingRepository onboarding, TimeProvider clock) : IOnboardingService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateTime Today => IndiaTime.Today(clock);

    public Task<ClientProfile?> GetProfileAsync(int clientId) => clients.GetProfileAsync(clientId);

    public ReadinessResult Readiness(ClientProfile profile) => ReadinessService.Evaluate(profile, Today);

    public Task<ServiceResult> SaveRegistrationAsync(int clientId, string fullName, string mobile, Editor editor) =>
        EditAsync(clientId, Sections.Registration, editor, async (p, edit) =>
        {
            fullName = fullName.Trim();
            mobile = mobile.Trim();
            if (fullName.Length < 3) return "Enter the full name.";
            if (mobile.Length != 10 || mobile[0] < '6' || !mobile.All(char.IsAsciiDigit)) return "Enter a 10-digit Indian mobile number.";
            await clients.SaveRegistrationAsync(clientId, fullName, mobile, edit(Changes(("Full name", p.Client.FullName, fullName), ("Mobile", p.Client.Mobile, mobile))));
            return null;
        });

    public Task<ServiceResult> SaveKycAsync(int clientId, KycInput input, Editor editor) =>
        EditAsync(clientId, Sections.Kyc, editor, async (p, edit) =>
        {
            if (!ClientTypes.All.Contains(input.ClientType)) return "Choose a client type.";
            if (input.DateOfBirth is not { } dob) return "Enter the date of birth.";
            if (dob.Date > Today) return "The date of birth can't be in the future.";
            var age = OnboardingRequirements.Age(dob, Today);
            if (input.ClientType == ClientTypes.Minor && age >= OnboardingRequirements.AdultAge)
                return "A Minor account is for someone under 18. Choose Individual instead.";
            if (input.ClientType != ClientTypes.Minor && age < OnboardingRequirements.AdultAge)
                return "You must be 18 or older. For a child, choose the Minor client type (a guardian then operates the account).";
            if (age > 120) return "Check the date of birth.";

            var pan = NormalisePan(input.PanDemo);
            if (OnboardingRequirements.PanRequired(HolderRoles.Primary, input.ClientType) && pan is null) return "Enter a demo PAN.";
            if (pan is not null && !OnboardingRequirements.IsValidPan(pan)) return "A demo PAN looks like ABCDE1234F.";
            if (pan is not null && p.Holders.Any(h => h.HolderRole != HolderRoles.Primary && h.PanDemo == pan))
                return "This PAN already belongs to another holder on this account.";

            var mode = input.ClientType == ClientTypes.Joint ? input.HoldingMode : HoldingModes.Single;
            if (input.ClientType == ClientTypes.Joint && mode is not (HoldingModes.Jointly or HoldingModes.AnyoneOrSurvivor))
                return "Choose how the joint account is held.";

            var old = p.Primary;
            var holder = new ClientHolder
            {
                HolderRole = HolderRoles.Primary, FullName = input.FullName.Trim(), DateOfBirth = dob.Date, Gender = input.Gender, PanDemo = pan,
            };
            var changes = Changes(
                ("Client type", ClientTypes.Label(p.Client.ClientType), ClientTypes.Label(input.ClientType)),
                ("Mode of holding", HoldingModes.Label(p.Client.HoldingMode), HoldingModes.Label(mode)),
                ("Name as on PAN", old?.FullName, holder.FullName),
                ("Date of birth", D(old?.DateOfBirth), D(holder.DateOfBirth)),
                ("Gender", old?.Gender, holder.Gender),
                ("Demo PAN", old?.PanDemo, pan));
            await clients.SaveKycAsync(clientId, new KycUpdate(input.ClientType, mode!, holder, OnboardingRequirements.SectionApplies(input.ClientType)), edit(changes));
            return null;
        });

    public Task<ServiceResult> SavePersonalAsync(int clientId, PersonalInput input, Editor editor) =>
        EditAsync(clientId, Sections.Personal, editor, async (p, edit) =>
        {
            var nri = p.Client.ClientType == ClientTypes.Nri;
            var address = new[] { input.AddressLine1, input.City, input.State, input.Pincode };
            if (!nri && address.Any(string.IsNullOrWhiteSpace)) return "Enter your full address in India: line 1, city, state and PIN code.";
            if (nri && address.Any(a => !string.IsNullOrWhiteSpace(a)) && address.Any(string.IsNullOrWhiteSpace))
                return "Either leave the Indian address empty or fill in line 1, city, state and PIN code.";
            if (nri && input.TaxResidency != "Abroad") return "An NRE/NRO client is tax resident abroad. Choose Abroad.";

            var d = new ClientPersonalDetails
            {
                FatherOrSpouseName = input.FatherOrSpouseName.Trim(), Occupation = input.Occupation, AnnualIncomeBand = input.AnnualIncomeBand,
                AddressLine1 = Clean(input.AddressLine1), AddressLine2 = Clean(input.AddressLine2), City = Clean(input.City),
                State = Clean(input.State), Pincode = Clean(input.Pincode), TaxResidency = input.TaxResidency,
            };
            var o = p.Personal;
            var changes = Changes(
                ("Father's or spouse's name", o?.FatherOrSpouseName, d.FatherOrSpouseName), ("Occupation", o?.Occupation, d.Occupation),
                ("Income band", o?.AnnualIncomeBand, d.AnnualIncomeBand), ("Address line 1", o?.AddressLine1, d.AddressLine1),
                ("Address line 2", o?.AddressLine2, d.AddressLine2), ("City", o?.City, d.City), ("State", o?.State, d.State),
                ("PIN code", o?.Pincode, d.Pincode), ("Tax residency", o?.TaxResidency, d.TaxResidency));
            await clients.SavePersonalAsync(clientId, d, edit(changes));
            return null;
        });

    public Task<ServiceResult> SaveHolderAsync(int clientId, HolderInput input, Editor editor)
    {
        var section = input.HolderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders;
        return EditAsync(clientId, section, editor, async (p, edit) =>
        {
            if (!OnboardingRequirements.Applies(section, p.Client.ClientType))
                return input.HolderRole == HolderRoles.Guardian ? "Only a Minor account has a guardian." : "Only a Joint account has joint holders.";
            if (input.HolderRole == HolderRoles.Third && p.Holders.All(h => h.HolderRole != HolderRoles.Second))
                return "Add the second holder first.";
            if (input.DateOfBirth is not { } dob || dob.Date > Today) return "Enter a valid date of birth.";
            if (OnboardingRequirements.Age(dob, Today) < OnboardingRequirements.AdultAge)
                return input.HolderRole == HolderRoles.Guardian ? "The guardian must be 18 or older." : "Each joint holder must be 18 or older.";
            if (input.HolderRole == HolderRoles.Guardian && !Relationships.Guardian.Contains(input.RelationshipToPrimary))
                return "The guardian must be the father, the mother or a court-appointed guardian.";
            if (input.HolderRole != HolderRoles.Guardian && !Relationships.JointHolder.Contains(input.RelationshipToPrimary))
                return "Choose the relationship to the primary holder.";
            var pan = NormalisePan(input.PanDemo);
            if (pan is null || !OnboardingRequirements.IsValidPan(pan)) return "Enter a demo PAN like ABCDE1234F.";
            if (p.Holders.Any(h => h.HolderRole != input.HolderRole && h.PanDemo == pan)) return "Each person on the account needs a different PAN.";

            var old = p.Holders.FirstOrDefault(h => h.HolderRole == input.HolderRole);
            var holder = new ClientHolder
            {
                HolderRole = input.HolderRole, FullName = input.FullName.Trim(), DateOfBirth = dob.Date, Gender = input.Gender, PanDemo = pan,
                RelationshipToPrimary = input.RelationshipToPrimary, Mobile = Clean(input.Mobile), Email = Clean(input.Email)?.ToLowerInvariant(),
            };
            var who = HolderLabel(input.HolderRole);
            var changes = Changes(
                ($"{who}: name", old?.FullName, holder.FullName), ($"{who}: date of birth", D(old?.DateOfBirth), D(holder.DateOfBirth)),
                ($"{who}: gender", old?.Gender, holder.Gender), ($"{who}: demo PAN", old?.PanDemo, holder.PanDemo),
                ($"{who}: relationship", old?.RelationshipToPrimary, holder.RelationshipToPrimary),
                ($"{who}: mobile", old?.Mobile, holder.Mobile), ($"{who}: email", old?.Email, holder.Email));
            await clients.SaveHolderAsync(clientId, holder, edit(changes));
            return null;
        });
    }

    public Task<ServiceResult> RemoveHolderAsync(int clientId, string holderRole, Editor editor) =>
        EditAsync(clientId, holderRole == HolderRoles.Guardian ? Sections.Guardian : Sections.JointHolders, editor, async (p, edit) =>
        {
            if (holderRole is not (HolderRoles.Second or HolderRoles.Third or HolderRoles.Guardian)) return "That holder can't be removed.";
            var old = p.Holders.FirstOrDefault(h => h.HolderRole == holderRole);
            if (old is null) return "That holder isn't on the account.";
            await clients.RemoveHolderAsync(clientId, holderRole, edit(Changes(($"{HolderLabel(holderRole)} removed", old.FullName, null))));
            return null;
        });

    public Task<ServiceResult> SaveNriAsync(int clientId, NriInput input, Editor editor) =>
        EditAsync(clientId, Sections.Nri, editor, async (p, edit) =>
        {
            if (p.Client.ClientType != ClientTypes.Nri) return "Only an NRE/NRO account has NRI details.";
            if (input.CountryOfResidence.Trim().Equals("India", StringComparison.OrdinalIgnoreCase)) return "The country of residence must be outside India.";
            if (input.NriAccountType is not ("NRE" or "NRO")) return "Choose NRE or NRO.";
            var d = new ClientNriDetails
            {
                NriAccountType = input.NriAccountType, CountryOfResidence = input.CountryOfResidence.Trim(), OverseasAddress = input.OverseasAddress.Trim(),
                OverseasCity = input.OverseasCity.Trim(), PassportNumberDemo = input.PassportNumberDemo.Trim().ToUpperInvariant(),
            };
            var o = p.Nri;
            var changes = Changes(("Account type", o?.NriAccountType, d.NriAccountType), ("Country of residence", o?.CountryOfResidence, d.CountryOfResidence),
                ("Overseas address", o?.OverseasAddress, d.OverseasAddress), ("Overseas city", o?.OverseasCity, d.OverseasCity),
                ("Demo passport number", o?.PassportNumberDemo, d.PassportNumberDemo));
            await clients.SaveNriAsync(clientId, d, edit(changes));
            return null;
        });

    public Task<ServiceResult> SaveNomineeAsync(int clientId, NomineeInput input, Editor editor) =>
        EditAsync(clientId, Sections.Nominees, editor, async (p, edit) =>
        {
            if (p.Client.ClientType == ClientTypes.Minor) return "Nomination isn't allowed on a minor's account.";
            if (p.Client.ClientType is null) return "Choose your client type at step 2 first.";
            var old = input.NomineeId == 0 ? null : p.Nominees.FirstOrDefault(n => n.NomineeId == input.NomineeId);
            if (input.NomineeId != 0 && old is null) return "That nominee was not found.";
            if (old is null && p.Nominees.Count >= OnboardingRequirements.MaxNominees) return $"You can add up to {OnboardingRequirements.MaxNominees} nominees.";
            if (input.DateOfBirth is not { } dob || dob.Date > Today) return "Enter a valid date of birth.";
            var minor = OnboardingRequirements.Age(dob, Today) < OnboardingRequirements.AdultAge;
            if (minor && string.IsNullOrWhiteSpace(input.GuardianName)) return "This nominee is under 18, so enter a guardian's name.";
            var others = p.Nominees.Where(n => n.NomineeId != input.NomineeId).Sum(n => n.SharePercent);
            if (others + input.SharePercent > 100)
                return $"The shares can't add up to more than 100%. The other nominees already have {others:0.##}%, so this one can have at most {100 - others:0.##}%.";

            var n = new Nominee
            {
                NomineeId = input.NomineeId, FullName = input.FullName.Trim(), Relationship = input.Relationship, DateOfBirth = dob.Date,
                SharePercent = Math.Round(input.SharePercent, 2), GuardianName = minor ? input.GuardianName?.Trim() : null,
            };
            var label = $"Nominee {n.FullName}";
            var changes = Changes(($"{label}: name", old?.FullName, n.FullName), ($"{label}: relationship", old?.Relationship, n.Relationship),
                ($"{label}: date of birth", D(old?.DateOfBirth), D(n.DateOfBirth)), ($"{label}: share", P(old?.SharePercent), P(n.SharePercent)),
                ($"{label}: guardian", old?.GuardianName, n.GuardianName));
            await clients.SaveNomineeAsync(clientId, n, edit(changes));
            return null;
        });

    public Task<ServiceResult> RemoveNomineeAsync(int clientId, int nomineeId, Editor editor) =>
        EditAsync(clientId, Sections.Nominees, editor, async (p, edit) =>
        {
            var old = p.Nominees.FirstOrDefault(n => n.NomineeId == nomineeId);
            if (old is null) return "That nominee was not found.";
            await clients.RemoveNomineeAsync(clientId, nomineeId, edit(Changes(("Nominee removed", $"{old.FullName} ({P(old.SharePercent)})", null))));
            return null;
        });

    public Task<ServiceResult> OptOutOfNominationAsync(int clientId, Editor editor) =>
        EditAsync(clientId, Sections.Nominees, editor, async (p, edit) =>
        {
            if (p.Client.ClientType == ClientTypes.Minor) return "Nomination doesn't apply to a minor's account.";
            var before = p.Onboarding.NomineeDecision == NomineeDecisions.OptOut ? "Opted out"
                : p.Nominees.Count == 0 ? null : string.Join(", ", p.Nominees.Select(n => $"{n.FullName} {P(n.SharePercent)}"));
            await clients.SetNomineeDecisionAsync(clientId, NomineeDecisions.OptOut, edit(Changes(("Nomination", before, "Opted out"))));
            return null;
        });

    public Task<ServiceResult> SaveBankAsync(int clientId, BankInput input, Editor editor) =>
        EditAsync(clientId, Sections.Bank, editor, async (p, edit) =>
        {
            if (p.Client.ClientType is null) return "Choose your client type at step 2 first.";
            var allowed = OnboardingRequirements.AllowedBankAccountTypes(p.Client.ClientType);
            if (!allowed.Contains(input.AccountType)) return $"{ClientTypes.Label(p.Client.ClientType)} clients need a {string.Join(" or ", allowed)} account.";
            if (p.Client.ClientType == ClientTypes.Nri && p.Nri is { } nri && input.AccountType != nri.NriAccountType)
                return $"Your NRI details say {nri.NriAccountType}, so the bank account must be {nri.NriAccountType} too.";
            var number = input.AccountNumber.Trim();
            if (number.Length < 9 || !number.All(char.IsAsciiDigit)) return "A demo account number is 9 to 18 digits.";

            var b = new BankDetails
            {
                AccountHolderName = input.AccountHolderName.Trim(), BankName = input.BankName.Trim(), AccountNumberLast4 = number[^4..],
                Ifsc = input.Ifsc.Trim().ToUpperInvariant(), AccountType = input.AccountType,
            };
            var o = p.Bank;
            // Account numbers are logged masked: only the last 4 digits are ever kept.
            var changes = Changes(("Account holder", o?.AccountHolderName, b.AccountHolderName), ("Bank", o?.BankName, b.BankName),
                ("Account number", o?.MaskedAccountNumber, b.MaskedAccountNumber), ("IFSC", o?.Ifsc, b.Ifsc), ("Account type", o?.AccountType, b.AccountType));
            await clients.SaveBankAsync(clientId, b, edit(changes));
            return null;
        });

    public Task<ServiceResult> UploadDocumentAsync(int clientId, string documentType, string fileName, byte[] content, Editor editor) =>
        EditAsync(clientId, Sections.Documents, editor, async (p, edit) =>
        {
            if (p.Client.ClientType is null) return "Choose your client type at step 2 first; it decides which documents are needed.";
            if (!OnboardingRequirements.AllowedDocuments(p.Client.ClientType).Contains(documentType)) return "That document isn't needed for this account.";
            var (contentType, error) = DocumentValidator.Check(fileName, content);
            if (error is not null) return error;
            var name = DocumentValidator.SafeFileName(fileName);
            var old = p.Document(documentType);
            await clients.AddDocumentAsync(clientId, new NewDocument(documentType, name, contentType!, content),
                edit(Changes((DocumentTypes.Label(documentType), old?.OriginalFileName, name))));
            return null;
        });

    public async Task<ServiceResult> SubmitAsync(int clientId, int userId)
    {
        var p = await clients.GetProfileAsync(clientId);
        if (p is null) return ServiceResult.Fail("Client not found.");
        var status = p.Onboarding.Status;
        if (status is not (OnboardingStatuses.InProgress or OnboardingStatuses.ChangesRequested))
            return ServiceResult.Fail(status is OnboardingStatuses.NotStarted ? "Fill in your details first." : "Your application has already been submitted.");

        var readiness = Readiness(p);
        if (!readiness.AllSectionsComplete)
        {
            var missing = readiness.Sections.Where(s => s.Applies && !s.IsComplete).Select(s => $"{s.Label} ({string.Join("; ", s.MissingItems)})");
            return ServiceResult.Fail("Some details are still missing: " + string.Join(". ", missing) + ".");
        }
        var notFixed = readiness.Sections.Where(s => s.Applies && s.Review.ReviewStatus == ReviewStatuses.ChangesRequired).Select(s => s.Label).ToList();
        if (notFixed.Count > 0) return ServiceResult.Fail("Please make the corrections operations asked for first: " + string.Join(", ", notFixed) + ".");
        if (readiness.Sections.Any(s => s.Applies && s.Review.AwaitingClientConfirmation))
            return ServiceResult.Fail("Please confirm or dispute the change operations made to your details first.");

        try
        {
            await onboarding.ChangeStatusAsync(new StatusChange(clientId, status, OnboardingStatuses.SubmittedForVerification, userId, EditorRoles.Client, Now,
                status == OnboardingStatuses.ChangesRequested ? "Resubmitted after corrections." : null));
            await onboarding.SetCurrentStepAsync(clientId, 7);
            return ServiceResult.Ok;
        }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
    }

    public async Task<ServiceResult> RespondToAssistanceAsync(int clientId, Guid batchId, bool confirmed, string? comment, int userId)
    {
        if (!confirmed && string.IsNullOrWhiteSpace(comment)) return ServiceResult.Fail("Tell operations what is wrong with the change.");
        try
        {
            await onboarding.RespondToAssistanceAsync(new AssistanceResponse(clientId, batchId, confirmed, comment?.Trim(), userId, Now));
            return ServiceResult.Ok;
        }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
    }

    // ---------------- the one path every edit goes through ----------------

    /// <summary>
    /// Loads the profile, checks the editor may change this section now, runs the step's own checks, and saves.
    /// The step returns an error message, or null when it saved. <paramref name="save"/> receives a function that turns
    /// the step's field changes into the <see cref="SectionEdit"/> the repository needs.
    /// </summary>
    private async Task<ServiceResult> EditAsync(int clientId, string section, Editor editor, Func<ClientProfile, Func<IReadOnlyList<FieldChange>, SectionEdit>, Task<string?>> save)
    {
        var p = await clients.GetProfileAsync(clientId);
        if (p is null) return ServiceResult.Fail("Client not found.");
        var status = p.Onboarding.Status;

        StatusChange? move = null;
        if (editor.IsAdmin)
        {
            if (status == OnboardingStatuses.Rejected) return ServiceResult.Fail("This application was rejected, so it can't be changed.");
            if (editor.Reason is not { Length: >= 5 }) return ServiceResult.Fail("Give a reason for the change (at least 5 characters). It is shown to the client and kept in the audit log.");
            if (status == OnboardingStatuses.NotStarted)
                move = new StatusChange(clientId, status, OnboardingStatuses.InProgress, editor.UserId, EditorRoles.Admin, Now, "Started with help from operations.");
            // Correcting details that were already verified sends the account back to review, and pauses investing until then.
            else if (status is OnboardingStatuses.Verified or OnboardingStatuses.InvestmentReady)
                move = new StatusChange(clientId, status, OnboardingStatuses.VerificationInProgress, editor.UserId, EditorRoles.Admin, Now,
                    $"{Sections.Label(section)} corrected after verification; the account must be verified again.");
        }
        else
        {
            if (!OnboardingStatuses.ClientCanEdit(status))
                return ServiceResult.Fail(status switch
                {
                    OnboardingStatuses.Rejected => "Your application was not accepted, so it can't be changed.",
                    OnboardingStatuses.Verified or OnboardingStatuses.InvestmentReady => "Your details are verified. To change them, contact operations.",
                    _ => "Your application is with operations for review, so it can't be changed right now.",
                });
            if (status == OnboardingStatuses.NotStarted)
                move = new StatusChange(clientId, status, OnboardingStatuses.InProgress, editor.UserId, EditorRoles.Client, Now);
        }

        var reached = Math.Min(7, Sections.StepOf(section) + 1);
        string? failure = null;
        var nothingChanged = false;
        SectionEdit Build(IReadOnlyList<FieldChange> changes)
        {
            if (editor.IsAdmin && changes.Count == 0) nothingChanged = true;
            var assistance = editor.IsAdmin ? new AssistanceBatch(Guid.NewGuid(), editor.Reason!, editor.RequireConfirmation, changes) : null;
            return new SectionEdit(editor.UserId, editor.Role, Now, assistance, move, editor.IsAdmin ? null : reached);
        }

        try
        {
            // An assisted save that changes nothing is refused before it reaches the database, so the log only holds real changes.
            failure = await save(p, changes => { var e = Build(changes); if (nothingChanged) throw new NothingChangedException(); return e; });
        }
        catch (NothingChangedException) { return ServiceResult.Fail("Nothing was changed."); }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
        return failure is null ? ServiceResult.Ok : ServiceResult.Fail(failure);
    }

    private sealed class NothingChangedException : Exception;

    /// <summary>The fields whose value actually changed, for the assisted-edit log.</summary>
    private static List<FieldChange> Changes(params (string Field, string? Old, string? New)[] fields) =>
        fields.Where(f => !string.Equals(Normal(f.Old), Normal(f.New), StringComparison.Ordinal))
              .Select(f => new FieldChange(f.Field, Normal(f.Old), Normal(f.New))).ToList();

    private static string? Normal(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    private static string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
    private static string? NormalisePan(string? pan) => string.IsNullOrWhiteSpace(pan) ? null : pan.Trim().ToUpperInvariant();
    private static string? D(DateTime? d) => d?.ToString("dd-MM-yyyy");
    private static string? P(decimal? share) => share is null ? null : $"{share:0.##}%";

    public static string HolderLabel(string role) => role switch
    {
        HolderRoles.Second => "Second holder",
        HolderRoles.Third => "Third holder",
        HolderRoles.Guardian => "Guardian",
        _ => "Primary holder",
    };
}
