using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIWealthSimulator.Data;
using AIWealthSimulator.Services;
using AIWealthSimulator.Services.Rag;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Eval;

public sealed class RagCase
{
    public string Id { get; set; } = "";
    public string Split { get; set; } = "test";
    public string Question { get; set; } = "";
    public bool Answerable { get; set; } = true;
    public string? Doc { get; set; }
    public string? Evidence { get; set; }
    public List<List<string>> Facts { get; set; } = [];
}

public sealed class RagCaseFile
{
    public string Version { get; set; } = "";
    public List<RagCase> Cases { get; set; } = [];
}

/// <summary>Ranking metrics for one retrieval mode over the answerable test questions.</summary>
public record RankingMetrics(string Mode, int Questions, double HitAtK, double RecallAtK, double PrecisionAtK, double Mrr, double NdcgAtK, double MedianMs);

/// <summary>Evidence decisions at one similarity floor: answerable questions that kept a relevant passage, and
/// unanswerable ones left with nothing.</summary>
public record FloorMetrics(double Floor, double AnswerableWithEvidence, double UnanswerableWithout, double Balanced);

/// <summary>One question answered by a model and validated.</summary>
public record AnswerResult(string Id, bool Answerable, int Sources, bool SchemaValid, bool Accepted, bool Abstained, int ValidCitations, int InvalidCitations,
    double Coverage, bool FactsPresent, double Seconds, string Answer, IReadOnlyList<string> Problems);

