using System.Text.Json.Nodes;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.AiLab;
using AIWealthSimulator.Services.Rag;

namespace AIWealthSimulator.ViewModels;

/// <summary>The AI Laboratory's front page: what is indexed, what is running, and the latest requests.</summary>
public class AiLabOverviewViewModel
{
    public int Documents { get; set; }
    public int ActiveDocuments { get; set; }
    public int Chunks { get; set; }
    public int EmbeddedChunks { get; set; }
    public int FlaggedChunks { get; set; }
    public IngestionRun? LastIngestion { get; set; }
    public List<AiTrace> RecentTraces { get; set; } = [];
    public bool EmbedderAvailable { get; set; }
    public bool ChatModelAvailable { get; set; }
    public bool? TutorAvailable { get; set; }
    public string EmbeddingModel { get; set; } = "";
    public string ChatModel { get; set; } = "";
    public string? TutorModel { get; set; }
    public string? SocraticModel { get; set; }
    public bool? SocraticAvailable { get; set; }
    public double MinSimilarity { get; set; }
}

public class AiLabKnowledgeViewModel
{
    public List<KnowledgeDocument> Documents { get; set; } = [];
    public List<IngestionRun> Runs { get; set; } = [];
    public string KnowledgeFolder { get; set; } = "";
}

public class AiLabDocumentViewModel
{
    public KnowledgeDocument Document { get; set; } = new();
    public List<KnowledgeDocumentVersion> Versions { get; set; } = [];
    public List<KnowledgeChunk> Chunks { get; set; } = [];
}

/// <summary>The retrieval tester: one query through the real retriever, with every candidate's scores.</summary>
public class AiLabRetrievalViewModel
{
    public string? Q { get; set; }
    public RetrievalMode Mode { get; set; } = RetrievalMode.Hybrid;
    public bool NoFloor { get; set; }
    public RetrievalResult? Result { get; set; }
    public double MinSimilarity { get; set; }
}

public class AiLabTracesViewModel
{
    public List<AiTrace> Traces { get; set; } = [];
    public string? Outcome { get; set; }
    public string? Route { get; set; }
}

public class AiLabTrainingViewModel
{
    public List<TrainingRunRecord> Runs { get; set; } = [];
    public bool TrainerRunning { get; set; }
}

public class AiLabTrainingRunViewModel
{
    public TrainingRunRecord Run { get; set; } = new();
    public List<TrainingMetricRecord> Metrics { get; set; } = [];
    /// <summary>The run.json the trainer wrote.</summary>
    public JsonObject Info { get; set; } = [];
}

/// <summary>The MLP classifier on one set of answers, next to the questionnaire rule. Experimental: the app's risk
/// profile always comes from the rule.</summary>
public class AiLabPredictViewModel
{
    public RiskMlpModel? Model { get; set; }
    public string? ModelProblem { get; set; }
    public int Horizon { get; set; } = 3;
    public int Reaction { get; set; } = 3;
    public int Experience { get; set; } = 2;
    public int IncomeStability { get; set; } = 3;
    public int Goal { get; set; } = 3;
    public int Age { get; set; } = 35;
    public int IncomeBand { get; set; } = 2;
    public double[]? Probabilities { get; set; }
    public int? RuleScore { get; set; }
    public string? RuleProfile { get; set; }
}

public class AiLabEvaluationsViewModel
{
    public List<RagEvalRecord> Runs { get; set; } = [];
    public RagEvalRecord? Selected { get; set; }
    public JsonObject? Report { get; set; }
    /// <summary>The latest tutor evaluation of each model, base models first, each with its parsed report.</summary>
    public List<(ModelEvalRecord Run, JsonObject Report)> TutorEvals { get; set; } = [];
    /// <summary>The comparison shown: the newest fine-tuned evaluation (a model name with "-ft") and the newest evaluation
    /// of a base model on the same dataset, as indexes into <see cref="TutorEvals"/>; null when there isn't such a pair.</summary>
    public (int Base, int FineTuned)? Compare { get; set; }
}

public class AiLabModelsViewModel
{
    public bool OllamaUp { get; set; }
    public List<ServedModel> Served { get; set; } = [];
    public List<ModelVersionRecord> Versions { get; set; } = [];
    public string ChatModel { get; set; } = "";
    public string EmbeddingModel { get; set; } = "";
    public string? TutorModel { get; set; }
    public string? SocraticModel { get; set; }
}
