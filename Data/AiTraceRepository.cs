using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>AI pipeline traces in SQL Server (dbo.AiTraces, dbo.AiTraceStages; script 06). A trace and its stages are
/// written in one transaction, so the AI Laboratory never shows half a request.</summary>
public sealed class AiTraceRepository(IDb db) : IAiTraceRepository
{
    public async Task AddAsync(AiTrace trace, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using (var command = connection.Command("""
            INSERT dbo.AiTraces (TraceId, UserId, ClientId, Feature, Route, Outcome, ModelName, Question, Answer, DurationMs, CreatedAt)
            VALUES (@Id, @User, @Client, @Feature, @Route, @Outcome, @Model, @Question, @Answer, @Duration, @At);
            """, tx))
        {
            command.AddParam("@Id", SqlDbType.UniqueIdentifier, trace.TraceId);
            command.AddParam("@User", SqlDbType.Int, trace.UserId);
            command.AddParam("@Client", SqlDbType.Int, trace.ClientId);
            command.AddParam("@Feature", SqlDbType.VarChar, trace.Feature, 30);
            command.AddParam("@Route", SqlDbType.VarChar, trace.Route, 20);
            command.AddParam("@Outcome", SqlDbType.VarChar, trace.Outcome, 12);
            command.AddParam("@Model", SqlDbType.VarChar, WorkflowSql.Truncate(trace.ModelName, 60), 60);
            command.AddParam("@Question", SqlDbType.NVarChar, WorkflowSql.Truncate(trace.Question, 1000), 1000);
            command.AddParam("@Answer", SqlDbType.NVarChar, trace.Answer, -1);
            command.AddParam("@Duration", SqlDbType.Int, trace.DurationMs);
            command.AddParam("@At", SqlDbType.DateTime2, trace.CreatedAt);
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var s in trace.Stages)
        {
            await using var command = connection.Command("""
                INSERT dbo.AiTraceStages (TraceId, Ordinal, Stage, HookName, Outcome, DurationMs, Detail)
                VALUES (@Id, @Ordinal, @Stage, @Hook, @Outcome, @Duration, @Detail);
                """, tx);
            command.AddParam("@Id", SqlDbType.UniqueIdentifier, trace.TraceId);
            command.AddParam("@Ordinal", SqlDbType.Int, s.Ordinal);
            command.AddParam("@Stage", SqlDbType.VarChar, s.Stage, 12);
            command.AddParam("@Hook", SqlDbType.VarChar, WorkflowSql.Truncate(s.HookName, 40), 40);
            command.AddParam("@Outcome", SqlDbType.VarChar, s.Outcome, 10);
            command.AddParam("@Duration", SqlDbType.Int, s.DurationMs);
            command.AddParam("@Detail", SqlDbType.NVarChar, WorkflowSql.Truncate(s.Detail, 2000), 2000);
            await command.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<List<AiTrace>> GetRecentAsync(int take = 50, string? outcome = null, string? route = null, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            SELECT TOP (@Take) * FROM dbo.AiTraces
            WHERE (@Outcome IS NULL OR Outcome = @Outcome) AND (@Route IS NULL OR Route = @Route)
            ORDER BY CreatedAt DESC, TraceId;
            """);
        command.AddParam("@Take", SqlDbType.Int, take);
        command.AddParam("@Outcome", SqlDbType.VarChar, outcome, 12);
        command.AddParam("@Route", SqlDbType.VarChar, route, 20);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<AiTrace>();
        while (await r.ReadAsync(ct)) list.Add(Read(r));
        return list;
    }

    public async Task<AiTrace?> GetAsync(Guid traceId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        AiTrace? trace = null;
        await using (var command = connection.Command("SELECT * FROM dbo.AiTraces WHERE TraceId = @Id;"))
        {
            command.AddParam("@Id", SqlDbType.UniqueIdentifier, traceId);
            await using var r = await command.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) trace = Read(r);
        }
        if (trace is null) return null;
        await using (var command = connection.Command("SELECT * FROM dbo.AiTraceStages WHERE TraceId = @Id ORDER BY Ordinal;"))
        {
            command.AddParam("@Id", SqlDbType.UniqueIdentifier, traceId);
            await using var r = await command.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                trace.Stages.Add(new AiTraceStage
                {
                    Ordinal = r.Int("Ordinal"), Stage = r.Str("Stage"), HookName = r.Str("HookName"), Outcome = r.Str("Outcome"),
                    DurationMs = r.Int("DurationMs"), Detail = r.StrOrNull("Detail"),
                });
        }
        return trace;
    }

    private static AiTrace Read(SqlDataReader r) => new()
    {
        TraceId = r.Guid("TraceId"), UserId = r.IntOrNull("UserId"), ClientId = r.IntOrNull("ClientId"), Feature = r.Str("Feature"),
        Route = r.StrOrNull("Route"), Outcome = r.Str("Outcome"), ModelName = r.StrOrNull("ModelName"), Question = r.StrOrNull("Question"),
        Answer = r.StrOrNull("Answer"), DurationMs = r.Int("DurationMs"), CreatedAt = r.Date("CreatedAt"),
    };
}
