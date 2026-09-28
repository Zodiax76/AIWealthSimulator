using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>
/// The workflow bookkeeping every section save and review needs. Each method takes the open connection and the
/// transaction of the caller, so the data change and its audit trail are committed together or not at all.
/// </summary>
internal static class WorkflowSql
{
    /// <summary>
    /// After a section's data changes: mark it for re-review, record who edited it, log an assisted edit field by
    /// field, apply any status move and remember the furthest step reached.
    /// </summary>
    public static async Task ApplyEditAsync(SqlConnection connection, SqlTransaction tx, int clientId, string section, SectionEdit edit, CancellationToken ct)
    {
        await using (var command = connection.Command("""
            UPDATE dbo.OnboardingSectionStatus
            SET ReviewStatus = CASE WHEN ReviewStatus = 'NotApplicable' THEN 'NotApplicable' ELSE 'PendingReview' END,
                ReviewRemarks = NULL,
                LastEditedByRole = @Role,
                LastEditedByUserId = @UserId,
                LastEditedAt = @At,
                -- A client's own edit replaces anything an admin asked them to confirm.
                AwaitingClientConfirmation = CASE WHEN @Role = 'Client' THEN 0 WHEN @NeedsConfirmation = 1 THEN 1 ELSE AwaitingClientConfirmation END
            WHERE ClientId = @ClientId AND SectionCode = @Section;

            UPDATE dbo.ClientOnboarding
            SET CurrentStep = CASE WHEN @Step IS NOT NULL AND CurrentStep < @Step THEN @Step ELSE CurrentStep END,
                UpdatedAt = @At
            WHERE ClientId = @ClientId;
            """, tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, clientId);
            command.AddParam("@Section", SqlDbType.VarChar, section, 20);
            command.AddParam("@Role", SqlDbType.VarChar, edit.Role, 10);
            command.AddParam("@UserId", SqlDbType.Int, edit.UserId);
            command.AddParam("@At", SqlDbType.DateTime2, edit.At);
            command.AddParam("@NeedsConfirmation", SqlDbType.Bit, edit.Assistance?.RequiresClientConfirmation ?? false);
            command.AddParam("@Step", SqlDbType.TinyInt, edit.ReachedStep);
            await command.ExecuteNonQueryAsync(ct);
        }

        if (edit.Assistance is { } assistance)
        {
            foreach (var change in assistance.Changes)
            {
                await using var log = connection.Command("""
                    INSERT dbo.AdminAssistanceLog (BatchId, ClientId, AdminUserId, SectionCode, FieldName, OldValue, NewValue, Reason, RequiresClientConfirmation, CreatedAt)
                    VALUES (@BatchId, @ClientId, @AdminUserId, @Section, @Field, @Old, @New, @Reason, @NeedsConfirmation, @At);
                    """, tx);
                log.AddParam("@BatchId", SqlDbType.UniqueIdentifier, assistance.BatchId);
                log.AddParam("@ClientId", SqlDbType.Int, clientId);
                log.AddParam("@AdminUserId", SqlDbType.Int, edit.UserId);
                log.AddParam("@Section", SqlDbType.VarChar, section, 20);
                log.AddParam("@Field", SqlDbType.NVarChar, change.Field, 60);
                log.AddParam("@Old", SqlDbType.NVarChar, Truncate(change.OldValue, 400), 400);
                log.AddParam("@New", SqlDbType.NVarChar, Truncate(change.NewValue, 400), 400);
                log.AddParam("@Reason", SqlDbType.NVarChar, assistance.Reason, 500);
                log.AddParam("@NeedsConfirmation", SqlDbType.Bit, assistance.RequiresClientConfirmation);
                log.AddParam("@At", SqlDbType.DateTime2, edit.At);
                await log.ExecuteNonQueryAsync(ct);
            }
            await InsertHistoryAsync(connection, tx, clientId, HistoryEvents.AssistedEdit, section, null, null, assistance.Reason, edit.UserId, EditorRoles.Admin, edit.At, ct);
        }

        if (edit.StatusChange is { } change2) await ApplyStatusChangeAsync(connection, tx, change2, ct);
    }

