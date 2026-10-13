using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AIWealthSimulator.Services.Rag;

namespace AIWealthSimulator.Services.Tutor;

/// <summary>What the learning assistant is asked to do: answer with citations, write a quiz question, or tutor.</summary>
public static class LearnModes
{
    public const string Ask = "ask", Quiz = "quiz", Socratic = "socratic";
    public static readonly string[] All = [Ask, Quiz, Socratic];
}

/// <summary>One multiple-choice question, in the shape the tutor was trained to write.</summary>
public sealed class QuizItem
{
    [JsonPropertyName("level")] public string Level { get; set; } = "";
    [JsonPropertyName("question")] public string Question { get; set; } = "";
    [JsonPropertyName("options")] public List<string> Options { get; set; } = [];
    [JsonPropertyName("answer_index")] public int AnswerIndex { get; set; }
    [JsonPropertyName("explanation")] public string Explanation { get; set; } = "";
}

/// <summary>
/// The checks on a tutor reply. A quiz must be the trained JSON shape (four distinct options, one answer, a known level)
/// and its correct option must be supported by the passages it was written from; a Socratic reply must be at most a
/// short acknowledgement and one question, ending with "?", so it leads rather than tells.
/// </summary>
public static partial class Tutoring
{
    /// <summary>Share of the correct option's content words that must appear in the passages.</summary>
    public const double AnswerSupport = 0.6;
    public const int MaxSocraticWords = 60;

    public static QuizItem? ParseQuiz(string content, out string? problem)
    {
        QuizItem? quiz;
        try { quiz = JsonSerializer.Deserialize<QuizItem>(CodeFence().Replace(content.Trim(), "$1")); }
        catch (JsonException) { problem = "the reply isn't the required quiz JSON"; return null; }
        problem = quiz switch
        {
            null => "the reply isn't the required quiz JSON",
            { Question: var q } when string.IsNullOrWhiteSpace(q) => "the quiz has no question",
            { Options.Count: not 4 } => $"a quiz needs four options, not {quiz.Options.Count}",
            _ when quiz.Options.Any(string.IsNullOrWhiteSpace) => "an option is empty",
            _ when quiz.Options.Select(o => o.Trim().ToLowerInvariant()).Distinct().Count() < 4 => "two options are the same",
            { AnswerIndex: < 0 or > 3 } => $"answer_index {quiz.AnswerIndex} isn't 0 to 3",
            _ when !TutorPrompts.Levels.Contains(quiz.Level) => $"'{quiz.Level}' isn't a Bloom's level",
            _ => null,
        };
        return problem is null ? quiz : null;
    }

    /// <summary>
    /// Is the keyed answer backed by the passages? Either the correct option's content words or the explanation's must be
    /// at least <see cref="AnswerSupport"/> present in one passage. Numbers are left out of both: an "apply" question's
    /// answer is often a computed amount no passage contains, so its explanation must carry the passage's rule instead.
    /// (The fine-tuning evaluation scores quizzes with this same rule.)
    /// </summary>
    public static (bool Supported, string Detail) CheckQuizAnswer(QuizItem quiz, IReadOnlyList<RetrievedSource> sources)
    {
        var correct = quiz.Options[quiz.AnswerIndex];
        var option = ContentWords(correct);
        var explanation = ContentWords(quiz.Explanation);
        if (option.Count == 0 && explanation.Count == 0) return (false, "neither the correct option nor the explanation has words to check");
        static double Share(List<string> words, HashSet<string> passage) => words.Count == 0 ? 0 : (double)words.Count(passage.Contains) / words.Count;
        var best = sources.Select(s =>
            {
                var passage = Bm25Index.Tokenize(s.Chunk.Text).ToHashSet();
                return (s.Label, Option: Share(option, passage), Explanation: Share(explanation, passage));
            })
            .OrderByDescending(x => Math.Max(x.Option, x.Explanation)).FirstOrDefault();
        return best.Option >= AnswerSupport ? (true, $"the correct option is supported by {best.Label} ({best.Option:P0} of its words)")
            : best.Explanation >= AnswerSupport ? (true, $"the explanation is supported by {best.Label} ({best.Explanation:P0} of its words)")
            : (false, $"the correct option \"{correct}\" isn't supported by the passages (best {best.Option:P0} of its words, {best.Explanation:P0} of the explanation's; needs {AnswerSupport:P0})");
    }

    /// <summary>The BM25 tokens (lower case, stop words dropped, light stemming), without pure numbers, distinct.</summary>
    public static List<string> ContentWords(string text) => [.. Bm25Index.Tokenize(text).Where(t => !Number().IsMatch(t)).Distinct()];

    /// <summary>Null when the reply is a guiding question; otherwise why it isn't.</summary>
    public static string? CheckSocratic(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return "the reply is empty";
        if (!t.EndsWith('?')) return "the reply doesn't end with a question";
        if (t.Count(c => c == '?') > 1) return "the reply asks more than one question";
        var words = t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        if (words > MaxSocraticWords) return $"the reply is {words} words, over {MaxSocraticWords}";
        if (Chunker.Sentences(t).Count > 2) return "the reply has more than an acknowledgement and a question";
        return null;
    }

    /// <summary>The passages a tutor reply came from, each with the sentence closest to <paramref name="focus"/>, for the
    /// learner to read (they're the reply's evidence, not quotes the model chose).</summary>
    public static IReadOnlyList<CitationCheck> Sources(IReadOnlyList<RetrievedSource> sources, string focus)
    {
        var want = Bm25Index.Tokenize(focus).ToHashSet();
        return [.. sources.Select(s =>
        {
            var ch = s.Chunk;
            var sentence = Chunker.Sentences(ch.Text).OrderByDescending(x => Bm25Index.Tokenize(x).Count(want.Contains)).FirstOrDefault() ?? ch.Text;
            return new CitationCheck(s.Label, sentence, true, "a passage the reply was written from", ch.ChunkId, ch.DocumentId, ch.DocKey, ch.DocumentTitle, ch.VersionNo, ch.Section, ch.PageNumber, ch.SourceUrl);
        })];
    }

    /// <summary>The quiz as plain text, for the trace and for a reader without the interactive view.</summary>
    public static string Text(QuizItem q) =>
        q.Question + "\n" + string.Join("\n", q.Options.Select((o, i) => $"- {(char)('A' + i)}. {o}"));

    [GeneratedRegex(@"^```(?:json)?\s*(.*?)\s*```$", RegexOptions.Singleline)] private static partial Regex CodeFence();
    [GeneratedRegex(@"^[0-9]+(?:\.[0-9]+)?$")] private static partial Regex Number();
}
