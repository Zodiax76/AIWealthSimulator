using System.Text.Json;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services.AiLab;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Tests;

/// <summary>Run folders as the two trainers write them, built in a temporary folder.</summary>
public static class LabFixtures
{
    public static string NewRoot() { var d = Path.Combine(Path.GetTempPath(), "aiws-lab-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(d); return d; }

    /// <summary>An MLP run: 2 features → 2 hidden units → 2 classes, with weights simple enough to check by hand.</summary>
    public static string MlpRun(string root, string runId = "mlp-test-1")
    {
        var dir = Path.Combine(root, runId);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "run.json"), JsonSerializer.Serialize(new
        {
            run_id = runId, kind = "MLP", status = "completed", started_at = "2026-10-13T09:00:00+00:00", finished_at = "2026-10-13T09:00:05+00:00",
            model = "MLP 2-2-2", classes = new[] { "Low", "High" }, epochs_run = 3, best_epoch = 2, best_valid_loss = 0.31,
            test = new { accuracy = 0.9, macro_f1 = 0.88, confusion = new[] { new[] { 9, 1 }, new[] { 1, 9 } } }, baseline_rule = new { accuracy = 0.8, macro_f1 = 0.78 },
            data = new { test = 20 },
        }));
        File.WriteAllLines(Path.Combine(dir, "metrics.jsonl"), Enumerable.Range(1, 3).SelectMany(e => new[]
        {
            JsonSerializer.Serialize(new { step = e, epoch = e, split = "train", loss = 0.7 / e, accuracy = 0.6 + e * 0.1 }),
            JsonSerializer.Serialize(new { step = e, epoch = e, split = "valid", loss = 0.6 / e, accuracy = 0.55 + e * 0.1 }),
        }));
        File.WriteAllText(Path.Combine(dir, "model.json"), JsonSerializer.Serialize(new
        {
            kind = "risk-mlp", run_id = runId, features = new[] { "a", "b" }, classes = new[] { "Low", "High" },
            mean = new[] { 1.0, 0.0 }, std = new[] { 2.0, 1.0 },
            layers = new object[]
            {
                new { weights = new[] { new[] { 1.0, 0.0 }, new[] { 0.0, -1.0 } }, bias = new[] { 0.0, 0.5 } },
                new { weights = new[] { new[] { 1.0, 1.0 }, new[] { -1.0, 2.0 } }, bias = new[] { 0.0, 0.0 } },
            },
            test_accuracy = 0.9, baseline_accuracy = 0.8,
        }));
        return dir;
    }

    /// <summary>A classifier with the real input shape (five answers, age, income band → five profiles), finished after
    /// the 2-input one, so it is the latest. Its weights are small fixed numbers: enough to run the page, not a trained model.</summary>
    public static string Mlp7Run(string root, string runId = "mlp-test-7")
    {
        var dir = Path.Combine(root, runId);
        Directory.CreateDirectory(dir);
        string[] profiles = ["Conservative", "Moderate", "Balanced", "Growth", "Aggressive"];
        File.WriteAllText(Path.Combine(dir, "run.json"), JsonSerializer.Serialize(new
        {
            run_id = runId, kind = "MLP", status = "completed", started_at = "2026-10-13T09:10:00+00:00", finished_at = "2026-10-13T09:10:05+00:00",
            model = "MLP 7-3-5", classes = profiles, epochs_run = 1, best_valid_loss = 1.2,
            test = new { accuracy = 0.5, macro_f1 = 0.4, confusion = new int[5][].Select(_ => new int[5]).ToArray() }, baseline_rule = new { accuracy = 0.6, macro_f1 = 0.5 },
        }));
        File.WriteAllText(Path.Combine(dir, "metrics.jsonl"), JsonSerializer.Serialize(new { step = 1, epoch = 1, split = "train", loss = 1.3 }));
        File.WriteAllText(Path.Combine(dir, "model.json"), JsonSerializer.Serialize(new
        {
            kind = "risk-mlp", run_id = runId, features = new[] { "horizon", "reaction", "experience", "income_stability", "goal", "age", "income_band" }, classes = profiles,
            mean = new[] { 2.5, 2.5, 2.5, 2.5, 2.5, 45, 2.5 }, std = new[] { 1.0, 1, 1, 1, 1, 14, 1.1 },
            layers = new object[]
            {
                new { weights = Enumerable.Range(0, 3).Select(i => Enumerable.Range(0, 7).Select(j => (i + j) % 3 == 0 ? 0.5 : -0.25).ToArray()).ToArray(), bias = new[] { 0.1, 0.0, -0.1 } },
                new { weights = Enumerable.Range(0, 5).Select(i => Enumerable.Range(0, 3).Select(j => i == j ? 1.0 : 0.2 * (i - 2)).ToArray()).ToArray(), bias = new[] { 0.0, 0.1, 0.2, 0.1, 0.0 } },
            },
            test_accuracy = 0.5, baseline_accuracy = 0.6,
        }));
        return dir;
    }