    /// <summary>
    /// Moves the onboarding status and stamps who did it. The WHERE clause checks the status is still the one the user
    /// saw, so two admins can't both act on the same client: the second gets a <see cref="ConcurrencyException"/>.
    /// </summary>
    public static async Task ApplyStatusChangeAsync(SqlConnection connection, SqlTransaction tx, StatusChange change, CancellationToken ct)
    {
        await using (var command = connection.Command("""
            UPDATE dbo.ClientOnboarding
            SET Status = @To,
                StartedAt   = CASE WHEN @To = 'InProgress' AND StartedAt IS NULL THEN @At ELSE StartedAt END,
                SubmittedAt = CASE WHEN @To = 'SubmittedForVerification' THEN @At ELSE SubmittedAt END,
                -- Going back to review (after a correction) means the account is no longer verified or ready.
                VerifiedAt       = CASE WHEN @To = 'Verified' THEN @At       WHEN @To IN ('VerificationInProgress', 'ChangesRequested') THEN NULL ELSE VerifiedAt END,
                VerifiedByUserId = CASE WHEN @To = 'Verified' THEN @ActorId  WHEN @To IN ('VerificationInProgress', 'ChangesRequested') THEN NULL ELSE VerifiedByUserId END,
                InvestmentReadyAt       = CASE WHEN @To = 'InvestmentReady' THEN @At      WHEN @From = 'InvestmentReady' THEN NULL ELSE InvestmentReadyAt END,
                InvestmentReadyByUserId = CASE WHEN @To = 'InvestmentReady' THEN @ActorId WHEN @From = 'InvestmentReady' THEN NULL ELSE InvestmentReadyByUserId END,
                InvestmentReadyNotes    = CASE WHEN @To = 'InvestmentReady' THEN @Remarks WHEN @From = 'InvestmentReady' THEN NULL ELSE InvestmentReadyNotes END,
                RejectedAt       = CASE WHEN @To = 'Rejected' THEN @At      ELSE RejectedAt END,
                RejectedByUserId = CASE WHEN @To = 'Rejected' THEN @ActorId ELSE RejectedByUserId END,
                RejectionReason  = CASE WHEN @To = 'Rejected' THEN @Remarks ELSE RejectionReason END,
                UpdatedAt = @At
            WHERE ClientId = @ClientId AND Status = @From;
            """, tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, change.ClientId);
            command.AddParam("@From", SqlDbType.VarChar, change.From, 30);
            command.AddParam("@To", SqlDbType.VarChar, change.To, 30);
            command.AddParam("@ActorId", SqlDbType.Int, change.ActorUserId);
            command.AddParam("@Remarks", SqlDbType.NVarChar, change.Remarks, 500);
            command.AddParam("@At", SqlDbType.DateTime2, change.At);
            if (await command.ExecuteNonQueryAsync(ct) == 0)
                throw new ConcurrencyException("This application changed while you were looking at it. Reload the page and try again.");
        }
        await InsertHistoryAsync(connection, tx, change.ClientId, HistoryEvents.StatusChanged, null, change.From, change.To, change.Remarks, change.ActorUserId, change.ActorRole, change.At, ct);
    }

    public static async Task InsertHistoryAsync(SqlConnection connection, SqlTransaction tx, int clientId, string eventType, string? section,
        string? from, string? to, string? remarks, int actorUserId, string actorRole, DateTime at, CancellationToken ct)
    {
        await using var command = connection.Command("""
            INSERT dbo.ClientVerificationHistory (ClientId, EventType, SectionCode, FromStatus, ToStatus, Remarks, ActorUserId, ActorRole, CreatedAt)
            VALUES (@ClientId, @EventType, @Section, @From, @To, @Remarks, @ActorUserId, @ActorRole, @At);
            """, tx);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        command.AddParam("@EventType", SqlDbType.VarChar, eventType, 30);
        command.AddParam("@Section", SqlDbType.VarChar, section, 20);
        command.AddParam("@From", SqlDbType.VarChar, from, 30);
        command.AddParam("@To", SqlDbType.VarChar, to, 30);
        command.AddParam("@Remarks", SqlDbType.NVarChar, Truncate(remarks, 500), 500);
        command.AddParam("@ActorUserId", SqlDbType.Int, actorUserId);
        command.AddParam("@ActorRole", SqlDbType.VarChar, actorRole, 10);
        command.AddParam("@At", SqlDbType.DateTime2, at);
        await command.ExecuteNonQueryAsync(ct);
    }

    public static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
