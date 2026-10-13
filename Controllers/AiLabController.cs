using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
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
        return View(new AiLabOverviewViewModel
        {
            Documents = docs.Count, ActiveDocuments = docs.Count(d => d.IsActive), Chunks = chunks.Count,
            EmbeddedChunks = chunks.Count(c => c.Embedding is not null && c.EmbeddingModel == embedder.ModelName), FlaggedChunks = chunks.Count(c => c.InjectionFlag),
            LastIngestion = (await knowledge.GetIngestionRunsAsync(1, ct)).FirstOrDefault(),
            RecentTraces = await traces.GetRecentAsync(8, ct: ct),
            EmbedderAvailable = await embedder.IsAvailableAsync(ct), ChatModelAvailable = await chat.IsAvailableAsync(ct),
            TutorAvailable = string.IsNullOrWhiteSpace(tutor) ? null : await chat.IsModelAvailableAsync(tutor, ct),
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

    private static readonly string[] AiOutcomesAll = [AiOutcomes.Answered, AiOutcomes.Abstained, AiOutcomes.Blocked, AiOutcomes.Fallback, AiOutcomes.Error];
}
