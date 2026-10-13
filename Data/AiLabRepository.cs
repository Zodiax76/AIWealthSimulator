using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>The AI Laboratory's records in SQL Server (script 06): training runs, their losses, RAG evaluations, model versions.</summary>
public sealed class AiLabRepository(IDb db) : IAiLabRepository
{
    public async Task UpsertTrainingRunAsync(TrainingRunRecord run, IReadOnlyList<TrainingMetricRecord> metrics, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        await using (var command = connection.Command("""
            DELETE dbo.TrainingMetrics WHERE RunId = @Id;
            UPDATE dbo.TrainingRuns SET Kind = @Kind, DatasetVersion = @Dataset, BaseModel = @Base, ConfigJson = @Config, Status = @Status,
                StartedAt = @Started, FinishedAt = @Finished, Steps = @Steps, BestValidLoss = @Best, RunFolder = @Folder
            WHERE RunId = @Id;
            IF @@ROWCOUNT = 0
                INSERT dbo.TrainingRuns (RunId, Kind, DatasetVersion, BaseModel, ConfigJson, Status, StartedAt, FinishedAt, Steps, BestValidLoss, RunFolder)
                VALUES (@Id, @Kind, @Dataset, @Base, @Config, @Status, @Started, @Finished, @Steps, @Best, @Folder);
            """, tx))
        {
            command.AddParam("@Id", SqlDbType.VarChar, run.RunId, 40);
            command.AddParam("@Kind", SqlDbType.VarChar, run.Kind, 10);
            command.AddParam("@Dataset", SqlDbType.VarChar, WorkflowSql.Truncate(run.DatasetVersion, 20), 20);
            command.AddParam("@Base", SqlDbType.VarChar, WorkflowSql.Truncate(run.BaseModel, 80), 80);
            command.AddParam("@Config", SqlDbType.NVarChar, run.ConfigJson, -1);
            command.AddParam("@Status", SqlDbType.VarChar, run.Status, 12);
            command.AddParam("@Started", SqlDbType.DateTime2, run.StartedAt);
            command.AddParam("@Finished", SqlDbType.DateTime2, run.FinishedAt);
            command.AddParam("@Steps", SqlDbType.Int, run.Steps);
            command.AddParam("@Best", SqlDbType.Float, run.BestValidLoss);
            command.AddParam("@Folder", SqlDbType.NVarChar, WorkflowSql.Truncate(run.RunFolder, 400), 400);
            await command.ExecuteNonQueryAsync(ct);
        }
        foreach (var m in metrics)
        {
            await using var command = connection.Command("INSERT dbo.TrainingMetrics (RunId, Step, Split, Epoch, Loss, Extra) VALUES (@Id, @Step, @Split, @Epoch, @Loss, @Extra);", tx);
            command.AddParam("@Id", SqlDbType.VarChar, run.RunId, 40);
            command.AddParam("@Step", SqlDbType.Int, m.Step);
            command.AddParam("@Split", SqlDbType.VarChar, m.Split, 5);
            command.AddParam("@Epoch", SqlDbType.Float, m.Epoch);
            command.AddParam("@Loss", SqlDbType.Float, m.Loss);
            command.AddParam("@Extra", SqlDbType.NVarChar, WorkflowSql.Truncate(m.Extra, 400), 400);
            await command.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<List<TrainingRunRecord>> GetTrainingRunsAsync(CancellationToken ct = default) =>
        await RunsAsync("SELECT * FROM dbo.TrainingRuns ORDER BY StartedAt DESC, RunId;", _ => { }, ct);

    public async Task<TrainingRunRecord?> GetTrainingRunAsync(string runId, CancellationToken ct = default) =>
        (await RunsAsync("SELECT * FROM dbo.TrainingRuns WHERE RunId = @Id;", c => c.AddParam("@Id", SqlDbType.VarChar, runId, 40), ct)).FirstOrDefault();

    private async Task<List<TrainingRunRecord>> RunsAsync(string sql, Action<SqlCommand> bind, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(sql);
        bind(command);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<TrainingRunRecord>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new TrainingRunRecord
            {
                RunId = r.Str("RunId"), Kind = r.Str("Kind"), DatasetVersion = r.StrOrNull("DatasetVersion"), BaseModel = r.StrOrNull("BaseModel"),
                ConfigJson = r.Str("ConfigJson"), Status = r.Str("Status"), StartedAt = r.Date("StartedAt"), FinishedAt = r.DateOrNull("FinishedAt"),
                Steps = r.IntOrNull("Steps"), BestValidLoss = r.IsDBNull(r.GetOrdinal("BestValidLoss")) ? null : r.GetDouble(r.GetOrdinal("BestValidLoss")),
                RunFolder = r.StrOrNull("RunFolder"),
            });
        }
        return list;
    }

