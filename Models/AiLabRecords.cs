namespace AIWealthSimulator.Models;

/// <summary>A training run (dbo.TrainingRuns): LoRA fine-tuning of the language model, or the MLP risk classifier.
/// Imported from its run folder (run.json, metrics.jsonl); nothing here is typed in by hand.</summary>
public class TrainingRunRecord
{
    public string RunId { get; set; } = "";
    public string Kind { get; set; } = "";              // LoRA or MLP
    public string? DatasetVersion { get; set; }
    public string? BaseModel { get; set; }
    public string ConfigJson { get; set; } = "{}";      // the whole run.json, as the trainer wrote it
    public string Status { get; set; } = "running";
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int? Steps { get; set; }
    public double? BestValidLoss { get; set; }
    public string? RunFolder { get; set; }
}

/// <summary>One logged loss (dbo.TrainingMetrics). Extra holds anything else the trainer logged on that line, as JSON.</summary>
public record TrainingMetricRecord(string RunId, int Step, string Split, double? Epoch, double Loss, string? Extra);

/// <summary>A RAG evaluation run (dbo.RagEvalRuns): the report JSON the evaluation wrote, kept whole.</summary>
/// <summary>One model scored on a held-out dataset (the tutor evaluation): the whole report is kept as JSON.</summary>
public class ModelEvalRecord
{
    public int ModelEvalId { get; set; }
    public string ModelName { get; set; } = "";
    public string DatasetVersion { get; set; } = "";
    public string MetricsJson { get; set; } = "{}";
    public string? ReportPath { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class RagEvalRecord
{
    public int EvalRunId { get; set; }
    public string DatasetVersion { get; set; } = "";
    public string ConfigJson { get; set; } = "{}";
    public string MetricsJson { get; set; } = "{}";
    public string? ResultsJson { get; set; }
    public string? ModelName { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A model artifact (dbo.ModelVersions): base model, adapter, merged model, GGUF, served model, classifier or embedder.</summary>
public static class TrainingKinds
{
    /// <summary>How a run is named on the lab's pages: the database keeps LoRA or MLP; run.json can say QLoRA (LoRA on a
    /// 4-bit base, trained on a GPU), which the pages show as such.</summary>
    public static string Label(TrainingRunRecord run) =>
        run.Kind == "MLP" ? "MLP classifier"
        : System.Text.Json.Nodes.JsonNode.Parse(run.ConfigJson) is System.Text.Json.Nodes.JsonObject o && (string?)o["kind"] == "QLoRA" ? "QLoRA fine-tuning"
        : "LoRA fine-tuning";
}

public class ModelVersionRecord
{
    public int ModelVersionId { get; set; }
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string? BaseModel { get; set; }
    public int? ParentId { get; set; }
    public string? ArtifactPath { get; set; }
    public string? Sha256 { get; set; }
    public long? SizeBytes { get; set; }
    public string? Licence { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
}

public static class ModelKinds
{
    public const string BaseModel = "BaseModel", LoraAdapter = "LoraAdapter", MergedModel = "MergedModel", Gguf = "Gguf",
        OllamaModel = "OllamaModel", Classifier = "Classifier", Embedding = "Embedding";
}
