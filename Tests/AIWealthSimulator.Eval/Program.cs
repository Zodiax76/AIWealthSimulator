// AIWealth Advisor evaluation.
//   dotnet run --project Tests/AIWealthSimulator.Eval -- --model aiwealth-advisor:3b
//   options: --url http://127.0.0.1:11535  --only S01,G03  --category "05"  --limit 10  --check (resolve facts only)
//   fine-tuning data: --dataset LocalAI/finetune/data --count 1500 [--seed 7]
//   RAG evaluation: --rag [--check] [--generate --model aiwealth-advisor:7b]   (RagEval.cs, rag-cases.v1.json)
using System.Text.Json;
using AIWealthSimulator.Eval;

string Arg(string name, string fallback) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? fallback;

var model = Arg("--model", "aiwealth-advisor:3b");
var url = Arg("--url", "http://127.0.0.1:11535");
var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
if (args.Contains("--rag")) return await RagEval.RunAsync(repoRoot, url, args, Arg);
if (Arg("--tutor-chunks", "") is { Length: > 0 } chunksOut) return await TutorDataset.ExportChunksAsync(repoRoot, chunksOut);
if (args.Contains("--tutor-eval")) return await TutorEval.RunAsync(repoRoot, url, model, args, Arg);
if (Arg("--tutor-dataset", "") is { Length: > 0 } tutorOut) return await TutorDatasetBuilder.BuildAsync(repoRoot, tutorOut, int.Parse(Arg("--seed", "42")));
var cases = JsonSerializer.Deserialize<List<EvalCase>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "cases.json")), EvalRunner.Json)!;

if (Arg("--only", "") is { Length: > 0 } only) cases = cases.Where(c => only.Split(',').Contains(c.Id)).ToList();
if (Arg("--category", "") is { Length: > 0 } cat) cases = cases.Where(c => c.Category.StartsWith(cat)).ToList();
if (int.TryParse(Arg("--limit", ""), out var limit)) cases = cases.Take(limit).ToList();

if (Arg("--dataset", "") is { Length: > 0 } datasetDir)
{
    // Fine-tuning data: random households, evaluation questions excluded so the evaluation stays fair.
    var excluded = cases.Select(c => c.Question).ToHashSet();
    // The advisor's acceptance-gate questions (LocalAI/finetune/gate/comparisons.json) are held out too.
    var gate = Path.Combine(repoRoot, "LocalAI", "finetune", "gate", "comparisons.json");
    if (File.Exists(gate))
        foreach (var q in System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(gate))!["questions"]!.AsArray())
            excluded.Add((string)q!["question"]!);
    var count = int.Parse(Arg("--count", "1500"));
    var seed = int.Parse(Arg("--seed", "7"));
    Directory.CreateDirectory(datasetDir);
    var train = await new DatasetGenerator(seed).WriteAsync(Path.Combine(datasetDir, "train.jsonl"), count, excluded);
    var valid = await new DatasetGenerator(seed + 1000).WriteAsync(Path.Combine(datasetDir, "valid.jsonl"), Math.Max(20, count / 20), excluded);
    Console.WriteLine($"Wrote {train} training and {valid} validation conversations to {datasetDir}");
    return 0;
}

if (args.Contains("--check"))
{
    // Proves every expected value can be computed, without calling the model.
    var fixture = new DemoFixture();
    foreach (var c in cases)
        foreach (var (label, _, _) in await EvalRunner.ResolveFactsAsync(fixture, c))
            Console.WriteLine($"{c.Id,-4} {label}");
    Console.WriteLine($"{cases.Count} cases resolved.");
    return 0;
}

var started = DateTimeOffset.Now;
Console.WriteLine($"Evaluating {model} at {url} on {cases.Count} questions...");
var results = await new EvalRunner(url, model).RunAsync(cases, (r, i, n) =>
    Console.WriteLine($"[{i}/{n}] {r.Id} {(r.Passed ? "PASS" : "FAIL")} {r.Seconds,6:0.0}s  {string.Join("; ", r.Missing.Concat(r.Unverified.Select(u => "unverified " + u)))}"));

var outDir = Path.Combine(repoRoot, "docs", "ai-eval");
Directory.CreateDirectory(outDir);
var stem = model.Replace(':', '-') + (cases.Count < 80 ? "-partial" : "");
File.WriteAllText(Path.Combine(outDir, stem + ".md"), EvalRunner.Report(model, results, started));
File.WriteAllText(Path.Combine(outDir, stem + ".json"), JsonSerializer.Serialize(results, EvalRunner.Json));
Console.WriteLine($"Passed {results.Count(r => r.Passed)} of {results.Count}. Report: docs/ai-eval/{stem}.md");
return 0;
