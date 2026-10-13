using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AIWealthSimulator.Services.Rag;

/// <summary>Chunk size and overlap, in words. Configurable under Rag:ChunkWords / Rag:OverlapWords.</summary>
public record ChunkingOptions(int ChunkWords = 220, int OverlapWords = 40)
{
    public void Validate()
    {
        if (ChunkWords is < 40 or > 2000) throw new ArgumentOutOfRangeException(nameof(ChunkWords), "Use 40 to 2,000 words per chunk.");
        if (OverlapWords < 0 || OverlapWords >= ChunkWords / 2) throw new ArgumentOutOfRangeException(nameof(OverlapWords), "The overlap must be under half the chunk size.");
    }
}

/// <summary>One chunk before it is stored: where it came from and its text.</summary>
public record ChunkDraft(int Ordinal, string? Section, int? PageNumber, string Text, string Hash, int WordCount);

/// <summary>
/// Splits extracted blocks into overlapping chunks. A chunk never crosses a section or a page, and never cuts a
/// sentence: sentences are added until the next one would pass the size, and the last sentences (about the overlap)
/// start the next chunk, so a fact that sits on a boundary is still whole in one of them. A single sentence longer
/// than the size becomes its own chunk.
/// </summary>
public static partial class Chunker
{
    public static List<ChunkDraft> Split(IEnumerable<TextBlock> blocks, ChunkingOptions? options = null)
    {
        var o = options ?? new ChunkingOptions();
        o.Validate();
        var chunks = new List<ChunkDraft>();
        foreach (var block in blocks)
        {
            var sentences = Sentences(block.Text);
            var window = new List<string>();
            int words = 0, fresh = 0;   // fresh: sentences added since the last chunk, so a chunk is never just the overlap
            foreach (var sentence in sentences)
            {
                var n = WordCount(sentence);
                if (fresh > 0 && words + n > o.ChunkWords)
                {
                    Add(chunks, block, window);
                    // Carry the last sentences (up to the overlap) into the next chunk.
                    var carry = new List<string>();
                    var carried = 0;
                    for (var i = window.Count - 1; i >= 0 && carried + WordCount(window[i]) <= o.OverlapWords; i--)
                    {
                        carry.Insert(0, window[i]);
                        carried += WordCount(window[i]);
                    }
                    window = carry;
                    words = carried;
                    fresh = 0;
                }
                window.Add(sentence);
                words += n;
                fresh++;
            }
            if (fresh > 0) Add(chunks, block, window);
        }
        return chunks;
    }

    private static void Add(List<ChunkDraft> chunks, TextBlock block, List<string> sentences)
    {
        var text = string.Join(' ', sentences).Trim();
        if (text.Length == 0) return;
        chunks.Add(new ChunkDraft(chunks.Count, block.Section, block.PageNumber, text, Hash(text), WordCount(text)));
    }

    /// <summary>Sentence split on ., ! or ? followed by a space and a capital, digit, quote or ₹; abbreviations such as
    /// "e.g." or "Rs." and decimals such as "1.5" don't end a sentence because no space and capital follow.</summary>
    public static List<string> Sentences(string text) =>
        [.. SentenceEnd().Split(TextExtractor.Clean(text)).Select(s => s.Trim()).Where(s => s.Length > 0)];

    public static int WordCount(string text) => Words().Count(text);

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z0-9""“₹(])")] private static partial Regex SentenceEnd();
    [GeneratedRegex(@"\S+")] private static partial Regex Words();
}