    /// <summary>A LoRA run in train_lora.py's shape: train loss every step, validation every second step.</summary>
    public static string LoraRun(string root, string runId = "lora-test-1", string status = "running", int steps = 4, string kind = "LoRA", string? notes = null)
    {
        var dir = Path.Combine(root, runId);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "run.json"), JsonSerializer.Serialize(new
        {
            run_id = runId, kind, status, started_at = "2026-10-13T10:00:00+00:00", base_model = "Qwen2.5-0.5B-Instruct",
            last_step = steps, best_valid_loss = 0.5, parameters = new { trainable = 8798208, total = 502830976 }, notes,
        }));
        File.WriteAllLines(Path.Combine(dir, "metrics.jsonl"), Enumerable.Range(1, steps).SelectMany(s =>
            new[] { JsonSerializer.Serialize(new { step = s, epoch = s / 10.0, split = "train", loss = 1.0 / s, lr = 0.0002 }) }
                .Concat(s % 2 == 0 ? [JsonSerializer.Serialize(new { step = s, epoch = s / 10.0, split = "valid", loss = 1.1 / s })] : [])));
        return dir;
    }

    /// <summary>A tutor evaluation report in the shape the fine-tuning evaluation writes (Eval --tutor-eval).</summary>
    public static string TutorReport(string folder, string model, double qa, double quiz, string finished = "2026-10-13T20:00:00+05:30")
    {
        var file = Path.Combine(folder, $"tutor-{model.Replace(':', '-')}.json");
        File.WriteAllText(file, JsonSerializer.Serialize(new
        {
            kind = "tutor-eval", model, dataset = "tutor-ds-v1", split = "test", started = "2026-10-13T19:30:00+05:30", finished, examples = 4,
            summary = new Dictionary<string, object>
            {
                ["qa"] = new { n = 2, pass_percent = qa, median_seconds = 3.5, accepted_percent = qa },
                ["quiz"] = new { n = 2, pass_percent = quiz, median_seconds = 6.1, valid_json_percent = 100.0 },
                ["overall_pass_percent"] = (qa + quiz) / 2, ["median_seconds"] = 4.2,
            },
            results = new[] { new { id = "qa-1", task = "qa", pass = qa > 0, why = "", seconds = 3.5, reply = "…", reference = "…" } },
        }));
        return file;
    }

    /// <summary>An exported model as export_model.py records it: a base folder, and for a fine-tuned model an adapter and a
    /// merged folder, then the GGUF and the Ollama model.</summary>
    public static string Export(string modelsRoot, string name, bool fineTuned)
    {
        var dir = Path.Combine(modelsRoot, name.Replace(':', '_'));
        var baseDir = Path.Combine(modelsRoot, "..", "Qwen2.5-0.5B-Instruct");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(baseDir);
        File.WriteAllText(Path.Combine(baseDir, "LICENSE"), "                                 Apache License\n                           Version 2.0, January 2004");
        var adapter = Path.Combine(dir, "..", "adapter-" + name.Replace(':', '_'));
        if (fineTuned) { Directory.CreateDirectory(adapter); File.WriteAllText(Path.Combine(adapter, "adapter_model.safetensors"), "weights"); }
        File.WriteAllText(Path.Combine(dir, "export.json"), JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["name"] = name, ["created_at"] = "2026-10-13T19:00:00+00:00", ["base"] = Path.GetFullPath(baseDir),
            ["adapter"] = fineTuned ? Path.GetFullPath(adapter) : null, ["quantize"] = "q8_0",
            ["merged"] = fineTuned ? Path.Combine(dir, "merged") : null,
            ["gguf"] = new { path = Path.Combine(dir, "m-f16.gguf"), bytes = 994_156_544L, sha256 = new string('a', 64), llama_cpp_commit = "abc1234" },
            ["ollama"] = new { host = "127.0.0.1:11535", model = name, modelfile = Path.Combine(dir, "Modelfile") },
        }));
        return dir;
    }

    public static ArtifactSync Sync(IAiLabRepository repo, string runsRoot, string reportsFolder, string? modelsRoot = null) =>
        new(repo, new ArtifactSyncState(), Options.Create(new AiLabOptions { RunFolders = [runsRoot], ReportsFolder = reportsFolder, ModelFolders = modelsRoot is null ? [] : [modelsRoot] }),
            new HostingEnvironment { ContentRootPath = Path.GetTempPath() }, NullLogger<ArtifactSync>.Instance);
}

