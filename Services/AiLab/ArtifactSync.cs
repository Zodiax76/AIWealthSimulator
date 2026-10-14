using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.AiLab;

/// <summary>Where the AI Laboratory finds training runs, evaluation reports and the classifier's trainer (section "AiLab").
/// Relative paths are from the app's content root. Model files stay outside the repository and the database.</summary>
public class AiLabOptions
{
    public const string Section = "AiLab";
    /// <summary>Folders holding run folders (each with run.json and metrics.jsonl): this session's and the fine-tuning work's.</summary>
    public string[] RunFolders { get; set; } = ["../AIWealthSimulator-env/ai-platform/runs"];
    /// <summary>Where the evaluations write their JSON reports (rag-*.json, and tutor-*.json from the fine-tuning evaluation).</summary>
    public string ReportsFolder { get; set; } = "docs/ai-eval";
    /// <summary>More folders of reports to import, read after <see cref="ReportsFolder"/>.</summary>
    public string[] ExtraReportFolders { get; set; } = [];
    /// <summary>Folders of exported models (one folder per Ollama model, each with the export.json export_model.py writes).</summary>
    public string[] ModelFolders { get; set; } = ["../AIWealthSimulator-env/ai-platform/models"];
    /// <summary>The Python that trains the MLP classifier (the training venv beside the repository).</summary>
    public string PythonPath { get; set; } = "../AIWealthSimulator-env/train-venv/Scripts/python.exe";
    public string MlpScript { get; set; } = "LocalAI/ml/train_risk_mlp.py";
}

/// <summary>
/// Imports what the trainers and evaluations wrote into the database (TrainingRuns, TrainingMetrics, ModelVersions,
/// RagEvalRuns), so the AI Laboratory shows stored records of real runs. Only files that changed since the last import
/// are read again; a run still training is re-imported as it grows.
/// </summary>
public sealed class ArtifactSync(IAiLabRepository lab, ArtifactSyncState state, IOptions<AiLabOptions> options, IHostEnvironment env, ILogger<ArtifactSync> logger)
{
    private readonly AiLabOptions _o = options.Value;

