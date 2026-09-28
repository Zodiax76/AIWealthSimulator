using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIWealthSimulator.Services;

/// <summary>
/// Flags rupee amounts and percentages in an AI answer that don't match any number the
/// simulator produced (or the user wrote), so a small local model can't slip in invented figures.
/// Plain numbers such as years or counts are not checked.
/// </summary>
public static partial class GroundingCheck
{
    private readonly record struct Figure(string Text, decimal Value, decimal HalfStep);

    public static List<string> FindUnsupportedFigures(string answer, IEnumerable<string> toolOutputs, string? question = null)
    {
        List<decimal> known = [];
        foreach (var output in toolOutputs) CollectNumbers(output, known);
        if (question is not null) known.AddRange(Figures(question).Select(f => f.Value));

        // A figure in text never carries its sign ("a fall of ₹1.93 L" for an impact of -193126), so compare magnitudes.
        return Figures(answer)
            .Where(f => !known.Any(k => Math.Abs(Math.Abs(k) - f.Value) <= Math.Max(f.HalfStep, Math.Abs(k) * 0.006m)))
            .Select(f => f.Text)
            .Distinct()
            .ToList();
    }

    /// <summary>True when the text states <paramref name="value"/> as money or a percentage, at any common rounding.</summary>
    public static bool Mentions(string text, decimal value) =>
        Figures(text).Any(f => Math.Abs(f.Value - value) <= Math.Max(f.HalfStep, Math.Abs(value) * 0.006m));

    /// <summary>
    /// Money (₹5.08 L, Rs 25,000, 2.54 crore) and percentages (58%). HalfStep is half the last shown
    /// digit, so "₹5.08 L" matches anything from ₹5,07,500 to ₹5,08,500.
    /// </summary>
    private static IEnumerable<Figure> Figures(string text)
    {
        foreach (Match m in FigurePattern().Matches(text))
        {
            var (numGroup, unitGroup) = m.Groups["n1"].Success ? ("n1", "u1") : m.Groups["n2"].Success ? ("n2", "u2") : ("n3", "");
            var raw = m.Groups[numGroup].Value.Replace(",", "");
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)) continue;
            var decimals = raw.Contains('.') ? raw.Length - raw.IndexOf('.') - 1 : 0;
            var multiplier = Multiplier(unitGroup == "" ? "" : m.Groups[unitGroup].Value);
            var step = (decimal)Math.Pow(10, -decimals) * multiplier;
            yield return new Figure(m.Value.Trim(), number * multiplier, step / 2);
        }
    }

    private static decimal Multiplier(string unit) => unit.ToLowerInvariant() switch
    {
        "cr" or "crore" or "crores" => 10_000_000m,
        "l" or "lakh" or "lakhs" or "lac" or "lacs" => 100_000m,
        "k" => 1_000m,
        _ => 1m,
    };

    private static void CollectNumbers(string json, List<decimal> into)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            Walk(doc.RootElement, into);
        }
        catch (JsonException)
        {
            into.AddRange(Figures(json).Select(f => f.Value));
        }
    }

    private static void Walk(JsonElement e, List<decimal> into)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Number when e.TryGetDecimal(out var d): into.Add(d); break;
            case JsonValueKind.String: into.AddRange(Figures(e.GetString()!).Select(f => f.Value)); break;
            case JsonValueKind.Object: foreach (var p in e.EnumerateObject()) Walk(p.Value, into); break;
            case JsonValueKind.Array: foreach (var item in e.EnumerateArray()) Walk(item, into); break;
        }
    }

    [GeneratedRegex(
        @"(?:₹|\bRs\.?|\bINR)\s?(?<n1>\d[\d,]*(?:\.\d+)?)(?:\s?(?<u1>crores?|Cr|lakhs?|lacs?|L|K)\b)?" +
        @"|\b(?<n2>\d[\d,]*(?:\.\d+)?)\s?(?<u2>crores?|lakhs?|lacs?)\b" +
        @"|\b(?<n3>\d+(?:\.\d+)?)\s?(?:%|percent\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex FigurePattern();
}