public class RiskMlpTests
{
    [Fact]
    public void The_forward_pass_scales_applies_relu_and_softmax_as_pytorch_does()
    {
        var model = RiskMlpModel.Load(Path.Combine(LabFixtures.MlpRun(LabFixtures.NewRoot()), "model.json"));

        // Input (3, 2): scaled ((3−1)/2, (2−0)/1) = (1, 2). Hidden: ReLU(1·1 + 0·2 + 0, 0·1 − 1·2 + 0.5) = (1, 0).
        // Output: (1·1 + 1·0, −1·1 + 2·0) = (1, −1); softmax = (e/(e + 1/e), (1/e)/(e + 1/e)).
        var p = model.Predict([3, 2]);

        var expected = Math.Exp(1) / (Math.Exp(1) + Math.Exp(-1));
        Assert.Equal(expected, p[0], 10);
        Assert.Equal(1 - expected, p[1], 10);
    }

    [Fact]
    public void A_model_whose_layer_shapes_dont_fit_is_refused()
    {
        var dir = LabFixtures.MlpRun(LabFixtures.NewRoot());
        var path = Path.Combine(dir, "model.json");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"bias\":[0,0.5]", "\"bias\":[0,0.5,1]"));

        Assert.Throws<InvalidDataException>(() => RiskMlpModel.Load(path));
    }

    [Theory]
    [InlineData(new[] { 0 }, 100, 0.001, "hidden layers")]
    [InlineData(new[] { 32 }, 3, 0.001, "epochs")]
    [InlineData(new[] { 32 }, 100, 0.5, "learning rate")]
    public void The_trainer_refuses_settings_outside_its_limits_without_starting_anything(int[] hidden, int epochs, double lr, string why)
    {
        var trainer = new MlpTrainer(LabFixtures.Sync(new DemoDataStore(), LabFixtures.NewRoot(), "none"), Options.Create(new AiLabOptions()), NullLogger<MlpTrainer>.Instance);

        var (runId, problem) = trainer.Start(hidden, epochs, lr);

        Assert.Null(runId);
        Assert.Contains(why, problem);
        Assert.False(trainer.IsRunning);
    }
}