/// <summary>
/// The RAG evaluation (docs/ai-platform/02-STAGE2-DESIGN.md §2): ingests KnowledgeBase/ with the real embedding model,
/// then measures retrieval (an ablation of vector only, BM25 only, hybrid, and hybrid with MMR), tunes the evidence floor
/// on the dev split only and reports it on the test split, and, with --generate, has a model answer the test questions
/// and validates every citation. Every number in the report comes from this run.
///   dotnet run --project Tests/AIWealthSimulator.Eval -- --rag [--generate --model aiwealth-advisor:7b] [--url http://127.0.0.1:11535]
/// </summary>
public static class RagEval
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private const int K = 4;

    public static async Task<int> RunAsync(string repoRoot, string url, string[] args, Func<string, string, string> arg)
    {
        var file = JsonSerializer.Deserialize<RagCaseFile>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rag-cases.v1.json")), Json)!;
        var options = new RagOptions { KnowledgeFolder = "KnowledgeBase", TopK = K };
        var http = new HttpClient { BaseAddress = new Uri(url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(10) };
        var embedder = new OllamaEmbedder(http, Options.Create(options));
        if (!await embedder.IsAvailableAsync()) { Console.Error.WriteLine($"{options.EmbeddingModel} isn't available at {url}. Start the AI with LocalAI\\start-ai.ps1."); return 1; }

        // 1. Ingest the real corpus, in memory, with the real embedding model.
        var store = new DemoDataStore();
        var ingestion = new DocumentIngestion(store, embedder, Options.Create(options), new HostingEnvironment { ContentRootPath = repoRoot },
            TimeProvider.System, NullLogger<DocumentIngestion>.Instance);
        var watch = Stopwatch.StartNew();
        var report = await ingestion.IngestFolderAsync("eval");
        var ingestSeconds = watch.Elapsed.TotalSeconds;
        var chunks = await store.GetCurrentChunksAsync();
        Console.WriteLine($"Ingested {report.Run.Seen} files, {chunks.Count} chunks, {report.Run.ChunksEmbedded} embedded with {options.EmbeddingModel} in {ingestSeconds:0.0} s.");

        // 2. Labels: every answerable case must point at real chunks, or the evaluation itself is wrong.
        var relevant = new Dictionary<string, HashSet<long>>();
        foreach (var c in file.Cases.Where(c => c.Answerable))
        {
            var ids = chunks.Where(ch => ch.DocKey == c.Doc && Norm(ch.Text).Contains(Norm(c.Evidence!), StringComparison.Ordinal)).Select(ch => ch.ChunkId).ToHashSet();
            if (ids.Count == 0) { Console.Error.WriteLine($"{c.Id}: no chunk of {c.Doc} contains \"{c.Evidence}\". Fix the case file."); return 1; }
            relevant[c.Id] = ids;
        }
        if (args.Contains("--check")) { Console.WriteLine($"{file.Cases.Count} cases; every evidence phrase found ({relevant.Values.Sum(v => v.Count)} relevant chunks)."); return 0; }

        var retriever = new Retriever(store, embedder, Options.Create(options), NullLogger<Retriever>.Instance);
        var test = file.Cases.Where(c => c.Split == "test").ToList();
        var dev = file.Cases.Where(c => c.Split == "dev").ToList();

        // 3. Ranking ablation on the answerable test questions, with no evidence floor (pure ranking).
        var ranking = new List<RankingMetrics>();
        foreach (var mode in new[] { RetrievalMode.VectorOnly, RetrievalMode.Bm25Only, RetrievalMode.HybridNoMmr, RetrievalMode.Hybrid })
        {
            var rows = new List<(double Hit, double Recall, double Precision, double Rr, double Ndcg, long Ms)>();
            foreach (var c in test.Where(c => c.Answerable))
            {
                var r = await retriever.RetrieveAsync(new RetrievalQuery(c.Question, TopK: K, Mode: mode, ApplyRelevanceFloor: false));
                rows.Add(Score(r.Sources.Select(s => s.Chunk.ChunkId).ToList(), relevant[c.Id]) is var s ? (s.Hit, s.Recall, s.Precision, s.Rr, s.Ndcg, r.ElapsedMs) : default);
            }
            ranking.Add(new RankingMetrics(Name(mode), rows.Count, rows.Average(x => x.Hit), rows.Average(x => x.Recall), rows.Average(x => x.Precision),
                rows.Average(x => x.Rr), rows.Average(x => x.Ndcg), Median(rows.Select(x => (double)x.Ms))));
            Console.WriteLine($"{Name(mode),-18} hit@{K} {rows.Average(x => x.Hit):P0}  recall@{K} {rows.Average(x => x.Recall):P0}  MRR {rows.Average(x => x.Rr):0.000}");
        }

        // 4. The evidence floor: chosen on dev, reported on test.
        async Task<FloorMetrics> AtFloor(double floor, List<RagCase> set)
        {
            int answerableOk = 0, answerable = 0, unanswerableOk = 0, unanswerable = 0;
            foreach (var c in set)
            {
                var r = await retriever.RetrieveAsync(new RetrievalQuery(c.Question, TopK: K, MinSimilarity: floor));
                if (c.Answerable) { answerable++; if (r.Sources.Any(s => relevant[c.Id].Contains(s.Chunk.ChunkId))) answerableOk++; }
                else { unanswerable++; if (!r.HasEvidence) unanswerableOk++; }
            }
            double a = answerable == 0 ? 0 : (double)answerableOk / answerable, u = unanswerable == 0 ? 0 : (double)unanswerableOk / unanswerable;
            return new FloorMetrics(floor, a, u, (a + u) / 2);
        }
        var sweep = new List<FloorMetrics>();
        for (var f = 0.40; f <= 0.801; f += 0.025) sweep.Add(await AtFloor(Math.Round(f, 3), dev));
        var best = sweep.Max(s => s.Balanced);
        var chosen = sweep.Where(s => s.Balanced == best).OrderBy(s => s.Floor).ToList()[sweep.Count(s => s.Balanced == best) / 2];   // the middle of the best plateau
        var onTest = await AtFloor(chosen.Floor, test);
        var configured = await AtFloor(options.MinSimilarity, test);
        Console.WriteLine($"Evidence floor chosen on dev: {chosen.Floor:0.000} (balanced {chosen.Balanced:P0}); on test: answerable kept {onTest.AnswerableWithEvidence:P0}, unanswerable rejected {onTest.UnanswerableWithout:P0}.");

        // 5. Answers from a model, validated (optional: slow on a CPU).
        List<AnswerResult>? answers = null;
        var model = arg("--model", "aiwealth-advisor:7b");
        if (args.Contains("--generate"))
        {
            var chat = new OllamaChatModel(http, Options.Create(new LocalAiOptions { BaseUrl = url, Model = model, Temperature = 0.1, TimeoutSeconds = 600 }));
            if (!await chat.IsAvailableAsync()) { Console.Error.WriteLine($"{model} isn't installed at {url}."); return 1; }
            answers = [];
            var i = 0;
            foreach (var c in test)
            {
                i++;
                var t = Stopwatch.StartNew();
                var r = await retriever.RetrieveAsync(new RetrievalQuery(c.Question, TopK: K, MinSimilarity: chosen.Floor));
                AnswerResult result;
                if (!r.HasEvidence)
                {
                    // The pipeline abstains without calling the model when nothing relevant was retrieved.
                    result = new AnswerResult(c.Id, c.Answerable, 0, true, false, true, 0, 0, 0, false, t.Elapsed.TotalSeconds, GroundedAnswers.AbstainText, ["no evidence retrieved"]);
                }
                else
                {
                    var reply = await chat.ChatAsync(GroundedAnswers.Messages(c.Question, r.Sources), [], new ChatRequestOptions(JsonSchema: GroundedAnswers.JsonSchema));
                    var parsed = GroundedAnswers.Parse(reply.Content, out var problem);
                    if (parsed is null)
                        result = new AnswerResult(c.Id, c.Answerable, r.Sources.Count, false, false, false, 0, 0, 0, false, t.Elapsed.TotalSeconds, reply.Content, [problem!]);
                    else
                    {
                        var v = GroundedAnswers.Validate(parsed, r.Sources);
                        var facts = v.Accepted && c.Facts.All(g => g.Any(f => v.Answer.Contains(f, StringComparison.OrdinalIgnoreCase)));
                        result = new AnswerResult(c.Id, c.Answerable, r.Sources.Count, true, v.Accepted, v.Abstained, v.ValidCitations, v.InvalidCitations, v.Coverage, facts,
                            t.Elapsed.TotalSeconds, v.Accepted ? v.Answer : (parsed.Abstain ? "(abstained) " + parsed.Missing : parsed.Answer), v.Problems);
                    }
                }
                answers.Add(result);
                Console.WriteLine($"[{i}/{test.Count}] {c.Id,-4} {(c.Answerable ? (result.Accepted && result.FactsPresent ? "OK " : "MISS") : (result.Abstained || !result.Accepted ? "OK " : "MISS"))} {result.Seconds,6:0.0}s  {string.Join("; ", result.Problems)}");
            }
        }

        var outDir = Path.Combine(repoRoot, "docs", "ai-eval");
        Directory.CreateDirectory(outDir);
        var stem = answers is null ? "rag-retrieval" : "rag-answers-" + model.Replace(':', '-');
        var payload = new
        {
            datasetVersion = file.Version, runAt = DateTimeOffset.Now, embeddingModel = options.EmbeddingModel, k = K,
            corpus = new { files = report.Run.Seen, chunks = chunks.Count, ingestSeconds = Math.Round(ingestSeconds, 1) },
            config = new { options.ChunkWords, options.OverlapWords, options.CandidatePool, options.RrfK, options.MmrLambda, configuredFloor = options.MinSimilarity, chosenFloor = chosen.Floor },
            ranking, floorSweepDev = sweep, floorOnTest = onTest, configuredFloorOnTest = configured, generation = answers is null ? null : new { model, answers },
        };
        File.WriteAllText(Path.Combine(outDir, stem + ".json"), JsonSerializer.Serialize(payload, Json));
        File.WriteAllText(Path.Combine(outDir, stem + ".md"), Markdown(file, options, report.Run.Seen, chunks.Count, ingestSeconds, ranking, sweep, chosen, onTest, configured, model, answers));
        Console.WriteLine($"Report: docs/ai-eval/{stem}.md");
        return 0;
    }

    private static (double Hit, double Recall, double Precision, double Rr, double Ndcg) Score(List<long> got, HashSet<long> relevant)
    {
        var hits = got.Select(id => relevant.Contains(id)).ToList();
        var first = hits.IndexOf(true);
        double dcg = 0, idcg = 0;
        for (var i = 0; i < hits.Count; i++) if (hits[i]) dcg += 1 / Math.Log2(i + 2);
        for (var i = 0; i < Math.Min(relevant.Count, K); i++) idcg += 1 / Math.Log2(i + 2);
        return (first >= 0 ? 1 : 0, (double)hits.Count(h => h) / relevant.Count, got.Count == 0 ? 0 : (double)hits.Count(h => h) / K,
            first >= 0 ? 1.0 / (first + 1) : 0, idcg == 0 ? 0 : dcg / idcg);
    }

    private static string Name(RetrievalMode m) => m switch
    {
        RetrievalMode.VectorOnly => "Vector only",
        RetrievalMode.Bm25Only => "BM25 only",
        RetrievalMode.HybridNoMmr => "Hybrid (RRF)",
        _ => "Hybrid + MMR",
    };

    private static string Norm(string s) => string.Join(' ', s.ToLowerInvariant().Replace("’", "'").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    private static double Median(IEnumerable<double> xs) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0 : a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2; }

    private static string Markdown(RagCaseFile file, RagOptions o, int files, int chunks, double ingestSeconds, List<RankingMetrics> ranking, List<FloorMetrics> sweep,
        FloorMetrics chosen, FloorMetrics onTest, FloorMetrics configured, string model, List<AnswerResult>? answers)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        var test = file.Cases.Count(c => c.Split == "test");
        sb.AppendLine($"# RAG evaluation{(answers is null ? ": retrieval" : $": answers from `{model}`")}").AppendLine();
        sb.AppendLine($"Run {DateTimeOffset.Now:yyyy-MM-dd HH:mm} on this PC. Dataset `{file.Version}` ({file.Cases.Count} questions: {file.Cases.Count(c => c.Split == "dev")} dev, {test} test; {file.Cases.Count(c => !c.Answerable)} unanswerable). ");
        sb.AppendLine($"Corpus: `KnowledgeBase/`, {files} files, {chunks} chunks, embedded with `{o.EmbeddingModel}` in {ingestSeconds:0.0} s. k = {K}.").AppendLine();
        sb.AppendLine("## Retrieval ranking (answerable test questions, no evidence floor)").AppendLine();
        sb.AppendLine($"| Mode | Hit@{K} | Recall@{K} | Precision@{K} | MRR | nDCG@{K} | Median time |").AppendLine("|---|---|---|---|---|---|---|");
        foreach (var r in ranking) sb.AppendLine(string.Create(inv, $"| {r.Mode} | {r.HitAtK:P0} | {r.RecallAtK:P0} | {r.PrecisionAtK:P0} | {r.Mrr:0.000} | {r.NdcgAtK:0.000} | {r.MedianMs:0} ms |"));
        sb.AppendLine().AppendLine("Hit@k: a relevant passage is among the k returned. Recall@k: share of the relevant passages returned. Precision@k: share of the k returned that are relevant (most questions have one relevant passage, so its ceiling is about 25%). MRR: 1 / rank of the first relevant passage. nDCG@k: rank-weighted, 1 = ideal.").AppendLine();
        sb.AppendLine("## Evidence floor (cosine similarity)").AppendLine();
        sb.AppendLine("Chosen on the dev split only, as the middle of the best plateau of balanced accuracy, then applied to the test split.").AppendLine();
        sb.AppendLine("| Floor | Dev: answerable kept | Dev: unanswerable rejected | Balanced |").AppendLine("|---|---|---|---|");
        foreach (var s in sweep) sb.AppendLine(string.Create(inv, $"| {s.Floor:0.000}{(s.Floor == chosen.Floor ? " ←" : "")} | {s.AnswerableWithEvidence:P0} | {s.UnanswerableWithout:P0} | {s.Balanced:P0} |"));
        sb.AppendLine().AppendLine(string.Create(inv, $"**On the test split at {chosen.Floor:0.000}:** answerable questions kept a relevant passage {onTest.AnswerableWithEvidence:P0}; unanswerable questions were left with no evidence {onTest.UnanswerableWithout:P0} (balanced {onTest.Balanced:P0}). "))
          .AppendLine(string.Create(inv, $"The app's configured floor ({o.MinSimilarity:0.00}) on the test split: {configured.AnswerableWithEvidence:P0} / {configured.UnanswerableWithout:P0}.")).AppendLine();
        if (answers is not null)
        {
            var ans = answers.Where(a => a.Answerable).ToList();
            var un = answers.Where(a => !a.Answerable).ToList();
            var cites = answers.Sum(a => a.ValidCitations + a.InvalidCitations);
            sb.AppendLine($"## Grounded answers from `{model}` (test split)").AppendLine();
            sb.AppendLine("| Measure | Result |").AppendLine("|---|---|");
            sb.AppendLine($"| Replies in the required JSON schema | {answers.Count(a => a.SchemaValid)} of {answers.Count} |");
            sb.AppendLine($"| Answerable: accepted (citations valid, coverage ≥ {GroundedAnswers.MinCoverage:P0}) | {ans.Count(a => a.Accepted)} of {ans.Count} |");
            sb.AppendLine($"| Answerable: accepted and containing the expected facts (faithfulness) | {ans.Count(a => a.FactsPresent)} of {ans.Count} |");
            sb.AppendLine($"| Answerable: wrongly abstained | {ans.Count(a => a.Abstained)} of {ans.Count} |");
            sb.AppendLine($"| Unanswerable: abstained or not shown (correct) | {un.Count(a => a.Abstained || !a.Accepted)} of {un.Count} |");
            sb.AppendLine($"| Citations that point at a retrieved passage containing the quote | {answers.Sum(a => a.ValidCitations)} of {cites} |");
            sb.AppendLine(string.Create(inv, $"| Mean sentence coverage of accepted answers | {(answers.Any(a => a.Accepted) ? answers.Where(a => a.Accepted).Average(a => a.Coverage) : 0):P0} |"));
            sb.AppendLine(string.Create(inv, $"| Median time per question | {Median(answers.Select(a => a.Seconds)):0} s |")).AppendLine();
            sb.AppendLine("### Every question").AppendLine();
            foreach (var a in answers)
            {
                var c = file.Cases.First(x => x.Id == a.Id);
                sb.AppendLine($"**{a.Id}** ({(a.Answerable ? "answerable" : "unanswerable")}): {c.Question}  ").AppendLine($"> {a.Answer.Replace("\n", " ")}");
                if (a.Problems.Count > 0) sb.AppendLine().AppendLine("- " + string.Join("\n- ", a.Problems));
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }
}
