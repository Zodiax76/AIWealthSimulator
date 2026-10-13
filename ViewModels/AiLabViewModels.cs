using AIWealthSimulator.Models;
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
