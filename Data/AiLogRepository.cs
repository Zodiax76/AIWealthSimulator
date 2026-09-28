using System.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

/// <summary>Every AI request, for audit (dbo.AIAnalysisLogs).</summary>
public sealed class AiLogRepository(IDb db) : IAiLogRepository
{
    public async Task AddAsync(AiLogEntry e, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            INSERT dbo.AIAnalysisLogs (UserId, ClientId, Feature, Mode, ModelName, Question, Answer, ToolsUsed, UnverifiedFigures, DurationMs, CreatedAt)
            VALUES (@UserId, @ClientId, @Feature, @Mode, @Model, @Question, @Answer, @Tools, @Unverified, @Duration, @At);
            """);
        command.AddParam("@UserId", SqlDbType.Int, e.UserId);
        command.AddParam("@ClientId", SqlDbType.Int, e.ClientId);
        command.AddParam("@Feature", SqlDbType.VarChar, e.Feature, 20);
        command.AddParam("@Mode", SqlDbType.VarChar, e.Mode, 12);
        command.AddParam("@Model", SqlDbType.VarChar, WorkflowSql.Truncate(e.ModelName, 60), 60);
        command.AddParam("@Question", SqlDbType.NVarChar, WorkflowSql.Truncate(e.Question, 1000), 1000);
        command.AddParam("@Answer", SqlDbType.NVarChar, e.Answer, -1);
        command.AddParam("@Tools", SqlDbType.VarChar, WorkflowSql.Truncate(e.ToolsUsed, 400), 400);
        command.AddParam("@Unverified", SqlDbType.Int, e.UnverifiedFigures);
        command.AddParam("@Duration", SqlDbType.Int, e.DurationMs);
        command.AddParam("@At", SqlDbType.DateTime2, e.CreatedAt);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<AiLogEntry>> GetRecentAsync(int? clientId, int take = 20, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT TOP (@Take) * FROM dbo.AIAnalysisLogs
            WHERE @ClientId IS NULL OR ClientId = @ClientId
            ORDER BY CreatedAt DESC, AiLogId DESC;
            """);
        command.AddParam("@Take", SqlDbType.Int, take);
        command.AddParam("@ClientId", SqlDbType.Int, clientId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<AiLogEntry>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new AiLogEntry
            {
                AiLogId = r.Long("AiLogId"), UserId = r.Int("UserId"), ClientId = r.IntOrNull("ClientId"), Feature = r.Str("Feature"),
                Mode = r.Str("Mode"), ModelName = r.StrOrNull("ModelName"), Question = r.StrOrNull("Question"), Answer = r.Str("Answer"),
                ToolsUsed = r.StrOrNull("ToolsUsed"), UnverifiedFigures = r.Int("UnverifiedFigures"), DurationMs = r.Int("DurationMs"),
                CreatedAt = r.Date("CreatedAt"),
            });
        }
        return list;
    }
}
