using AIWealthSimulator.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

public interface IVerificationService
{
    Task<ServiceResult> StartReviewAsync(int clientId, int adminId);
    Task<ServiceResult> ReviewSectionAsync(int clientId, string section, bool verified, string? remarks, int adminId);
    Task<ServiceResult> ReviewDocumentAsync(int clientId, int documentId, bool accepted, string? remarks, int adminId);
    /// <summary>Sends the application back to the client with the sections marked "changes required".</summary>
    Task<ServiceResult> RequestChangesAsync(int clientId, string? remarks, int adminId);
    /// <summary>Carries on reviewing after operations fixed the requested changes itself (by assisted edits).</summary>
    Task<ServiceResult> ResumeReviewAsync(int clientId, int adminId);
    Task<ServiceResult> VerifyClientAsync(int clientId, string? remarks, int adminId);
    Task<ServiceResult> MarkInvestmentReadyAsync(int clientId, string notes, int adminId);
    Task<ServiceResult> RejectAsync(int clientId, string reason, int adminId);
    Task<ServiceResult> AddNoteAsync(int clientId, string note, int adminId);
}

/// <summary>
/// The admin side of the workflow (brief §8 and §10). Each action checks the status machine and, where it matters,
/// the server-side readiness check. Nothing here trusts a button: a disabled button only saves the admin a click.
/// Only a signed-in admin can call these (the controller has [Authorize(Roles = "Admin")]); the AI never can.
/// </summary>
public sealed class VerificationService(IClientRepository clients, IOnboardingRepository onboarding, IAdminRepository admin, TimeProvider clock)
    : IVerificationService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateTime Today => IndiaTime.Today(clock);

    public Task<ServiceResult> StartReviewAsync(int clientId, int adminId) =>
        Run(clientId, async p =>
        {
            if (p.Onboarding.Status != OnboardingStatuses.SubmittedForVerification) return "Only a submitted application can be taken into review.";
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.VerificationInProgress, adminId, null));
            return null;
        });

    public Task<ServiceResult> ReviewSectionAsync(int clientId, string section, bool verified, string? remarks, int adminId) =>
        Run(clientId, async p =>
        {
            if (!Sections.All.Contains(section)) return "Unknown section.";
            if (!ReviewableStatus(p.Onboarding.Status)) return $"Sections can't be reviewed while the application is '{OnboardingStatuses.Label(p.Onboarding.Status)}'.";
            if (!OnboardingRequirements.Applies(section, p.Client.ClientType)) return $"{Sections.Label(section)} doesn't apply to this client type.";
            remarks = Clean(remarks);

            if (verified)
            {
                // An admin can't mark incomplete or unconfirmed information as verified to skip onboarding (brief §9).
                var missing = OnboardingRequirements.Missing(p, section, Today);
                if (missing.Count > 0) return $"{Sections.Label(section)} can't be verified yet. Missing: {string.Join("; ", missing)}.";
                if (p.Section(section).AwaitingClientConfirmation) return $"The client hasn't confirmed the change operations made to {Sections.Label(section).ToLowerInvariant()} yet.";
                if (section == Sections.Documents)
                {
                    var pending = OnboardingRequirements.RequiredDocuments(p.Client.ClientType)
                        .Where(d => p.Document(d)?.ReviewStatus != DocumentReviewStatuses.Accepted).Select(DocumentTypes.Label).ToList();
                    if (pending.Count > 0) return "Accept each mandatory document first: " + string.Join(", ", pending) + ".";
                }
            }
            else if (remarks is null) return "Say what the client needs to change. The remark is shown to them.";

            // The first review of a submitted application moves it into review, in the same transaction.
            var move = p.Onboarding.Status == OnboardingStatuses.SubmittedForVerification ? Move(p, OnboardingStatuses.VerificationInProgress, adminId, null) : null;
            await onboarding.ReviewSectionAsync(new SectionReviewUpdate(clientId, section, verified ? ReviewStatuses.Verified : ReviewStatuses.ChangesRequired,
                remarks, adminId, Now, move));
            return null;
        });

    public Task<ServiceResult> ReviewDocumentAsync(int clientId, int documentId, bool accepted, string? remarks, int adminId) =>
        Run(clientId, async p =>
        {
            if (!ReviewableStatus(p.Onboarding.Status)) return $"Documents can't be reviewed while the application is '{OnboardingStatuses.Label(p.Onboarding.Status)}'.";
            var doc = p.Documents.FirstOrDefault(d => d.DocumentId == documentId);
            if (doc is null) return "That document was not found or has been replaced.";
            remarks = Clean(remarks);
            if (!accepted && remarks is null) return "Say why the document is rejected. The remark is shown to the client.";

            if (p.Onboarding.Status == OnboardingStatuses.SubmittedForVerification)
                await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.VerificationInProgress, adminId, null));
            await onboarding.ReviewDocumentAsync(new DocumentReviewUpdate(clientId, documentId,
                accepted ? DocumentReviewStatuses.Accepted : DocumentReviewStatuses.Rejected, remarks, adminId, Now));
            // A rejected document needs the whole documents section changed.
            if (!accepted)
                await onboarding.ReviewSectionAsync(new SectionReviewUpdate(clientId, Sections.Documents, ReviewStatuses.ChangesRequired,
                    $"{DocumentTypes.Label(doc.DocumentType)}: {remarks}", adminId, Now));
            return null;
        });

    public Task<ServiceResult> RequestChangesAsync(int clientId, string? remarks, int adminId) =>
        Run(clientId, async p =>
        {
            if (p.Onboarding.Status is not (OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress))
                return "Corrections can be requested only while the application is submitted or in review.";
            var flagged = OnboardingRequirements.ApplicableSections(p.Client.ClientType)
                .Where(s => p.Section(s).ReviewStatus == ReviewStatuses.ChangesRequired).Select(Sections.Label).ToList();
            if (flagged.Count == 0) return "Mark at least one section as \"changes required\", with a remark, before sending the application back.";
            var summary = Clean(remarks) ?? $"{flagged.Count} correction{(flagged.Count == 1 ? "" : "s")} needed: {string.Join(", ", flagged)}.";
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.ChangesRequested, adminId, summary));
            return null;
        });

    public Task<ServiceResult> ResumeReviewAsync(int clientId, int adminId) =>
        Run(clientId, async p =>
        {
            if (p.Onboarding.Status != OnboardingStatuses.ChangesRequested) return "Only an application waiting for changes can be taken back into review.";
            var open = OnboardingRequirements.ApplicableSections(p.Client.ClientType)
                .Where(s => p.Section(s).ReviewStatus == ReviewStatuses.ChangesRequired).Select(Sections.Label).ToList();
            if (open.Count > 0) return "These sections still need changes: " + string.Join(", ", open) + ". Fix them with Assist Client, or wait for the client.";
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.VerificationInProgress, adminId, "Corrections made by operations; review resumed."));
            return null;
        });

    public Task<ServiceResult> VerifyClientAsync(int clientId, string? remarks, int adminId) =>
        Run(clientId, async p =>
        {
            var readiness = ReadinessService.Evaluate(p, Today);
            if (p.Onboarding.Status != OnboardingStatuses.VerificationInProgress)
                return $"Only an application in review can be verified. This one is '{OnboardingStatuses.Label(p.Onboarding.Status)}'.";
            if (!readiness.CanVerify)
                return "Not ready to verify: " + string.Join(" ", readiness.Unmet.Where(c => c.Code != "Status").Select(c => $"{c.Label}: {c.Detail}"));
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.Verified, adminId, Clean(remarks) ?? "All sections verified."));
            return null;
        });

    public Task<ServiceResult> MarkInvestmentReadyAsync(int clientId, string notes, int adminId) =>
        Run(clientId, async p =>
        {
            notes = Clean(notes) ?? "";
            if (notes.Length < 5) return "Add verification notes (at least 5 characters). They are kept with the approval.";
            // Re-checked here, on the server, at the moment of approval (brief §10). The status update itself only
            // succeeds if the status is still Verified, so a correction saved a second earlier blocks it.
            var readiness = ReadinessService.Evaluate(p, Today);
            if (!readiness.CanMarkInvestmentReady)
                return "Not ready: " + string.Join(" ", readiness.Unmet.Select(c => $"{c.Label}: {c.Detail}"));
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.InvestmentReady, adminId, notes));
            return null;
        });

    public Task<ServiceResult> RejectAsync(int clientId, string reason, int adminId) =>
        Run(clientId, async p =>
        {
            reason = Clean(reason) ?? "";
            if (reason.Length < 10) return "Give the reason for rejecting (at least 10 characters). It is shown to the client.";
            if (!OnboardingStatusMachine.CanMove(p.Onboarding.Status, OnboardingStatuses.Rejected))
                return $"An application that is '{OnboardingStatuses.Label(p.Onboarding.Status)}' can't be rejected.";
            await onboarding.ChangeStatusAsync(Move(p, OnboardingStatuses.Rejected, adminId, reason));
            return null;
        });

    public async Task<ServiceResult> AddNoteAsync(int clientId, string note, int adminId)
    {
        note = Clean(note) ?? "";
        if (note.Length < 3) return ServiceResult.Fail("Write a note first.");
        if (await clients.GetProfileAsync(clientId) is null) return ServiceResult.Fail("Client not found.");
        await admin.AddActivityAsync(new AdminActivity { AdminUserId = adminId, ClientId = clientId, Action = AdminActions.Note, Details = note, CreatedAt = Now });
        return ServiceResult.Ok;
    }

    private async Task<ServiceResult> Run(int clientId, Func<ClientProfile, Task<string?>> action)
    {
        var p = await clients.GetProfileAsync(clientId);
        if (p is null) return ServiceResult.Fail("Client not found.");
        try
        {
            var error = await action(p);
            return error is null ? ServiceResult.Ok : ServiceResult.Fail(error);
        }
        catch (BusinessRuleException ex) { return ServiceResult.Fail(ex.Message); }
    }

    private StatusChange Move(ClientProfile p, string to, int adminId, string? remarks)
    {
        OnboardingStatusMachine.EnsureCanMove(p.Onboarding.Status, to);
        return new StatusChange(p.ClientId, p.Onboarding.Status, to, adminId, EditorRoles.Admin, Now, remarks);
    }

    private static bool ReviewableStatus(string status) =>
        status is OnboardingStatuses.SubmittedForVerification or OnboardingStatuses.VerificationInProgress or OnboardingStatuses.ChangesRequested;

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
