using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>The onboarding workflow: status moves, section and document reviews, history and assisted-edit replies.</summary>
public sealed class OnboardingRepository(IDb db) : IOnboardingRepository
{
    public async Task ChangeStatusAsync(StatusChange change, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await WorkflowSql.ApplyStatusChangeAsync(connection, tx, change, ct);
        await tx.CommitAsync(ct);
    }

    public async Task SetCurrentStepAsync(int clientId, int step, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(
            "UPDATE dbo.ClientOnboarding SET CurrentStep = @Step WHERE ClientId = @ClientId AND CurrentStep < @Step;");
        command.AddParam("@Step", SqlDbType.TinyInt, step);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task ReviewSectionAsync(SectionReviewUpdate u, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        if (u.StatusChange is { } change) await WorkflowSql.ApplyStatusChangeAsync(connection, tx, change, ct);
        await using (var command = connection.Command("""
            UPDATE dbo.OnboardingSectionStatus
            SET ReviewStatus = @Status, ReviewRemarks = @Remarks, ReviewedByUserId = @AdminId, ReviewedAt = @At
            WHERE ClientId = @ClientId AND SectionCode = @Section;
            """, tx))
        {
            command.AddParam("@Status", SqlDbType.VarChar, u.ReviewStatus, 20);
            command.AddParam("@Remarks", SqlDbType.NVarChar, u.Remarks, 500);
            command.AddParam("@AdminId", SqlDbType.Int, u.AdminUserId);
            command.AddParam("@At", SqlDbType.DateTime2, u.At);
            command.AddParam("@ClientId", SqlDbType.Int, u.ClientId);
            command.AddParam("@Section", SqlDbType.VarChar, u.SectionCode, 20);
            await command.ExecuteNonQueryAsync(ct);
        }
        await WorkflowSql.InsertHistoryAsync(connection, tx, u.ClientId, HistoryEvents.SectionReviewed, u.SectionCode, null, u.ReviewStatus,
            u.Remarks, u.AdminUserId, EditorRoles.Admin, u.At, ct);
        await tx.CommitAsync(ct);
    }

    public async Task ReviewDocumentAsync(DocumentReviewUpdate u, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        string type;
        await using (var command = connection.Command("""
            UPDATE dbo.ClientDocuments
            SET ReviewStatus = @Status, ReviewRemarks = @Remarks, ReviewedByUserId = @AdminId, ReviewedAt = @At
            OUTPUT INSERTED.DocumentType
            WHERE DocumentId = @DocumentId AND ClientId = @ClientId AND IsCurrent = 1;
            """, tx))
        {
            command.AddParam("@Status", SqlDbType.VarChar, u.ReviewStatus, 10);
            command.AddParam("@Remarks", SqlDbType.NVarChar, u.Remarks, 500);
            command.AddParam("@AdminId", SqlDbType.Int, u.AdminUserId);
            command.AddParam("@At", SqlDbType.DateTime2, u.At);
            command.AddParam("@DocumentId", SqlDbType.Int, u.DocumentId);
            command.AddParam("@ClientId", SqlDbType.Int, u.ClientId);
            type = await command.ExecuteScalarAsync(ct) as string ?? throw new BusinessRuleException("That document was not found or has been replaced.");
        }
        var remarks = DocumentTypes.Label(type) + (string.IsNullOrWhiteSpace(u.Remarks) ? "" : ": " + u.Remarks);
        await WorkflowSql.InsertHistoryAsync(connection, tx, u.ClientId, HistoryEvents.DocumentReviewed, Sections.Documents, null, u.ReviewStatus,
            remarks, u.AdminUserId, EditorRoles.Admin, u.At, ct);
        await tx.CommitAsync(ct);
    }

    public async Task<List<VerificationEvent>> GetHistoryAsync(int clientId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT h.HistoryId, h.ClientId, h.EventType, h.SectionCode, h.FromStatus, h.ToStatus, h.Remarks, h.ActorRole, h.CreatedAt, u.FullName AS ActorName
            FROM dbo.ClientVerificationHistory h
            JOIN dbo.Users u ON u.UserId = h.ActorUserId
            WHERE h.ClientId = @ClientId
            ORDER BY h.CreatedAt DESC, h.HistoryId DESC;
            """);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<VerificationEvent>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new VerificationEvent
            {
                HistoryId = r.Long("HistoryId"), ClientId = clientId, EventType = r.Str("EventType"), SectionCode = r.StrOrNull("SectionCode"),
                FromStatus = r.StrOrNull("FromStatus"), ToStatus = r.StrOrNull("ToStatus"), Remarks = r.StrOrNull("Remarks"),
                ActorName = r.Str("ActorName"), ActorRole = r.Str("ActorRole"), CreatedAt = r.Date("CreatedAt"),
            });
        }
        return list;
    }

    public async Task<List<AssistanceEntry>> GetAssistanceAsync(int clientId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT l.*, u.FullName AS AdminName
            FROM dbo.AdminAssistanceLog l
            JOIN dbo.Users u ON u.UserId = l.AdminUserId
            WHERE l.ClientId = @ClientId
            ORDER BY l.CreatedAt DESC, l.AssistanceId;
            """);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<AssistanceEntry>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new AssistanceEntry
            {
                AssistanceId = r.Long("AssistanceId"), BatchId = r.Guid("BatchId"), ClientId = clientId, AdminName = r.Str("AdminName"),
                SectionCode = r.Str("SectionCode"), FieldName = r.Str("FieldName"), OldValue = r.StrOrNull("OldValue"), NewValue = r.StrOrNull("NewValue"),
                Reason = r.Str("Reason"), RequiresClientConfirmation = r.Bool("RequiresClientConfirmation"),
                ClientResponse = r.StrOrNull("ClientResponse"), ClientComment = r.StrOrNull("ClientComment"),
                ClientRespondedAt = r.DateOrNull("ClientRespondedAt"), CreatedAt = r.Date("CreatedAt"),
            });
        }
        return list;
    }

    public async Task RespondToAssistanceAsync(AssistanceResponse a, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        string section;
        await using (var command = connection.Command("""
            UPDATE dbo.AdminAssistanceLog
            SET ClientResponse = @Response, ClientComment = @Comment, ClientRespondedAt = @At
            OUTPUT INSERTED.SectionCode
            WHERE BatchId = @BatchId AND ClientId = @ClientId AND RequiresClientConfirmation = 1 AND ClientResponse IS NULL;
            """, tx))
        {
            command.AddParam("@Response", SqlDbType.VarChar, a.Confirmed ? "Confirmed" : "Disputed", 10);
            command.AddParam("@Comment", SqlDbType.NVarChar, a.Comment, 500);
            command.AddParam("@At", SqlDbType.DateTime2, a.At);
            command.AddParam("@BatchId", SqlDbType.UniqueIdentifier, a.BatchId);
            command.AddParam("@ClientId", SqlDbType.Int, a.ClientId);
            section = await command.ExecuteScalarAsync(ct) as string ?? throw new BusinessRuleException("There is nothing waiting for your confirmation.");
        }

        // Confirmed: the section can now be verified. Disputed: it goes back for changes, with the client's comment.
        await using (var command = connection.Command("""
            UPDATE dbo.OnboardingSectionStatus
            SET AwaitingClientConfirmation = CASE WHEN EXISTS (SELECT 1 FROM dbo.AdminAssistanceLog
                                                               WHERE ClientId = @ClientId AND SectionCode = @Section
                                                                 AND RequiresClientConfirmation = 1 AND ClientResponse IS NULL) THEN 1 ELSE 0 END,
                ReviewStatus  = CASE WHEN @Confirmed = 0 THEN 'ChangesRequired' ELSE ReviewStatus END,
                ReviewRemarks = CASE WHEN @Confirmed = 0 THEN @Remarks ELSE ReviewRemarks END
            WHERE ClientId = @ClientId AND SectionCode = @Section;
            """, tx))
        {
            command.AddParam("@ClientId", SqlDbType.Int, a.ClientId);
            command.AddParam("@Section", SqlDbType.VarChar, section, 20);
            command.AddParam("@Confirmed", SqlDbType.Bit, a.Confirmed);
            command.AddParam("@Remarks", SqlDbType.NVarChar, WorkflowSql.Truncate("The client disputed a change made by operations: " + (a.Comment ?? "no comment"), 500), 500);
            await command.ExecuteNonQueryAsync(ct);
        }
        await WorkflowSql.InsertHistoryAsync(connection, tx, a.ClientId, a.Confirmed ? HistoryEvents.ClientConfirmed : HistoryEvents.ClientDisputed,
            section, null, null, a.Comment, a.UserId, EditorRoles.Client, a.At, ct);
        await tx.CommitAsync(ct);
    }
}