    public async Task<List<TrainingMetricRecord>> GetTrainingMetricsAsync(string runId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.TrainingMetrics WHERE RunId = @Id ORDER BY Split, Step;");
        command.AddParam("@Id", SqlDbType.VarChar, runId, 40);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<TrainingMetricRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new TrainingMetricRecord(r.Str("RunId"), r.Int("Step"), r.Str("Split"),
                r.IsDBNull(r.GetOrdinal("Epoch")) ? null : r.GetDouble(r.GetOrdinal("Epoch")), r.GetDouble(r.GetOrdinal("Loss")), r.StrOrNull("Extra")));
        return list;
    }

    public async Task<bool> AddRagEvalRunAsync(RagEvalRecord run, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            IF EXISTS (SELECT 1 FROM dbo.RagEvalRuns WHERE DatasetVersion = @Dataset AND CreatedAt = @At AND ISNULL(ModelName, '') = ISNULL(@Model, ''))
                SELECT CAST(0 AS BIT);
            ELSE
            BEGIN
                INSERT dbo.RagEvalRuns (DatasetVersion, ConfigJson, MetricsJson, ResultsJson, ModelName, CreatedAt) VALUES (@Dataset, @Config, @Metrics, @Results, @Model, @At);
                SELECT CAST(1 AS BIT);
            END
            """);
        command.AddParam("@Dataset", SqlDbType.VarChar, run.DatasetVersion, 20);
        command.AddParam("@Config", SqlDbType.NVarChar, run.ConfigJson, -1);
        command.AddParam("@Metrics", SqlDbType.NVarChar, run.MetricsJson, -1);
        command.AddParam("@Results", SqlDbType.NVarChar, run.ResultsJson, -1);
        command.AddParam("@Model", SqlDbType.VarChar, WorkflowSql.Truncate(run.ModelName, 60), 60);
        command.AddParam("@At", SqlDbType.DateTime2, run.CreatedAt);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    public async Task<List<RagEvalRecord>> GetRagEvalRunsAsync(CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.RagEvalRuns ORDER BY CreatedAt DESC, EvalRunId DESC;");
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<RagEvalRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new RagEvalRecord
            {
                EvalRunId = r.Int("EvalRunId"), DatasetVersion = r.Str("DatasetVersion"), ConfigJson = r.Str("ConfigJson"), MetricsJson = r.Str("MetricsJson"),
                ResultsJson = r.StrOrNull("ResultsJson"), ModelName = r.StrOrNull("ModelName"), CreatedAt = r.Date("CreatedAt"),
            });
        return list;
    }

    public async Task<bool> AddModelEvalRunAsync(ModelEvalRecord run, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            IF EXISTS (SELECT 1 FROM dbo.ModelEvalRuns WHERE ModelName = @Model AND DatasetVersion = @Dataset AND CreatedAt = @At)
                SELECT CAST(0 AS BIT);
            ELSE
            BEGIN
                INSERT dbo.ModelEvalRuns (ModelVersionId, ModelName, DatasetVersion, MetricsJson, ReportPath, CreatedAt)
                VALUES ((SELECT ModelVersionId FROM dbo.ModelVersions WHERE Name = @Model), @Model, @Dataset, @Metrics, @Path, @At);
                SELECT CAST(1 AS BIT);
            END
            """);
        command.AddParam("@Model", SqlDbType.VarChar, WorkflowSql.Truncate(run.ModelName, 80), 80);
        command.AddParam("@Dataset", SqlDbType.VarChar, WorkflowSql.Truncate(run.DatasetVersion, 20), 20);
        command.AddParam("@Metrics", SqlDbType.NVarChar, run.MetricsJson, -1);
        command.AddParam("@Path", SqlDbType.NVarChar, WorkflowSql.Truncate(run.ReportPath, 400), 400);
        command.AddParam("@At", SqlDbType.DateTime2, run.CreatedAt);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    public async Task<List<ModelEvalRecord>> GetModelEvalRunsAsync(CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.ModelEvalRuns ORDER BY CreatedAt DESC, ModelEvalId DESC;");
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<ModelEvalRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new ModelEvalRecord
            {
                ModelEvalId = r.Int("ModelEvalId"), ModelName = r.Str("ModelName"), DatasetVersion = r.Str("DatasetVersion"),
                MetricsJson = r.Str("MetricsJson"), ReportPath = r.StrOrNull("ReportPath"), CreatedAt = r.Date("CreatedAt"),
            });
        return list;
    }

    public async Task<int> UpsertModelVersionAsync(ModelVersionRecord m, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            UPDATE dbo.ModelVersions SET Kind = @Kind, BaseModel = @Base, ParentId = @Parent, ArtifactPath = @Path, Sha256 = @Sha, SizeBytes = @Size,
                Licence = @Licence, Notes = @Notes
            WHERE Name = @Name;
            IF @@ROWCOUNT = 0
                INSERT dbo.ModelVersions (Name, Kind, BaseModel, ParentId, ArtifactPath, Sha256, SizeBytes, Licence, Notes, CreatedAt)
                VALUES (@Name, @Kind, @Base, @Parent, @Path, @Sha, @Size, @Licence, @Notes, @At);
            SELECT ModelVersionId FROM dbo.ModelVersions WHERE Name = @Name;
            """);
        command.AddParam("@Name", SqlDbType.VarChar, WorkflowSql.Truncate(m.Name, 80), 80);
        command.AddParam("@Kind", SqlDbType.VarChar, m.Kind, 16);
        command.AddParam("@Base", SqlDbType.VarChar, WorkflowSql.Truncate(m.BaseModel, 80), 80);
        command.AddParam("@Parent", SqlDbType.Int, m.ParentId);
        command.AddParam("@Path", SqlDbType.NVarChar, WorkflowSql.Truncate(m.ArtifactPath, 400), 400);
        command.AddParam("@Sha", SqlDbType.Char, m.Sha256, 64);
        command.AddParam("@Size", SqlDbType.BigInt, m.SizeBytes);
        command.AddParam("@Licence", SqlDbType.VarChar, WorkflowSql.Truncate(m.Licence, 60), 60);
        command.AddParam("@Notes", SqlDbType.NVarChar, WorkflowSql.Truncate(m.Notes, 1000), 1000);
        command.AddParam("@At", SqlDbType.DateTime2, m.CreatedAt);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    public async Task<List<ModelVersionRecord>> GetModelVersionsAsync(CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.ModelVersions ORDER BY CreatedAt DESC, ModelVersionId DESC;");
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<ModelVersionRecord>();
        while (await r.ReadAsync(ct))
            list.Add(new ModelVersionRecord
            {
                ModelVersionId = r.Int("ModelVersionId"), Name = r.Str("Name"), Kind = r.Str("Kind"), BaseModel = r.StrOrNull("BaseModel"), ParentId = r.IntOrNull("ParentId"),
                ArtifactPath = r.StrOrNull("ArtifactPath"), Sha256 = r.StrOrNull("Sha256"),
                SizeBytes = r.IsDBNull(r.GetOrdinal("SizeBytes")) ? null : r.Long("SizeBytes"), Licence = r.StrOrNull("Licence"), Notes = r.StrOrNull("Notes"),
                CreatedAt = r.Date("CreatedAt"),
            });
        return list;
    }
}
