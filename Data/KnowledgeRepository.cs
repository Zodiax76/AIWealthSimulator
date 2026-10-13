using System.Data;
using System.Globalization;
using System.Text.Json;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.Rag;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>
/// The knowledge base in SQL Server (script 06). Embeddings are stored in a native VECTOR(n) column; vector search is
/// done by the database with VECTOR_DISTANCE('cosine', ...), and the similarity returned is 1 − that distance.
/// Vectors cross the wire as JSON arrays, cast to VECTOR(n) in SQL, so no driver-specific vector type is needed.
/// </summary>
public sealed class KnowledgeRepository(IDb db) : IKnowledgeRepository
{
    private const string ChunkSelect = """
        SELECT c.ChunkId, c.DocumentId, c.VersionId, c.Ordinal, c.Section, c.PageNumber, c.ChunkText, c.ContentHash, c.TokenCount,
               c.InjectionFlag, c.EmbeddingModel, CAST(c.Embedding AS NVARCHAR(MAX)) AS EmbeddingJson, c.IsCurrent,
               d.DocKey, d.Title, d.SourceUrl, d.Category, v.VersionNo
        FROM dbo.KnowledgeChunks c
        JOIN dbo.KnowledgeDocuments d ON d.DocumentId = c.DocumentId
        JOIN dbo.KnowledgeDocumentVersions v ON v.VersionId = c.VersionId
        """;

    public async Task<KnowledgeDocument?> GetDocumentByKeyAsync(string docKey, CancellationToken ct = default) =>
        (await DocumentsAsync("WHERE d.DocKey = @Key", c => c.AddParam("@Key", SqlDbType.NVarChar, docKey, 260), ct)).FirstOrDefault();

    public Task<List<KnowledgeDocument>> GetDocumentsAsync(CancellationToken ct = default) => DocumentsAsync("", _ => { }, ct);

