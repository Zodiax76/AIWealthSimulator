using System.Text.RegularExpressions;

namespace AIWealthSimulator.Services.Rag;

/// <summary>
/// Okapi BM25 over the current chunks: the lexical half of hybrid retrieval. SQL Server's full-text search isn't installed
/// on this server, and the corpus is a few hundred chunks, so the index is built in memory from the chunk texts.
/// score(q, d) = Σ idf(t) · f(t,d)·(k1+1) / (f(t,d) + k1·(1 − b + b·|d|/avgdl)), with idf(t) = ln(1 + (N − n(t) + 0.5)/(n(t) + 0.5)).
/// </summary>
public sealed partial class Bm25Index
{
    public const double K1 = 1.2, B = 0.75;
    private readonly List<(long Id, Dictionary<string, int> Terms, int Length)> _docs = [];
    private readonly Dictionary<string, int> _docFrequency = [];
    private readonly double _avgLength;

    public Bm25Index(IEnumerable<(long Id, string Text)> documents)
    {
        foreach (var (id, text) in documents)
        {
            var tokens = Tokenize(text);
            var terms = tokens.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            _docs.Add((id, terms, tokens.Count));
            foreach (var term in terms.Keys) _docFrequency[term] = _docFrequency.GetValueOrDefault(term) + 1;
        }
        _avgLength = _docs.Count == 0 ? 0 : _docs.Average(d => d.Length);
    }

    public int Count => _docs.Count;

    public List<(long Id, double Score)> Search(string query, int take)
    {
        var terms = Tokenize(query).Distinct().ToList();
        if (terms.Count == 0 || _docs.Count == 0) return [];
        var n = _docs.Count;
        return _docs
            .Select(d => (d.Id, Score: terms.Sum(t =>
            {
                if (!d.Terms.TryGetValue(t, out var f)) return 0;
                var df = _docFrequency[t];
                var idf = Math.Log(1 + (n - df + 0.5) / (df + 0.5));
                return idf * f * (K1 + 1) / (f + K1 * (1 - B + B * d.Length / _avgLength));
            })))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Id)
            .Take(take)
            .ToList();
    }

    private static readonly HashSet<string> Stop =
    [
        "a", "an", "the", "of", "to", "in", "on", "for", "and", "or", "is", "are", "was", "be", "it", "its", "this", "that", "as", "at", "by",
        "with", "from", "what", "how", "why", "do", "does", "can", "i", "my", "me", "you", "your", "if", "so", "not", "no", "there", "their",
    ];

    /// <summary>Lower-case words and numbers, stop words dropped, with a light plural and "-ing/-ed" stem so "funds" meets "fund".</summary>
    public static List<string> Tokenize(string text) =>
        [.. Token().Matches(text.ToLowerInvariant()).Select(m => Stem(m.Value)).Where(t => t.Length > 1 && !Stop.Contains(t))];

    private static string Stem(string w) =>
        w.Length > 5 && w.EndsWith("ing") ? w[..^3]
        : w.Length > 4 && w.EndsWith("ies") ? w[..^3] + "y"
        : w.Length > 4 && w.EndsWith("ed") ? w[..^2]
        : w.Length > 3 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1]
        : w;

    [GeneratedRegex(@"[a-z0-9]+(?:\.[0-9]+)?")] private static partial Regex Token();
}