    public string Resolve(string path) => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(env.ContentRootPath, path));
    public IEnumerable<string> RunRoots => _o.RunFolders.Select(Resolve).Where(Directory.Exists);
    public string PrimaryRunRoot => Resolve(_o.RunFolders.FirstOrDefault() ?? "../AIWealthSimulator-env/ai-platform/runs");

    public async Task SyncAsync(CancellationToken ct = default)
    {
        foreach (var root in RunRoots)
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var runJson = Path.Combine(dir, "run.json");
                if (!File.Exists(runJson)) continue;
                try { await ImportRunAsync(dir, ct); }
                catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
                {
                    logger.LogWarning(ex, "Couldn't import the run in {Folder}", dir);
                }
            }

        // Exports before evaluations, so an evaluation of a served model links to its model version.
        foreach (var root in _o.ModelFolders.Select(Resolve).Where(Directory.Exists))
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var export = Path.Combine(dir, "export.json");
                if (!File.Exists(export) || !Changed(export)) continue;
                try { await ImportExportAsync(export, ct); }
                catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
                {
                    logger.LogWarning(ex, "Couldn't import the model export {File}", export);
                }
            }

        foreach (var reports in new[] { _o.ReportsFolder }.Concat(_o.ExtraReportFolders).Select(Resolve).Where(Directory.Exists).Distinct())
            foreach (var file in Directory.EnumerateFiles(reports, "*.json"))
            {
                var name = Path.GetFileName(file);
                if (!(name.StartsWith("rag-", StringComparison.Ordinal) || name.StartsWith("tutor-", StringComparison.Ordinal)) || !Changed(file)) continue;
                try
                {
                    if (name.StartsWith("rag-", StringComparison.Ordinal)) await ImportRagReportAsync(file, ct);
                    else await ImportTutorReportAsync(file, ct);
                }
                catch (Exception ex) when (ex is JsonException or IOException or InvalidOperationException or FormatException)
                {
                    logger.LogWarning(ex, "Couldn't import the evaluation report {File}", file);
                }
            }
    }

    /// <summary>
    /// An exported model (export_model.py's export.json) becomes a chain of model versions, each pointing at its parent:
    /// the base model folder, the LoRA adapter and the merged model (fine-tuned only), the GGUF, and the Ollama model
    /// under its served name, so an evaluation of that name links to it. Files stay where they are; only paths, sizes and
    /// hashes are stored.
    /// </summary>
    private async Task ImportExportAsync(string file, CancellationToken ct)
    {
        var e = JsonNode.Parse(await File.ReadAllTextAsync(file, ct))!.AsObject();
        var name = (string)e["name"]!;
        var created = DateTimeOffset.Parse((string)e["created_at"]!, CultureInfo.InvariantCulture).UtcDateTime;
        var basePath = (string)e["base"]!;
        var baseName = "base/" + Path.GetFileName(basePath.TrimEnd('\\', '/'));

        async Task<int> Add(string n, string kind, int? parent, string? path, string? sha = null, long? size = null, string? licence = null, string? notes = null) =>
            await lab.UpsertModelVersionAsync(new ModelVersionRecord
            {
                Name = n, Kind = kind, BaseModel = baseName[5..], ParentId = parent, ArtifactPath = path, Sha256 = sha, SizeBytes = size,
                Licence = licence, Notes = notes, CreatedAt = created,
            }, ct);

        var parent = await Add(baseName, ModelKinds.BaseModel, null, basePath, licence: Licence(basePath), notes: "Base model folder, never modified.");
        if ((string?)e["adapter"] is { } adapter)
        {
            var weights = Path.Combine(adapter, "adapter_model.safetensors");
            parent = await Add(name + "/adapter", ModelKinds.LoraAdapter, parent, adapter, File.Exists(weights) ? await Sha256Async(weights, ct) : null,
                File.Exists(weights) ? new FileInfo(weights).Length : null, notes: "LoRA adapter with the lowest validation loss.");
            if ((string?)e["merged"] is { } merged)
                parent = await Add(name + "/merged", ModelKinds.MergedModel, parent, merged,
                    notes: "Base and adapter merged (PEFT merge_and_unload)" + ((e["versions"] as JsonObject)?.ToJsonString() is { } v ? ": " + v : "."));
        }
        var gguf = e["gguf"]!;
        parent = await Add(name + "/gguf", ModelKinds.Gguf, parent, (string?)gguf["path"], (string?)gguf["sha256"], (long?)gguf["bytes"],
            notes: $"GGUF{((string?)gguf["type"] is { } type ? " " + type : "")}, built with {((string?)gguf["llama_cpp_commit"] is { } c && !c.Contains(' ') ? "llama.cpp " + c : (string?)gguf["llama_cpp_commit"] ?? "an unrecorded tool")}.");
        await Add(name, ModelKinds.OllamaModel, parent, (string?)e["ollama"]?["modelfile"],
            notes: $"Served by the project Ollama ({(string?)e["ollama"]?["host"]}), "
                + ((string?)e["quantize"] is { } q && q != "none" ? $"quantised to {q} by Ollama." : "with the GGUF's own weights."));
    }

    /// <summary>The base model's licence when its folder says (an Apache or MIT LICENSE file), otherwise unknown.</summary>
    private static string? Licence(string folder)
    {
        var file = Path.Combine(folder, "LICENSE");
        if (!File.Exists(file)) return null;
        var head = string.Concat(File.ReadLines(file).Take(5));
        return head.Contains("Apache License", StringComparison.Ordinal) ? "Apache-2.0" : head.Contains("MIT License", StringComparison.Ordinal) ? "MIT" : null;
    }

    private static async Task<string> Sha256Async(string file, CancellationToken ct)
    {
        await using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    /// <summary>A tutor evaluation (Eval --tutor-eval): one model scored on the held-out split of the tutor dataset.</summary>
    private async Task ImportTutorReportAsync(string file, CancellationToken ct)
    {
        var text = await File.ReadAllTextAsync(file, ct);
        var report = JsonNode.Parse(text)!.AsObject();
        if ((string?)report["kind"] != "tutor-eval") return;
        var at = DateTimeOffset.Parse((string?)report["finished"] ?? (string)report["started"]!, CultureInfo.InvariantCulture).UtcDateTime;
        await lab.AddModelEvalRunAsync(new ModelEvalRecord
        {
            ModelName = (string)report["model"]!, DatasetVersion = (string?)report["dataset"] ?? "?", MetricsJson = text, ReportPath = file,
            CreatedAt = new DateTime(at.Ticks - at.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc),
        }, ct);
    }

    /// <summary>True when the file is new or has changed since this app last imported it.</summary>
    private bool Changed(params string[] files)
    {
        var key = string.Join("|", files);
        var stamp = files.Where(File.Exists).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
        if (state.Seen.TryGetValue(key, out var last) && last == stamp) return false;
        state.Seen[key] = stamp;
        return true;
    }

    private async Task ImportRunAsync(string dir, CancellationToken ct)
    {
        var runJson = Path.Combine(dir, "run.json");
        var metricsFile = Path.Combine(dir, "metrics.jsonl");
        if (!Changed(runJson, metricsFile)) return;

        var text = await File.ReadAllTextAsync(runJson, ct);
        var run = JsonNode.Parse(text)!.AsObject();
        var runId = (string?)run["run_id"] ?? Path.GetFileName(dir);
        var metrics = new List<TrainingMetricRecord>();
        if (File.Exists(metricsFile))
        {
            // Opened shared, because a trainer may still be appending to it.
            using var stream = new FileStream(metricsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (await reader.ReadLineAsync(ct) is { } line)
            {
                if (line.Length == 0 || JsonNode.Parse(line) is not JsonObject m || m["loss"] is null) continue;
                var extra = new JsonObject();
                foreach (var (k, v) in m) if (k is not ("step" or "split" or "epoch" or "loss")) extra[k] = v?.DeepClone();
                metrics.Add(new TrainingMetricRecord(runId, (int)m["step"]!, (string)m["split"]!, (double?)m["epoch"], (double)m["loss"]!, extra.Count == 0 ? null : extra.ToJsonString()));
            }
        }
        // A step logged twice (a restarted run) keeps its last value.
        metrics = [.. metrics.GroupBy(m => (m.Split, m.Step)).Select(g => g.Last())];

        DateTime? Date(string key) => (string?)run[key] is { } s && DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
        var kind = (string?)run["kind"] ?? "LoRA";
        await lab.UpsertTrainingRunAsync(new TrainingRunRecord
        {
            RunId = runId, Kind = kind is "MLP" ? "MLP" : "LoRA",
            DatasetVersion = (string?)run["dataset_version"],
            BaseModel = (string?)run["base_model"] ?? (string?)run["model"],
            ConfigJson = text, Status = (string?)run["status"] is { } s && s is "running" or "completed" or "stopped" or "failed" ? s : "running",
            StartedAt = Date("started_at") ?? File.GetCreationTimeUtc(runJson), FinishedAt = Date("finished_at"),
            Steps = (int?)run["last_step"] ?? (int?)run["epochs_run"] ?? metrics.Where(m => m.Split == "train").Select(m => (int?)m.Step).Max(),
            BestValidLoss = (double?)run["best_valid_loss"], RunFolder = dir,
        }, metrics, ct);

        var modelJson = Path.Combine(dir, "model.json");
        if (kind == "MLP" && File.Exists(modelJson))
        {
            var bytes = await File.ReadAllBytesAsync(modelJson, ct);
            var test = run["test"]; var baseline = run["baseline_rule"];
            await lab.UpsertModelVersionAsync(new ModelVersionRecord
            {
                Name = "risk-mlp/" + runId, Kind = ModelKinds.Classifier, BaseModel = (string?)run["model"], ArtifactPath = modelJson,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), SizeBytes = bytes.Length, Licence = "project (synthetic data)",
                Notes = $"Experimental risk-profile classifier. Test accuracy {(double?)test?["accuracy"]:P1}, macro F1 {(double?)test?["macro_f1"]:0.000}; questionnaire rule {(double?)baseline?["accuracy"]:P1}.",
                CreatedAt = Date("finished_at") ?? DateTime.UtcNow,
            }, ct);
        }
    }

    private async Task ImportRagReportAsync(string file, CancellationToken ct)
    {
        var text = await File.ReadAllTextAsync(file, ct);
        var report = JsonNode.Parse(text)!.AsObject();
        var runAt = DateTimeOffset.Parse((string)report["runAt"]!, CultureInfo.InvariantCulture).UtcDateTime;
        var model = (string?)report["generation"]?["model"];
        await lab.AddRagEvalRunAsync(new RagEvalRecord
        {
            DatasetVersion = (string?)report["datasetVersion"] ?? "?", ConfigJson = report["config"]?.ToJsonString() ?? "{}",
            MetricsJson = text, ModelName = model, CreatedAt = new DateTime(runAt.Ticks - runAt.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc),
        }, ct);
    }
}

/// <summary>What this app instance has already imported (a singleton), so unchanged files aren't read again.</summary>
public sealed class ArtifactSyncState
{
    public ConcurrentDictionary<string, DateTime> Seen { get; } = new();
}
