namespace AIWealthSimulator.Models;

/// <summary>A document in the knowledge base (dbo.KnowledgeDocuments). Its content lives in versions and chunks.</summary>
public class KnowledgeDocument
{
    public int DocumentId { get; set; }
    /// <summary>Stable identity across versions: the path under KnowledgeBase/ for files, or a slug for uploads.</summary>
    public string DocKey { get; set; } = "";
    public string Title { get; set; } = "";
    public string SourceType { get; set; } = "";   // md, txt, html, pdf
    public string? Category { get; set; }
    public string? SourceUrl { get; set; }
    public int? CurrentVersionId { get; set; }
    public int CurrentVersionNo { get; set; }
    public int ChunkCount { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

/// <summary>One ingested version of a document (dbo.KnowledgeDocumentVersions).</summary>
public class KnowledgeDocumentVersion
{
    public int VersionId { get; set; }
    public int DocumentId { get; set; }
    public int VersionNo { get; set; }
    public string ContentHash { get; set; } = "";
    public string FileName { get; set; } = "";
    public long SizeBytes { get; set; }
    public string Status { get; set; } = IngestionStatuses.Indexed;
    public int ChunkCount { get; set; }
    public string? Error { get; set; }
    public DateTime IngestedAt { get; set; }
}

/// <summary>A retrievable passage (dbo.KnowledgeChunks). Only chunks of a document's current version are searched.</summary>
public class KnowledgeChunk
{
    public long ChunkId { get; set; }
    public int DocumentId { get; set; }
    public int VersionId { get; set; }
    public int Ordinal { get; set; }
    public string? Section { get; set; }
    public int? PageNumber { get; set; }
    public string Text { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public int TokenCount { get; set; }
    public bool InjectionFlag { get; set; }
    public string? EmbeddingModel { get; set; }
    public float[]? Embedding { get; set; }
    public bool IsCurrent { get; set; } = true;
    // Joined from the document, for citations and display.
    public string DocKey { get; set; } = "";
    public string DocumentTitle { get; set; } = "";
    public int VersionNo { get; set; }
    public string? SourceUrl { get; set; }
    public string? Category { get; set; }
}

/// <summary>One run of the ingestion over the knowledge folder or an upload (dbo.IngestionRuns).</summary>
public class IngestionRun
{
    public int RunId { get; set; }
    public string Trigger { get; set; } = "";       // startup, admin, upload, test
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int Seen { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Unchanged { get; set; }
    public int Removed { get; set; }
    public int Failed { get; set; }
    public int ChunksEmbedded { get; set; }
    public string? Detail { get; set; }
}

public static class IngestionStatuses
{
    public const string Indexed = "Indexed";
    public const string Failed = "Failed";
    public const string Superseded = "Superseded";
}

public static class KnowledgeSourceTypes
{
    public const string Markdown = "md", Text = "txt", Html = "html", Pdf = "pdf";
    public static readonly string[] All = [Markdown, Text, Html, Pdf];

    /// <summary>The source type for a file extension, or null if the file can't be ingested.</summary>
    public static string? FromExtension(string extension) => extension.ToLowerInvariant() switch
    {
        ".md" or ".markdown" => Markdown,
        ".txt" => Text,
        ".html" or ".htm" => Html,
        ".pdf" => Pdf,
        _ => null,
    };
}