public class ArtifactSyncTests
{
    [Fact]
    public async Task An_mlp_run_is_imported_with_its_losses_and_its_classifier_becomes_a_model_version()
    {
        var store = new DemoDataStore();
        var root = LabFixtures.NewRoot();
        LabFixtures.MlpRun(root);

        await LabFixtures.Sync(store, root, "none").SyncAsync();
        var run = (await store.GetTrainingRunAsync("mlp-test-1"))!;
        var metrics = await store.GetTrainingMetricsAsync("mlp-test-1");
        var model = (await store.GetModelVersionsAsync()).Single();

        Assert.Equal(("MLP", "completed", 3, 0.31), (run.Kind, run.Status, run.Steps!.Value, run.BestValidLoss!.Value));
        Assert.Equal(6, metrics.Count);
        Assert.Contains("\"accuracy\"", metrics.First(m => m.Split == "valid").Extra);
        Assert.Equal(("risk-mlp/mlp-test-1", ModelKinds.Classifier), (model.Name, model.Kind));
        Assert.Equal(64, model.Sha256!.Length);
        Assert.Contains("Test accuracy 90.0%", model.Notes);
    }

    [Fact]
    public async Task A_lora_run_still_training_is_imported_again_as_it_grows_and_unchanged_files_are_skipped()
    {
        var store = new DemoDataStore();
        var root = LabFixtures.NewRoot();
        LabFixtures.LoraRun(root, steps: 4);
        var sync = LabFixtures.Sync(store, root, "none");

        await sync.SyncAsync();
        var first = await store.GetTrainingMetricsAsync("lora-test-1");
        await sync.SyncAsync();                                     // nothing changed: nothing re-read
        File.SetLastWriteTimeUtc(Path.Combine(LabFixtures.LoraRun(root, steps: 6, status: "completed"), "metrics.jsonl"), DateTime.UtcNow.AddMinutes(1));
        await sync.SyncAsync();
        var second = await store.GetTrainingMetricsAsync("lora-test-1");

        Assert.Equal((4, 2), (first.Count(m => m.Split == "train"), first.Count(m => m.Split == "valid")));
        Assert.Equal((6, 3), (second.Count(m => m.Split == "train"), second.Count(m => m.Split == "valid")));
        Assert.Equal("completed", (await store.GetTrainingRunAsync("lora-test-1"))!.Status);
    }

    [Fact]
    public async Task A_rag_evaluation_report_is_stored_once()
    {
        var store = new DemoDataStore();
        var reports = LabFixtures.NewRoot();
        File.WriteAllText(Path.Combine(reports, "rag-retrieval.json"), """{"datasetVersion":"rag-v1","runAt":"2026-10-13T14:04:11.5+05:30","config":{"chosenFloor":0.65},"ranking":[]}""");
        var sync = LabFixtures.Sync(store, LabFixtures.NewRoot(), reports);

        await sync.SyncAsync();
        await LabFixtures.Sync(store, LabFixtures.NewRoot(), reports).SyncAsync();     // another import of the same file

        var run = Assert.Single(await store.GetRagEvalRunsAsync());
        Assert.Equal(("rag-v1", new DateTime(2026, 10, 13, 8, 34, 11)), (run.DatasetVersion, run.CreatedAt));
        Assert.Contains("0.65", run.ConfigJson);
    }

