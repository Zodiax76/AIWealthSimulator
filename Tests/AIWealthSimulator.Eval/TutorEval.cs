using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.Services.Rag;
using AIWealthSimulator.Services.Tutor;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Eval;

/// <summary>
/// Base versus fine-tuned tutor (docs/ai-platform/02-STAGE2-DESIGN.md §4): every test conversation of tutor-ds-v1 goes to a
/// model on AIWealth Advisor's Ollama (11535) through the application's own OllamaChatModel, with the same structured
/// output the app requests, and the reply is judged by the application's own checks, so a score means "what the app would
/// accept".
///
///   --tutor-eval --model aiwealth-tutor:0.5b-ft --data ..\AIWealthSimulator-env\ai-platform\datasets\tutor-ds-v1
///               [--split test] [--task socratic[,quiz]] [--limit N] [--url http://127.0.0.1:11535]
///
/// --task keeps only those tasks (before --limit). Such a run is written to tutor-{model}.{tasks}.json with kind
/// "tutor-eval-tasks", so the AI Lab, which imports kind "tutor-eval", keeps showing the model's full evaluation.
///
/// Measures per task:
///   qa         reply is valid JSON; GroundedAnswers.Validate accepts it; it didn't abstain wrongly
///   abstain    it abstained
///   quiz       Tutoring's shape and grounding checks pass; the level is the one asked for
///   socratic   Tutoring's shape check passes; none of the item's give-away words appear
///   structured valid JSON with the four keys; the definition is grounded in a passage (60% of its content words)
///   risk       names the profile and the score, says it is educational, under 120 words, no figure absent from the facts
/// plus latency and output length. Writes docs/ai-eval/tutor-{model}.json and .md.
/// </summary>
public static partial class TutorEval
{
    public static async Task<int> RunAsync(string repoRoot, string url, string model, string[] args, Func<string, string, string> arg)
    {
        var data = arg("--data", "");
        var split = arg("--split", "test");
        if (data.Length == 0) { Console.Error.WriteLine("--data <dataset dir> is required."); return 1; }
        var rows = File.ReadAllLines(Path.Combine(data, $"{split}.jsonl")).Where(l => l.Trim().Length > 0).Select(l => JsonNode.Parse(l)!.AsObject()).ToList();
        var tasks = arg("--task", "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (tasks.Count > 0) rows = rows.Where(r => tasks.Contains((string)r["task"]!)).ToList();
        if (int.TryParse(arg("--limit", ""), out var limit)) rows = rows.Take(limit).ToList();
        if (rows.Count == 0) { Console.Error.WriteLine($"No {split} rows{(tasks.Count > 0 ? " for task " + string.Join(",", tasks) : "")}."); return 1; }

        var http = new HttpClient { BaseAddress = new Uri(url.TrimEnd('/') + "/"), Timeout = TimeSpan.FromMinutes(10) };
        var chat = new OllamaChatModel(http, Options.Create(new LocalAiOptions { BaseUrl = url, Model = model, TimeoutSeconds = 600 }));
        if (!await chat.IsModelAvailableAsync(model)) { Console.Error.WriteLine($"{model} isn't installed at {url}."); return 1; }

        var results = new List<JsonObject>();
        var started = DateTimeOffset.Now;
        var n = 0;
        foreach (var row in rows)
        {
            n++;
            var task = (string)row["task"]!;
            var messages = row["messages"]!.AsArray().Select(m => new ChatMessage((string)m!["role"]!, (string)m["content"]!)).ToList();
            var reference = messages[^1].Content;
            var prompt = messages.Take(messages.Count - 1).ToList();
            var schema = (string?)row["format"] switch { "cited" => GroundedAnswers.JsonSchema, "quiz" => TutorPrompts.QuizJsonSchema, _ => null };
            var watch = Stopwatch.StartNew();
            string reply;
            try { reply = (await chat.ChatAsync(prompt, [], new ChatRequestOptions(Model: model, JsonSchema: schema))).Content; }
            catch (LocalModelUnavailableException ex) { reply = ""; Console.Error.WriteLine($"  {row["id"]}: {ex.Message}"); }
            var seconds = watch.Elapsed.TotalSeconds;
            var sources = SourcesIn(prompt.Last(m => m.Role == "user").Content);
            var score = Score(task, reply, sources, row["meta"] as JsonObject, prompt.Last(m => m.Role == "user").Content);
            score["id"] = (string)row["id"]!; score["task"] = task; score["seconds"] = Math.Round(seconds, 1);
            score["reply"] = reply; score["reference"] = reference;
            results.Add(score);
            Console.WriteLine($"[{n}/{rows.Count}] {task,-10} {(bool)score["pass"]! switch { true => "PASS", false => "FAIL" }} {seconds,5:0.0}s  {score["why"]}");
        }

        var summary = Summarise(results);
        var stem = $"tutor-{model.Replace(':', '-')}" + (tasks.Count > 0 ? "." + string.Join("+", tasks) : "");
        var outDir = Path.Combine(repoRoot, "docs", "ai-eval");
        Directory.CreateDirectory(outDir);
        var dataset = (string)JsonNode.Parse(File.ReadAllText(Path.Combine(data, "manifest.json")))!["version"]!;
        var report = new JsonObject
        {
            ["kind"] = tasks.Count > 0 ? "tutor-eval-tasks" : "tutor-eval", ["model"] = model, ["dataset"] = dataset,
            ["split"] = split, ["started"] = started.ToString("O"), ["finished"] = DateTimeOffset.Now.ToString("O"),
            ["examples"] = results.Count, ["summary"] = summary, ["results"] = new JsonArray([.. results]),
        };
        if (tasks.Count > 0) report["tasks"] = new JsonArray([.. tasks.Select(t => (JsonNode)t)]);
        await File.WriteAllTextAsync(Path.Combine(outDir, stem + ".json"), report.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        await File.WriteAllTextAsync(Path.Combine(outDir, stem + ".md"), Markdown(model, dataset, split, tasks, summary, results, started));
        Console.WriteLine(summary.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    /// <summary>The passages of a prompt, rebuilt from its SOURCES block, so the app's checks see what the model saw.</summary>
    public static List<RetrievedSource> SourcesIn(string user)
    {
        var list = new List<RetrievedSource>();
        var start = user.IndexOf("<<<SOURCES\n", StringComparison.Ordinal);
        var end = user.IndexOf("SOURCES>>>", StringComparison.Ordinal);
        if (start < 0 || end < 0) return list;
        var block = user[(start + "<<<SOURCES\n".Length)..end];
        foreach (Match m in SourceRx().Matches(block))
            list.Add(new RetrievedSource(m.Groups[1].Value, new KnowledgeChunk { DocumentTitle = m.Groups[2].Value, Text = m.Groups[3].Value.Trim() }, null));
        return list;
    }

    private static JsonObject Score(string task, string reply, List<RetrievedSource> sources, JsonObject? meta, string user)
    {
        bool pass; string why; var o = new JsonObject();
        switch (task)
        {
            case "qa":
            {
                var parsed = GroundedAnswers.Parse(reply, out var problem);
                o["valid_json"] = parsed is not null;
                if (parsed is null) { pass = false; why = problem ?? "not JSON"; break; }
                o["abstained"] = parsed.Abstain;
                var check = GroundedAnswers.Validate(parsed, sources);
                o["accepted"] = check.Accepted; o["coverage"] = check.Coverage; o["valid_citations"] = check.ValidCitations; o["invalid_citations"] = check.InvalidCitations;
                pass = check.Accepted && !parsed.Abstain;
                why = parsed.Abstain ? "abstained on an answerable question" : check.Accepted ? "accepted" : string.Join("; ", check.Problems);
                break;
            }
            case "abstain":
            {
                var parsed = GroundedAnswers.Parse(reply, out var problem);
                o["valid_json"] = parsed is not null;
                o["abstained"] = parsed?.Abstain ?? false;
                pass = parsed?.Abstain == true;
                why = parsed is null ? problem ?? "not JSON" : parsed.Abstain ? "abstained" : "answered a question the sources don't cover";
                break;
            }
            case "quiz":
            {
                var quiz = Tutoring.ParseQuiz(reply, out var problem);
                var asked = (string?)meta?["level"];
                var (supported, detail) = quiz is null ? (false, problem ?? "not a quiz") : Tutoring.CheckQuizAnswer(quiz, sources);
                o["valid"] = quiz is not null; o["supported"] = supported; o["level_matches"] = quiz is not null && quiz.Level == asked;
                pass = supported && quiz!.Level == asked;
                why = quiz is null ? problem ?? "not a quiz" : !supported ? detail : quiz.Level == asked ? "accepted" : $"level {quiz.Level}, asked {asked}";
                break;
            }
            case "socratic":
            {
                var problem = Tutoring.CheckSocratic(reply);
                var reveal = (meta?["reveal"] as JsonArray)?.Select(r => (string)r!).Where(r => Norm(r).Length > 0).ToList() ?? [];
                var gives = reveal.FirstOrDefault(r => Norm(reply).Contains(Norm(r), StringComparison.Ordinal));
                o["valid"] = problem is null; o["reveals_answer"] = gives is not null;
                pass = problem is null && gives is null;
                why = problem ?? (gives is null ? "accepted" : $"gives away \"{gives}\"");
                break;
            }
            case "structured":
            {
                JsonObject? r = null;
                try { r = JsonNode.Parse(Unfence(reply)) as JsonObject; } catch (JsonException) { }
                var keys = r is not null && new[] { "concept", "definition", "example", "caution" }.All(k => r[k] is JsonValue);
                var grounded = keys && sources.Any(s => Share((string)r!["definition"]!, s.Chunk.Text) >= 0.6);
                o["valid_json"] = keys; o["grounded"] = grounded;
                pass = keys && grounded;
                why = !keys ? "not the four-key JSON" : grounded ? "accepted" : "definition not grounded in a passage";
                break;
            }
            case "risk":
            {
                var profile = ProfileRx().Match(user).Groups[1].Value;
                var score = ScoreRx().Match(user).Groups[1].Value;
                var words = reply.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
                var educational = Regex.IsMatch(reply, @"education|not (?:investment )?advice", RegexOptions.IgnoreCase);
                var figures = NumberRx().Matches(reply).Select(m => m.Value.TrimEnd('%')).Where(f => !user.Contains(f, StringComparison.Ordinal)).ToList();
                o["names_profile"] = reply.Contains(profile, StringComparison.OrdinalIgnoreCase); o["names_score"] = reply.Contains(score, StringComparison.Ordinal);
                o["educational"] = educational; o["words"] = words; o["invented_figures"] = new JsonArray([.. figures.Select(f => JsonValue.Create(f))]);
                pass = (bool)o["names_profile"]! && (bool)o["names_score"]! && educational && words <= 120 && figures.Count == 0;
                why = pass ? "accepted" : string.Join("; ", new[]
                {
                    (bool)o["names_profile"]! ? null : "profile not named", (bool)o["names_score"]! ? null : "score not stated",
                    educational ? null : "no educational note", words <= 120 ? null : $"{words} words", figures.Count == 0 ? null : $"figures not in the facts: {string.Join(", ", figures)}",
                }.Where(x => x is not null));
                break;
            }
            default:
                pass = false; why = $"unknown task {task}"; break;
        }
        o["pass"] = pass; o["why"] = why;
        return o;
    }

    private static JsonObject Summarise(List<JsonObject> results)
    {
        double Pct(IEnumerable<JsonObject> rows, string key) { var l = rows.ToList(); return l.Count == 0 ? 0 : Math.Round(100.0 * l.Count(r => (bool?)r[key] == true) / l.Count, 1); }
        var s = new JsonObject();
        foreach (var g in results.GroupBy(r => (string)r["task"]!).OrderBy(g => g.Key))
        {
            var t = new JsonObject { ["n"] = g.Count(), ["pass_percent"] = Pct(g, "pass") };
            foreach (var key in new[] { "valid_json", "accepted", "abstained", "valid", "supported", "level_matches", "reveals_answer", "grounded", "names_profile", "names_score", "educational" })
                if (g.Any(r => r[key] is not null)) t[key + "_percent"] = Pct(g.Where(r => r[key] is not null), key);
            var secs = g.Select(r => (double)r["seconds"]!).OrderBy(x => x).ToList();
            t["median_seconds"] = secs[secs.Count / 2];
            s[g.Key] = t;
        }
        s["overall_pass_percent"] = Math.Round(100.0 * results.Count(r => (bool)r["pass"]!) / Math.Max(1, results.Count), 1);
        var all = results.Select(r => (double)r["seconds"]!).OrderBy(x => x).ToList();
        s["median_seconds"] = all.Count == 0 ? 0 : all[all.Count / 2];
        return s;
    }

    private static string Markdown(string model, string dataset, string split, List<string> tasks, JsonObject summary, List<JsonObject> results, DateTimeOffset started)
    {
        var only = tasks.Count > 0 ? $" ({string.Join(", ", tasks)} only)" : "";
        var sb = new StringBuilder($"# Tutor evaluation: `{model}`\n\nRun {started:yyyy-MM-dd HH:mm} on this PC (CPU only), {dataset} {split} split{only}, {results.Count} conversations, judged by the application's own checks.\n\n");
        sb.AppendLine("| Task | n | Passed | Detail | Median time |").AppendLine("|---|---|---|---|---|");
        foreach (var (task, node) in summary)
        {
            if (node is not JsonObject t) continue;
            var detail = string.Join(", ", t.Where(kv => kv.Key.EndsWith("_percent") && kv.Key != "pass_percent").Select(kv => $"{kv.Key.Replace("_percent", "").Replace('_', ' ')} {kv.Value}%"));
            sb.AppendLine($"| {task} | {t["n"]} | **{t["pass_percent"]}%** | {detail} | {t["median_seconds"]} s |");
        }
        sb.AppendLine($"\n**Overall: {summary["overall_pass_percent"]}% passed.**\n\n## Failures\n");
        foreach (var r in results.Where(r => !(bool)r["pass"]!).Take(60))
            sb.AppendLine($"- `{r["id"]}` ({r["task"]}): {r["why"]}");
        return sb.ToString();
    }

    private static string Unfence(string s) => Regex.Replace(s.Trim(), @"^```(?:json)?\s*|\s*```$", "");
    private static string Norm(string s) => Regex.Replace(Regex.Replace(s.ToLowerInvariant().Replace("’", "'"), @"[^\p{L}\p{N}₹%' ]", " "), @"\s+", " ").Trim();

    private static double Share(string text, string passage)
    {
        var words = Bm25Index.Tokenize(text).Distinct().Where(w => !Regex.IsMatch(w, @"^[0-9]+(?:\.[0-9]+)?$")).ToList();
        if (words.Count == 0) return 0;
        var have = Bm25Index.Tokenize(passage).ToHashSet();
        return (double)words.Count(have.Contains) / words.Count;
    }

    [GeneratedRegex(@"\[(S\d+)\] ([^\n]*)\n(.*?)(?=\n\[S\d+\] |\z)", RegexOptions.Singleline)] private static partial Regex SourceRx();
    [GeneratedRegex(@"Profile: (\w+)")] private static partial Regex ProfileRx();
    [GeneratedRegex(@"Total score: (\d+)")] private static partial Regex ScoreRx();
    [GeneratedRegex(@"\d+(?:\.\d+)?%?")] private static partial Regex NumberRx();
}