    private async Task<List<KnowledgeDocument>> DocumentsAsync(string where, Action<SqlCommand> bind, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command($"""
            SELECT d.*, ISNULL(v.VersionNo, 0) AS CurrentVersionNo, ISNULL(v.ChunkCount, 0) AS CurrentChunks
            FROM dbo.KnowledgeDocuments d LEFT JOIN dbo.KnowledgeDocumentVersions v ON v.VersionId = d.CurrentVersionId
            {where} ORDER BY d.Title;
            """);
        bind(command);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<KnowledgeDocument>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new KnowledgeDocument
            {
                DocumentId = r.Int("DocumentId"), DocKey = r.Str("DocKey"), Title = r.Str("Title"), SourceType = r.Str("SourceType"),
                Category = r.StrOrNull("Category"), SourceUrl = r.StrOrNull("SourceUrl"), CurrentVersionId = r.IntOrNull("CurrentVersionId"),
                CurrentVersionNo = r.Int("CurrentVersionNo"), ChunkCount = r.Int("CurrentChunks"), IsActive = r.Bool("IsActive"),
                CreatedAt = r.Date("CreatedAt"), UpdatedAt = r.DateOrNull("UpdatedAt"),
            });
        }
        return list;
    }

    public async Task<List<KnowledgeDocumentVersion>> GetVersionsAsync(int documentId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT * FROM dbo.KnowledgeDocumentVersions WHERE DocumentId = @Id ORDER BY VersionNo DESC;");
        command.AddParam("@Id", SqlDbType.Int, documentId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<KnowledgeDocumentVersion>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new KnowledgeDocumentVersion
            {
                VersionId = r.Int("VersionId"), DocumentId = r.Int("DocumentId"), VersionNo = r.Int("VersionNo"), ContentHash = r.Str("ContentHash"),
                FileName = r.Str("FileName"), SizeBytes = r.Long("SizeBytes"), Status = r.Str("Status"), ChunkCount = r.Int("ChunkCount"),
                Error = r.StrOrNull("Error"), IngestedAt = r.Date("IngestedAt"),
            });
        }
        return list;
    }

    public async Task<List<KnowledgeChunk>> GetChunksAsync(int versionId, CancellationToken ct = default) =>
        await ChunksAsync($"{ChunkSelect} WHERE c.VersionId = @V ORDER BY c.Ordinal;", c => c.AddParam("@V", SqlDbType.Int, versionId), ct);

    public async Task<List<KnowledgeChunk>> GetCurrentChunksAsync(string? category = null, int? documentId = null, CancellationToken ct = default) =>
        await ChunksAsync($"""
            {ChunkSelect}
            WHERE c.IsCurrent = 1 AND d.IsActive = 1 AND (@Category IS NULL OR d.Category = @Category) AND (@Doc IS NULL OR c.DocumentId = @Doc)
            ORDER BY c.ChunkId;
            """, c => { c.AddParam("@Category", SqlDbType.NVarChar, category, 40); c.AddParam("@Doc", SqlDbType.Int, documentId); }, ct);

    public async Task<List<(KnowledgeChunk Chunk, double Similarity)>> VectorSearchAsync(float[] query, string embeddingModel, int take, string? category = null, int? documentId = null, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        // The dimension is part of the type, so it is written into the SQL; it is an int from the vector, never user text.
        await using var command = connection.Command($"""
            SELECT TOP (@Take) x.*, VECTOR_DISTANCE('cosine', x.Vec, CAST(@Q AS VECTOR({query.Length}))) AS Distance
            FROM (
                {ChunkSelect.Replace("CAST(c.Embedding AS NVARCHAR(MAX)) AS EmbeddingJson", "CAST(c.Embedding AS NVARCHAR(MAX)) AS EmbeddingJson, c.Embedding AS Vec")}
                WHERE c.IsCurrent = 1 AND d.IsActive = 1 AND c.Embedding IS NOT NULL AND c.EmbeddingModel = @Model
                  AND (@Category IS NULL OR d.Category = @Category) AND (@Doc IS NULL OR c.DocumentId = @Doc)
            ) x
            ORDER BY Distance, x.ChunkId;
            """);
        command.AddParam("@Take", SqlDbType.Int, take);
        command.AddParam("@Q", SqlDbType.NVarChar, VectorMath.ToSqlLiteral(query), -1);
        command.AddParam("@Model", SqlDbType.VarChar, embeddingModel, 60);
        command.AddParam("@Category", SqlDbType.NVarChar, category, 40);
        command.AddParam("@Doc", SqlDbType.Int, documentId);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<(KnowledgeChunk, double)>();
        while (await r.ReadAsync(ct)) list.Add((ReadChunk(r), 1.0 - Convert.ToDouble(r.GetValue(r.GetOrdinal("Distance")))));
        return list;
    }

    public async Task<List<KnowledgeChunk>> GetChunksMissingEmbeddingAsync(string embeddingModel, CancellationToken ct = default) =>
        await ChunksAsync($"""
            {ChunkSelect}
            WHERE c.IsCurrent = 1 AND d.IsActive = 1 AND (c.Embedding IS NULL OR c.EmbeddingModel IS NULL OR c.EmbeddingModel <> @Model)
            ORDER BY c.ChunkId;
            """, c => c.AddParam("@Model", SqlDbType.VarChar, embeddingModel, 60), ct);

    public async Task SetEmbeddingsAsync(string embeddingModel, IReadOnlyList<(long ChunkId, float[] Embedding)> embeddings, CancellationToken ct = default)
    {
        if (embeddings.Count == 0) return;
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        foreach (var (id, vector) in embeddings)
        {
            await using var command = connection.Command($"UPDATE dbo.KnowledgeChunks SET Embedding = CAST(@E AS VECTOR({vector.Length})), EmbeddingModel = @Model WHERE ChunkId = @Id;", tx);
            command.AddParam("@E", SqlDbType.NVarChar, VectorMath.ToSqlLiteral(vector), -1);
            command.AddParam("@Model", SqlDbType.VarChar, embeddingModel, 60);
            command.AddParam("@Id", SqlDbType.BigInt, id);
            await command.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task<KnowledgeDocumentVersion> AddVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, IReadOnlyList<KnowledgeChunk> chunks, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        var documentId = await UpsertDocumentAsync(connection, tx, document, ct);

        await using (var retire = connection.Command("""
            UPDATE dbo.KnowledgeDocumentVersions SET Status = 'Superseded' WHERE DocumentId = @Doc AND Status = 'Indexed';
            UPDATE dbo.KnowledgeChunks SET IsCurrent = 0 WHERE DocumentId = @Doc AND IsCurrent = 1;
            """, tx))
        {
            retire.AddParam("@Doc", SqlDbType.Int, documentId);
            await retire.ExecuteNonQueryAsync(ct);
        }

        var stored = await InsertVersionAsync(connection, tx, documentId, version, IngestionStatuses.Indexed, chunks.Count, ct);
        foreach (var c in chunks)
        {
            var vectorSql = c.Embedding is { } e ? $"CAST(@E AS VECTOR({e.Length}))" : "NULL";
            await using var insert = connection.Command($"""
                INSERT dbo.KnowledgeChunks (DocumentId, VersionId, Ordinal, Section, PageNumber, ChunkText, ContentHash, TokenCount, InjectionFlag, EmbeddingModel, Embedding, IsCurrent)
                VALUES (@Doc, @Version, @Ordinal, @Section, @Page, @Text, @Hash, @Tokens, @Injection, @Model, {vectorSql}, 1);
                """, tx);
            insert.AddParam("@Doc", SqlDbType.Int, documentId);
            insert.AddParam("@Version", SqlDbType.Int, stored.VersionId);
            insert.AddParam("@Ordinal", SqlDbType.Int, c.Ordinal);
            insert.AddParam("@Section", SqlDbType.NVarChar, WorkflowSql.Truncate(c.Section, 300), 300);
            insert.AddParam("@Page", SqlDbType.Int, c.PageNumber);
            insert.AddParam("@Text", SqlDbType.NVarChar, c.Text, -1);
            insert.AddParam("@Hash", SqlDbType.Char, c.ContentHash, 64);
            insert.AddParam("@Tokens", SqlDbType.Int, c.TokenCount);
            insert.AddParam("@Injection", SqlDbType.Bit, c.InjectionFlag);
            insert.AddParam("@Model", SqlDbType.VarChar, c.Embedding is null ? null : c.EmbeddingModel, 60);
            if (c.Embedding is { } vec) insert.AddParam("@E", SqlDbType.NVarChar, VectorMath.ToSqlLiteral(vec), -1);
            await insert.ExecuteNonQueryAsync(ct);
        }

        await using (var current = connection.Command("UPDATE dbo.KnowledgeDocuments SET CurrentVersionId = @V, IsActive = 1, UpdatedAt = SYSUTCDATETIME() WHERE DocumentId = @Doc;", tx))
        {
            current.AddParam("@V", SqlDbType.Int, stored.VersionId);
            current.AddParam("@Doc", SqlDbType.Int, documentId);
            await current.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return stored;
    }

    public async Task AddFailedVersionAsync(KnowledgeDocument document, KnowledgeDocumentVersion version, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        var documentId = await UpsertDocumentAsync(connection, tx, document, ct);
        await InsertVersionAsync(connection, tx, documentId, version, IngestionStatuses.Failed, 0, ct);
        await tx.CommitAsync(ct);
    }

    private static async Task<int> UpsertDocumentAsync(SqlConnection connection, SqlTransaction tx, KnowledgeDocument d, CancellationToken ct)
    {
        await using var command = connection.Command("""
            UPDATE dbo.KnowledgeDocuments SET Title = @Title, SourceType = @Type, Category = @Category, SourceUrl = @Url, UpdatedAt = SYSUTCDATETIME()
            WHERE DocKey = @Key;
            IF @@ROWCOUNT = 0
                INSERT dbo.KnowledgeDocuments (DocKey, Title, SourceType, Category, SourceUrl, IsActive) VALUES (@Key, @Title, @Type, @Category, @Url, 0);
            SELECT DocumentId FROM dbo.KnowledgeDocuments WHERE DocKey = @Key;
            """, tx);
        command.AddParam("@Key", SqlDbType.NVarChar, d.DocKey, 260);
        command.AddParam("@Title", SqlDbType.NVarChar, WorkflowSql.Truncate(d.Title, 200), 200);
        command.AddParam("@Type", SqlDbType.VarChar, d.SourceType, 5);
        command.AddParam("@Category", SqlDbType.NVarChar, WorkflowSql.Truncate(d.Category, 40), 40);
        command.AddParam("@Url", SqlDbType.NVarChar, WorkflowSql.Truncate(d.SourceUrl, 400), 400);
        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    private static async Task<KnowledgeDocumentVersion> InsertVersionAsync(SqlConnection connection, SqlTransaction tx, int documentId, KnowledgeDocumentVersion v, string status, int chunks, CancellationToken ct)
    {
        await using var command = connection.Command("""
            DECLARE @No INT = (SELECT ISNULL(MAX(VersionNo), 0) + 1 FROM dbo.KnowledgeDocumentVersions WITH (UPDLOCK, HOLDLOCK) WHERE DocumentId = @Doc);
            INSERT dbo.KnowledgeDocumentVersions (DocumentId, VersionNo, ContentHash, FileName, SizeBytes, Status, ChunkCount, Error, IngestedAt)
            OUTPUT inserted.VersionId, inserted.VersionNo
            VALUES (@Doc, @No, @Hash, @File, @Size, @Status, @Chunks, @Error, @At);
            """, tx);
        command.AddParam("@Doc", SqlDbType.Int, documentId);
        command.AddParam("@Hash", SqlDbType.Char, v.ContentHash, 64);
        command.AddParam("@File", SqlDbType.NVarChar, WorkflowSql.Truncate(v.FileName, 260), 260);
        command.AddParam("@Size", SqlDbType.BigInt, v.SizeBytes);
        command.AddParam("@Status", SqlDbType.VarChar, status, 12);
        command.AddParam("@Chunks", SqlDbType.Int, chunks);
        command.AddParam("@Error", SqlDbType.NVarChar, WorkflowSql.Truncate(v.Error, 500), 500);
        command.AddParam("@At", SqlDbType.DateTime2, v.IngestedAt);
        await using var r = await command.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var stored = new KnowledgeDocumentVersion
        {
            VersionId = r.Int("VersionId"), DocumentId = documentId, VersionNo = r.Int("VersionNo"), ContentHash = v.ContentHash, FileName = v.FileName,
            SizeBytes = v.SizeBytes, Status = status, ChunkCount = chunks, Error = v.Error, IngestedAt = v.IngestedAt,
        };
        return stored;
    }

    public async Task DeactivateAsync(int documentId, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            UPDATE dbo.KnowledgeDocuments SET IsActive = 0, UpdatedAt = SYSUTCDATETIME() WHERE DocumentId = @Doc;
            UPDATE dbo.KnowledgeChunks SET IsCurrent = 0 WHERE DocumentId = @Doc;
            """);
        command.AddParam("@Doc", SqlDbType.Int, documentId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<int> StartIngestionRunAsync(IngestionRun run, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("INSERT dbo.IngestionRuns (TriggeredBy, StartedAt) OUTPUT inserted.RunId VALUES (@By, @At);");
        command.AddParam("@By", SqlDbType.VarChar, run.Trigger, 20);
        command.AddParam("@At", SqlDbType.DateTime2, run.StartedAt);
        run.RunId = Convert.ToInt32(await command.ExecuteScalarAsync(ct));
        return run.RunId;
    }

    public async Task FinishIngestionRunAsync(IngestionRun run, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("""
            UPDATE dbo.IngestionRuns SET FinishedAt = @At, Seen = @Seen, Added = @Added, Updated = @Updated, Unchanged = @Unchanged,
                Removed = @Removed, Failed = @Failed, ChunksEmbedded = @Embedded, Detail = @Detail
            WHERE RunId = @Id;
            """);
        command.AddParam("@Id", SqlDbType.Int, run.RunId);
        command.AddParam("@At", SqlDbType.DateTime2, run.FinishedAt);
        command.AddParam("@Seen", SqlDbType.Int, run.Seen);
        command.AddParam("@Added", SqlDbType.Int, run.Added);
        command.AddParam("@Updated", SqlDbType.Int, run.Updated);
        command.AddParam("@Unchanged", SqlDbType.Int, run.Unchanged);
        command.AddParam("@Removed", SqlDbType.Int, run.Removed);
        command.AddParam("@Failed", SqlDbType.Int, run.Failed);
        command.AddParam("@Embedded", SqlDbType.Int, run.ChunksEmbedded);
        command.AddParam("@Detail", SqlDbType.NVarChar, run.Detail, -1);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<IngestionRun>> GetIngestionRunsAsync(int take = 20, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("SELECT TOP (@Take) * FROM dbo.IngestionRuns ORDER BY RunId DESC;");
        command.AddParam("@Take", SqlDbType.Int, take);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<IngestionRun>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new IngestionRun
            {
                RunId = r.Int("RunId"), Trigger = r.Str("TriggeredBy"), StartedAt = r.Date("StartedAt"), FinishedAt = r.DateOrNull("FinishedAt"),
                Seen = r.Int("Seen"), Added = r.Int("Added"), Updated = r.Int("Updated"), Unchanged = r.Int("Unchanged"), Removed = r.Int("Removed"),
                Failed = r.Int("Failed"), ChunksEmbedded = r.Int("ChunksEmbedded"), Detail = r.StrOrNull("Detail"),
            });
        }
        return list;
    }

    private async Task<List<KnowledgeChunk>> ChunksAsync(string sql, Action<SqlCommand> bind, CancellationToken ct)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(sql);
        bind(command);
        await using var r = await command.ExecuteReaderAsync(ct);
        var list = new List<KnowledgeChunk>();
        while (await r.ReadAsync(ct)) list.Add(ReadChunk(r));
        return list;
    }

    private static KnowledgeChunk ReadChunk(SqlDataReader r) => new()
    {
        ChunkId = r.Long("ChunkId"), DocumentId = r.Int("DocumentId"), VersionId = r.Int("VersionId"), Ordinal = r.Int("Ordinal"),
        Section = r.StrOrNull("Section"), PageNumber = r.IntOrNull("PageNumber"), Text = r.Str("ChunkText"), ContentHash = r.Str("ContentHash"),
        TokenCount = r.Int("TokenCount"), InjectionFlag = r.Bool("InjectionFlag"), EmbeddingModel = r.StrOrNull("EmbeddingModel"),
        Embedding = r.StrOrNull("EmbeddingJson") is { } json ? JsonSerializer.Deserialize<float[]>(json) : null, IsCurrent = r.Bool("IsCurrent"),
        DocKey = r.Str("DocKey"), DocumentTitle = r.Str("Title"), SourceUrl = r.StrOrNull("SourceUrl"), Category = r.StrOrNull("Category"), VersionNo = r.Int("VersionNo"),
    };
}