    [Fact]
    public async Task An_exported_model_is_recorded_as_a_chain_from_the_base_model_to_the_served_ollama_model()
    {
        var store = new DemoDataStore();
        var models = Path.Combine(LabFixtures.NewRoot(), "models");
        LabFixtures.Export(models, "aiwealth-tutor:0.5b-base", fineTuned: false);
        LabFixtures.Export(models, "aiwealth-tutor:0.5b-ft", fineTuned: true);

        await LabFixtures.Sync(store, LabFixtures.NewRoot(), "none", models).SyncAsync();
        await LabFixtures.Sync(store, LabFixtures.NewRoot(), "none", models).SyncAsync();      // again: upserted, not duplicated
        var all = await store.GetModelVersionsAsync();
        ModelVersionRecord Named(string n) => all.Single(m => m.Name == n);

        Assert.Equal(7, all.Count);                     // one shared base; GGUF → Ollama for the base export; adapter → merged → GGUF → Ollama for the fine-tuned one
        var baseModel = Named("base/Qwen2.5-0.5B-Instruct");
        Assert.Equal((ModelKinds.BaseModel, "Apache-2.0"), (baseModel.Kind, baseModel.Licence));
        var adapter = Named("aiwealth-tutor:0.5b-ft/adapter");
        var merged = Named("aiwealth-tutor:0.5b-ft/merged");
        var gguf = Named("aiwealth-tutor:0.5b-ft/gguf");
        var served = Named("aiwealth-tutor:0.5b-ft");
        Assert.Equal((ModelKinds.LoraAdapter, baseModel.ModelVersionId), (adapter.Kind, adapter.ParentId));
        Assert.Equal(64, adapter.Sha256!.Length);       // the adapter weights' own hash
        Assert.Equal((ModelKinds.MergedModel, adapter.ModelVersionId), (merged.Kind, merged.ParentId));
        Assert.Equal((ModelKinds.Gguf, merged.ModelVersionId, 994_156_544L), (gguf.Kind, gguf.ParentId, gguf.SizeBytes!.Value));
        Assert.Contains("abc1234", gguf.Notes);
        Assert.Equal((ModelKinds.OllamaModel, gguf.ModelVersionId), (served.Kind, served.ParentId));
        Assert.Equal(Named("aiwealth-tutor:0.5b-base/gguf").ModelVersionId, Named("aiwealth-tutor:0.5b-base").ParentId);
        Assert.Equal(baseModel.ModelVersionId, Named("aiwealth-tutor:0.5b-base/gguf").ParentId);
    }

    [Fact]
    public async Task Tutor_evaluation_reports_are_stored_once_per_model_as_model_evaluations()
    {
        var store = new DemoDataStore();
        var reports = LabFixtures.NewRoot();
        LabFixtures.TutorReport(reports, "aiwealth-tutor:0.5b-base", qa: 40, quiz: 25);
        LabFixtures.TutorReport(reports, "aiwealth-tutor:0.5b-ft", qa: 80, quiz: 75);

        await LabFixtures.Sync(store, LabFixtures.NewRoot(), reports).SyncAsync();
        await LabFixtures.Sync(store, LabFixtures.NewRoot(), reports).SyncAsync();     // the same files again

        var runs = await store.GetModelEvalRunsAsync();
        Assert.Equal(["aiwealth-tutor:0.5b-base", "aiwealth-tutor:0.5b-ft"], runs.Select(r => r.ModelName).Order());
        Assert.All(runs, r => Assert.Equal(("tutor-ds-v1", new DateTime(2026, 10, 13, 14, 30, 0)), (r.DatasetVersion, r.CreatedAt)));
        Assert.EndsWith("tutor-aiwealth-tutor-0.5b-ft.json", runs.Single(r => r.ModelName.EndsWith("-ft")).ReportPath);
        Assert.Contains("\"overall_pass_percent\":77.5", runs.Single(r => r.ModelName.EndsWith("-ft")).MetricsJson);
    }
}

/// <summary>The lab records on the demo store and on SQL Server.</summary>
public abstract class AiLabContract
{
    protected abstract IAiLabRepository NewRepository();
    protected virtual void SkipIfUnavailable() { }

