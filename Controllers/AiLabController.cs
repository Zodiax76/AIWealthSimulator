using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using System.Text.Json.Nodes;
using AIWealthSimulator.Services;
using AIWealthSimulator.Services.AiLab;
using AIWealthSimulator.Services.Rag;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// The AI Laboratory (admin only): the knowledge base and its ingestion, a retrieval tester, the AI pipeline's traces,
/// and (from Stage 5 on) evaluations, training runs and models. Every number on these pages is read from what was
/// actually stored or is computed now by the real component; nothing is a sample.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class AiLabController(IKnowledgeRepository knowledge, IDocumentIngestion ingestion, IRetriever retriever, IAiTraceRepository traces,
    IEmbedder embedder, IChatModel chat, IOptions<RagOptions> rag, IOptions<LocalAiOptions> ai) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var docs = await knowledge.GetDocumentsAsync(ct);
        var chunks = await knowledge.GetCurrentChunksAsync(ct: ct);
        var tutor = ai.Value.TutorModel;
        var socratic = ai.Value.SocraticModel;
        return View(new AiLabOverviewViewModel
        {
            Documents = docs.Count, ActiveDocuments = docs.Count(d => d.IsActive), Chunks = chunks.Count,
            EmbeddedChunks = chunks.Count(c => c.Embedding is not null && c.EmbeddingModel == embedder.ModelName), FlaggedChunks = chunks.Count(c => c.InjectionFlag),
            LastIngestion = (await knowledge.GetIngestionRunsAsync(1, ct)).FirstOrDefault(),
            RecentTraces = await traces.GetRecentAsync(8, ct: ct),
            EmbedderAvailable = await embedder.IsAvailableAsync(ct), ChatModelAvailable = await chat.IsAvailableAsync(ct),
            TutorAvailable = string.IsNullOrWhiteSpace(tutor) ? null : await chat.IsModelAvailableAsync(tutor, ct),
            SocraticModel = socratic, SocraticAvailable = string.IsNullOrWhiteSpace(socratic) ? null : await chat.IsModelAvailableAsync(socratic, ct),
            EmbeddingModel = embedder.ModelName, ChatModel = chat.ModelName, TutorModel = tutor, MinSimilarity = rag.Value.MinSimilarity,
        });
    }

    public async Task<IActionResult> Knowledge(CancellationToken ct) => View(new AiLabKnowledgeViewModel
    {
        Documents = await knowledge.GetDocumentsAsync(ct),
        Runs = await knowledge.GetIngestionRunsAsync(10, ct),
        KnowledgeFolder = rag.Value.KnowledgeFolder,
    });

    [HttpGet("/AiLab/Document/{id:int}")]
    public async Task<IActionResult> Document(int id, CancellationToken ct)
    {
        var doc = (await knowledge.GetDocumentsAsync(ct)).FirstOrDefault(d => d.DocumentId == id);
        if (doc is null) return NotFound();
        return View(new AiLabDocumentViewModel
        {
            Document = doc,
            Versions = await knowledge.GetVersionsAsync(id, ct),
            Chunks = doc.CurrentVersionId is { } v ? await knowledge.GetChunksAsync(v, ct) : [],
        });
    }

    /// <summary>Re-reads the knowledge folder: new and changed files are indexed, unchanged ones skipped, removed ones deactivated.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reindex(CancellationToken ct)
    {
        var report = await ingestion.IngestFolderAsync("admin", ct);
        var r = report.Run;
        TempData["Success"] = $"Re-indexed: {r.Seen} files, {r.Added} added, {r.Updated} updated, {r.Unchanged} unchanged, {r.Removed} removed, {r.Failed} failed; {r.ChunksEmbedded} chunks embedded.";
        return RedirectToAction(nameof(Knowledge));
    }

    /// <summary>Adds one document. The file is validated (type, size, content) and its text scanned for injection like any other.</summary>
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, string? category, CancellationToken ct)
    {
        if (file is null || file.Length == 0) { TempData["Error"] = "Choose a file to add."; return RedirectToAction(nameof(Knowledge)); }
        if (file.Length > TextExtractor.MaxBytes) { TempData["Error"] = "The file is larger than 5 MB."; return RedirectToAction(nameof(Knowledge)); }
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var cleanCategory = string.IsNullOrWhiteSpace(category) ? "uploads" : new string(category.Trim().Where(c => char.IsLetterOrDigit(c) || c is '-' or ' ').Take(40).ToArray());
        var item = (await ingestion.IngestUploadAsync(file.FileName, buffer.ToArray(), cleanCategory, ct)).Items.Single();
        if (item.Outcome == "failed") TempData["Error"] = item.Error;
        else TempData["Success"] = $"{item.DocKey}: {item.Outcome}, {item.Chunks} chunks.{(item.Error is { } note ? " " + note : "")}";
        return RedirectToAction(nameof(Knowledge));
    }

    public async Task<IActionResult> Retrieval(string? q, RetrievalMode mode = RetrievalMode.Hybrid, bool noFloor = false, CancellationToken ct = default)
    {
        var model = new AiLabRetrievalViewModel { Q = q, Mode = mode, NoFloor = noFloor, MinSimilarity = rag.Value.MinSimilarity };
        if (!string.IsNullOrWhiteSpace(q) && q.Length <= 500)
            model.Result = await retriever.RetrieveAsync(new RetrievalQuery(q.Trim(), Mode: mode, ApplyRelevanceFloor: !noFloor), ct);
        return View(model);
    }

    public async Task<IActionResult> Traces(string? outcome, string? route, CancellationToken ct) => View(new AiLabTracesViewModel
    {
        Outcome = AiOutcomesAll.Contains(outcome) ? outcome : null,
        Route = route is { Length: > 0 and <= 20 } ? route : null,
        Traces = await traces.GetRecentAsync(100, AiOutcomesAll.Contains(outcome) ? outcome : null, route is { Length: > 0 and <= 20 } ? route : null, ct),
    });

    [HttpGet("/AiLab/Trace/{id:guid}")]
    public async Task<IActionResult> Trace(Guid id, CancellationToken ct) =>
        await traces.GetAsync(id, ct) is { } t ? View(t) : NotFound();

    // ---------------- training runs (LoRA fine-tuning and the MLP classifier) ----------------

    public async Task<IActionResult> Training([FromServices] ArtifactSync sync, [FromServices] IAiLabRepository lab, [FromServices] MlpTrainer trainer, CancellationToken ct)
    {
        await sync.SyncAsync(ct);
        return View(new AiLabTrainingViewModel { Runs = await lab.GetTrainingRunsAsync(ct), TrainerRunning = trainer.IsRunning });
    }

    [HttpGet("/AiLab/Run/{id}")]
    public async Task<IActionResult> Run(string id, [FromServices] ArtifactSync sync, [FromServices] IAiLabRepository lab, CancellationToken ct)
    {
        await sync.SyncAsync(ct);
        if (await lab.GetTrainingRunAsync(id, ct) is not { } run) return NotFound();
        return View(new AiLabTrainingRunViewModel
        {
            Run = run, Metrics = await lab.GetTrainingMetricsAsync(id, ct),
            Info = JsonNode.Parse(run.ConfigJson) as JsonObject ?? [],
        });
    }

    /// <summary>Starts the MLP classifier's training (seconds on this CPU). The LoRA fine-tuning runs from its own scripts.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult TrainMlp(string hidden, int epochs, double lr, [FromServices] MlpTrainer trainer)
    {
        var layers = (hidden ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => int.TryParse(h, out var n) ? n : -1).ToArray();
        var (runId, problem) = trainer.Start(layers, epochs, lr);
        if (problem is not null) TempData["Error"] = problem;
        else TempData["Success"] = $"Training {runId} started. It takes a few seconds; refresh to see its loss curve.";
        return RedirectToAction(nameof(Training));
    }

    // ---------------- predictions from the MLP classifier ----------------

    public async Task<IActionResult> Predict(AiLabPredictViewModel input, [FromServices] ArtifactSync sync, [FromServices] IAiLabRepository lab, CancellationToken ct)
    {
        await sync.SyncAsync(ct);
        var latest = (await lab.GetModelVersionsAsync(ct)).Where(m => m.Kind == ModelKinds.Classifier && m.ArtifactPath is not null && System.IO.File.Exists(m.ArtifactPath))
            .OrderByDescending(m => m.CreatedAt).FirstOrDefault();
        if (latest is null) { input.ModelProblem = "No classifier has been trained yet. Train one on the Training runs page."; return View(input); }
        try { input.Model = RiskMlpModel.Load(latest.ArtifactPath!); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException) { input.ModelProblem = "The latest classifier couldn't be read: " + ex.Message; return View(input); }

        if (input.Model.Features.Length != 7) { input.ModelProblem = $"The latest classifier ({input.Model.RunId}) takes {input.Model.Features.Length} inputs, not the questionnaire's five answers, age and income band."; input.Model = null; return View(input); }
        static int Clamp(int v, int lo, int hi) => Math.Clamp(v, lo, hi);
        input.Horizon = Clamp(input.Horizon, 1, 4); input.Reaction = Clamp(input.Reaction, 1, 4); input.Experience = Clamp(input.Experience, 1, 4);
        input.IncomeStability = Clamp(input.IncomeStability, 1, 4); input.Goal = Clamp(input.Goal, 1, 4); input.Age = Clamp(input.Age, 18, 90); input.IncomeBand = Clamp(input.IncomeBand, 1, 4);
        if (Request.Query.ContainsKey(nameof(input.Age)))
        {
            input.Probabilities = input.Model.Predict([input.Horizon, input.Reaction, input.Experience, input.IncomeStability, input.Goal, input.Age, input.IncomeBand]);
            input.RuleScore = input.Horizon + input.Reaction + input.Experience + input.IncomeStability + input.Goal;
            input.RuleProfile = RiskProfiler.FromScore(input.RuleScore.Value);
        }
        return View(input);
    }

    // ---------------- evaluations ----------------

    public async Task<IActionResult> Evaluations(int? id, [FromServices] ArtifactSync sync, [FromServices] IAiLabRepository lab, CancellationToken ct)
    {
        await sync.SyncAsync(ct);
        var runs = await lab.GetRagEvalRunsAsync(ct);
        var selected = id is { } i ? runs.FirstOrDefault(r => r.EvalRunId == i) : runs.FirstOrDefault();
        var tutor = (await lab.GetModelEvalRunsAsync(ct))
            .GroupBy(r => r.ModelName).Select(g => g.First())                       // newest first, so the latest of each model
            .Select(r => (Run: r, Report: JsonNode.Parse(r.MetricsJson) as JsonObject))
            .Where(x => x.Report is not null && (string?)x.Report["kind"] == "tutor-eval")
            .OrderBy(x => x.Run.ModelName.Contains("-ft", StringComparison.Ordinal)).ThenBy(x => x.Run.ModelName)
            .Select(x => (x.Run, x.Report!)).ToList();
        static bool FineTuned(ModelEvalRecord r) => r.ModelName.Contains("-ft", StringComparison.Ordinal);
        var ft = tutor.Select((e, i) => (e.Run, i)).Where(x => FineTuned(x.Run)).OrderByDescending(x => x.Run.CreatedAt).FirstOrDefault();
        var bas = ft.Run is null ? default : tutor.Select((e, i) => (e.Run, i))
            .Where(x => !FineTuned(x.Run) && x.Run.DatasetVersion == ft.Run.DatasetVersion).OrderByDescending(x => x.Run.CreatedAt).FirstOrDefault();
        return View(new AiLabEvaluationsViewModel
        {
            Runs = runs, Selected = selected, Report = selected is null ? null : JsonNode.Parse(selected.MetricsJson) as JsonObject, TutorEvals = tutor,
            Compare = ft.Run is not null && bas.Run is not null ? (bas.i, ft.i) : null,
        });
    }

    // ---------------- models and serving ----------------

    public async Task<IActionResult> Models([FromServices] ArtifactSync sync, [FromServices] IAiLabRepository lab, [FromServices] OllamaStatus ollama, CancellationToken ct)
    {
        await sync.SyncAsync(ct);
        var (up, served) = await ollama.GetAsync(ct);
        return View(new AiLabModelsViewModel
        {
            OllamaUp = up, Served = served, Versions = await lab.GetModelVersionsAsync(ct),
            ChatModel = chat.ModelName, EmbeddingModel = embedder.ModelName, TutorModel = ai.Value.TutorModel, SocraticModel = ai.Value.SocraticModel,
        });
    }

    private static readonly string[] AiOutcomesAll = [AiOutcomes.Answered, AiOutcomes.Abstained, AiOutcomes.Blocked, AiOutcomes.Fallback, AiOutcomes.Error];
}