    [SkippableFact]
    public async Task A_run_and_its_metrics_are_replaced_on_reimport_and_model_versions_are_upserted_by_name()
    {
        SkipIfUnavailable();
        var repo = NewRepository();
        var id = "t-" + Guid.NewGuid().ToString("N")[..10];
        var run = new TrainingRunRecord { RunId = id, Kind = "LoRA", BaseModel = "Qwen2.5-0.5B-Instruct", ConfigJson = "{}", Status = "running", StartedAt = new DateTime(2026, 10, 13, 10, 0, 0), Steps = 1, BestValidLoss = 0.9 };

        await repo.UpsertTrainingRunAsync(run, [new(id, 1, "train", 0.1, 1.2, null)]);
        run.Status = "completed"; run.Steps = 2; run.BestValidLoss = 0.7;
        await repo.UpsertTrainingRunAsync(run, [new(id, 1, "train", 0.1, 1.2, null), new(id, 2, "train", 0.2, 0.9, """{"lr":0.0001}"""), new(id, 2, "valid", 0.2, 0.7, null)]);
        var name = "test-model-" + id;
        var first = await repo.UpsertModelVersionAsync(new ModelVersionRecord { Name = name, Kind = ModelKinds.Gguf, SizeBytes = 10, CreatedAt = new DateTime(2026, 10, 13) });
        var second = await repo.UpsertModelVersionAsync(new ModelVersionRecord { Name = name, Kind = ModelKinds.Gguf, SizeBytes = 20, CreatedAt = new DateTime(2026, 10, 13) });

        var back = (await repo.GetTrainingRunAsync(id))!;
        Assert.Equal(("completed", 2, 0.7), (back.Status, back.Steps!.Value, back.BestValidLoss!.Value));
        Assert.Equal(3, (await repo.GetTrainingMetricsAsync(id)).Count);
        Assert.Equal(first, second);
        Assert.Equal(20, (await repo.GetModelVersionsAsync()).Single(m => m.Name == name).SizeBytes);
    }

    [SkippableFact]
    public async Task The_same_evaluation_run_is_not_stored_twice()
    {
        SkipIfUnavailable();
        var repo = NewRepository();
        var at = new DateTime(2026, 10, 13, 12, 0, 0).AddSeconds(Random.Shared.Next(100_000));
        var run = new RagEvalRecord { DatasetVersion = "rag-test", ConfigJson = "{}", MetricsJson = "{}", ModelName = "m", CreatedAt = at };

        Assert.True(await repo.AddRagEvalRunAsync(run));
        Assert.False(await repo.AddRagEvalRunAsync(new RagEvalRecord { DatasetVersion = "rag-test", ConfigJson = "{}", MetricsJson = "{}", ModelName = "m", CreatedAt = at }));
        Assert.Single(await repo.GetRagEvalRunsAsync(), r => r.DatasetVersion == "rag-test" && r.CreatedAt == at);
    }

    [SkippableFact]
    public async Task A_model_evaluation_is_stored_once_per_model_dataset_and_time()
    {
        SkipIfUnavailable();
        var repo = NewRepository();
        var at = new DateTime(2026, 10, 13, 12, 0, 0).AddSeconds(Random.Shared.Next(100_000));
        var model = "test-tutor-" + Guid.NewGuid().ToString("N")[..8];
        ModelEvalRecord Eval() => new() { ModelName = model, DatasetVersion = "tutor-test", MetricsJson = """{"summary":{}}""", ReportPath = "x.json", CreatedAt = at };

        Assert.True(await repo.AddModelEvalRunAsync(Eval()));
        Assert.False(await repo.AddModelEvalRunAsync(Eval()));
        var back = Assert.Single(await repo.GetModelEvalRunsAsync(), r => r.ModelName == model);
        Assert.Equal(("tutor-test", at, "x.json"), (back.DatasetVersion, back.CreatedAt, back.ReportPath));
    }
}

public sealed class InMemoryAiLabTests : AiLabContract
{
    protected override IAiLabRepository NewRepository() => new DemoDataStore();
}

[Collection("Sql")]
public sealed class SqlAiLabTests(SqlTestDatabase database) : AiLabContract
{
    protected override IAiLabRepository NewRepository() => new AiLabRepository(database.Db);
    protected override void SkipIfUnavailable() => Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");
}
