using System.Text;
using System.Text.RegularExpressions;
using AIWealthSimulator.Models;
using AngleSharp.Html.Parser;
using UglyToad.PdfPig;

namespace AIWealthSimulator.Services.Rag;

/// <summary>A run of text under one heading (and, for a PDF, on one page).</summary>
public record TextBlock(string? Section, int? PageNumber, string Text);

/// <summary>What extraction found in one file: its metadata and its text in order.</summary>
public record ExtractedDocument(string Title, string? Category, string? DeclaredVersion, string? SourceUrl, IReadOnlyList<TextBlock> Blocks);

/// <summary>A file that can't be ingested, with a reason an admin can act on.</summary>
public class IngestionException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Turns a Markdown, plain-text, HTML or PDF file into titled blocks of text. Headings become the section path that
/// citations show ("SIP and investing habits › Step-up SIP"); a PDF keeps its page numbers. Scripts, styles and markup
/// are dropped. The text is untrusted: extraction never runs or follows anything in it.
/// </summary>
public static partial class TextExtractor
{
    public const long MaxBytes = 5 * 1024 * 1024;

    /// <summary>Checks a file before extraction: a type we read, a size limit, and content that matches the type.</summary>
    public static string Validate(string fileName, byte[] content)
    {
        var type = KnowledgeSourceTypes.FromExtension(Path.GetExtension(fileName))
            ?? throw new IngestionException($"{fileName}: only .md, .txt, .html and .pdf files can be added.");
        if (content.Length == 0) throw new IngestionException($"{fileName}: the file is empty.");
        if (content.Length > MaxBytes) throw new IngestionException($"{fileName}: the file is larger than 5 MB.");
        var isPdf = content.Length > 4 && content[0] == '%' && content[1] == 'P' && content[2] == 'D' && content[3] == 'F';
        if (type == KnowledgeSourceTypes.Pdf && !isPdf) throw new IngestionException($"{fileName}: the file isn't a PDF.");
        if (type != KnowledgeSourceTypes.Pdf)
        {
            if (isPdf || content.Take(4096).Any(b => b == 0)) throw new IngestionException($"{fileName}: the file isn't text.");
            try { new UTF8Encoding(false, true).GetString(content); }
            catch (DecoderFallbackException) { throw new IngestionException($"{fileName}: the text isn't UTF-8."); }
        }
        return type;
    }

    public static ExtractedDocument Extract(string fileName, byte[] content)
    {
        var type = Validate(fileName, content);
        return type switch
        {
            KnowledgeSourceTypes.Pdf => Pdf(fileName, content),
            KnowledgeSourceTypes.Html => Html(fileName, Decode(content)),
            KnowledgeSourceTypes.Text => PlainText(fileName, Decode(content)),
            _ => Markdown(fileName, Decode(content)),
        };
    }

    private static string Decode(byte[] content) => Encoding.UTF8.GetString(content).TrimStart('﻿').Replace("\r\n", "\n");

    private static string FallbackTitle(string fileName) => Path.GetFileNameWithoutExtension(fileName).Replace('-', ' ');

    /// <summary>Markdown with an optional front-matter block (title, category, version, source).</summary>
    private static ExtractedDocument Markdown(string fileName, string text)
    {
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (FrontMatter().Match(text) is { Success: true } fm)
        {
            foreach (var line in fm.Groups[1].Value.Split('\n'))
                if (line.IndexOf(':') is > 0 and var i) meta[line[..i].Trim()] = line[(i + 1)..].Trim();
            text = text[fm.Length..];
        }

        var blocks = new List<TextBlock>();
        string? h1 = null, h2 = null, h3 = null;
        var current = new StringBuilder();
        void Flush()
        {
            var body = Clean(current.ToString());
            if (body.Length > 0) blocks.Add(new TextBlock(SectionPath(h1, h2, h3), null, body));
            current.Clear();
        }
        foreach (var line in text.Split('\n'))
        {
            if (Heading().Match(line) is { Success: true } h)
            {
                Flush();
                var title = StripInline(h.Groups[2].Value.Trim());
                switch (h.Groups[1].Value.Length)
                {
                    case 1: h1 = title; h2 = h3 = null; break;
                    case 2: h2 = title; h3 = null; break;
                    default: h3 = title; break;
                }
                continue;
            }
            current.AppendLine(StripInline(line));
        }
        Flush();
        var docTitle = meta.GetValueOrDefault("title") ?? h1 ?? FallbackTitle(fileName);
        return new ExtractedDocument(docTitle, meta.GetValueOrDefault("category"), meta.GetValueOrDefault("version"), meta.GetValueOrDefault("source"), blocks);
    }

    /// <summary>Plain text: the first line is the title; "key: value" lines straight after it are metadata;
    /// a short line that ends in "?" or stands alone between blank lines starts a section.</summary>
    private static ExtractedDocument PlainText(string fileName, string text)
    {
        var lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
        var title = lines.FirstOrDefault(l => l.Length > 0)?.Trim() ?? FallbackTitle(fileName);
        var i = lines.FindIndex(l => l.Length > 0) + 1;
        var meta = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (i < lines.Count && MetaLine().Match(lines[i]) is { Success: true } m) { meta[m.Groups[1].Value] = m.Groups[2].Value.Trim(); i++; }

        var blocks = new List<TextBlock>();
        string? section = null;
        var current = new StringBuilder();
        void Flush()
        {
            var body = Clean(current.ToString());
            if (body.Length > 0) blocks.Add(new TextBlock(section is null ? title : $"{title} › {section}", null, body));
            current.Clear();
        }
        for (; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            var startsSection = line.Length is > 0 and <= 120 && (line.EndsWith('?') || (i > 0 && lines[i - 1].Trim().Length == 0 && i + 1 < lines.Count && lines[i + 1].Trim().Length > 0 && !line.EndsWith('.')));
            if (startsSection) { Flush(); section = line; continue; }
            current.AppendLine(line);
        }
        Flush();
        return new ExtractedDocument(title, meta.GetValueOrDefault("category"), meta.GetValueOrDefault("version"), meta.GetValueOrDefault("source"), blocks);
    }

    /// <summary>HTML through a real parser: title and meta tags, headings as sections, scripts and styles dropped.</summary>
    private static ExtractedDocument Html(string fileName, string html)
    {
        var doc = new HtmlParser().ParseDocument(html);
        foreach (var el in doc.QuerySelectorAll("script, style, noscript, template, iframe, object")) el.Remove();
        string? Meta(string name) => doc.QuerySelector($"meta[name='{name}']")?.GetAttribute("content");
        var title = doc.Title?.Trim() is { Length: > 0 } t ? t : doc.QuerySelector("h1")?.TextContent.Trim() ?? FallbackTitle(fileName);

        var blocks = new List<TextBlock>();
        string? h1 = null, h2 = null, h3 = null;
        var current = new StringBuilder();
        void Flush()
        {
            var body = Clean(current.ToString());
            if (body.Length > 0) blocks.Add(new TextBlock(SectionPath(h1 ?? title, h2, h3), null, body));
            current.Clear();
        }
        // Walk the leaf-level text containers in document order.
        foreach (var el in (IEnumerable<AngleSharp.Dom.IElement>?)doc.Body?.QuerySelectorAll("h1, h2, h3, h4, p, li, dt, dd, td, th, pre, blockquote") ?? [])
        {
            var text = el.TextContent.Trim();
            switch (el.LocalName)
            {
                case "h1": Flush(); h1 = text; h2 = h3 = null; continue;
                case "h2": Flush(); h2 = text; h3 = null; continue;
                case "h3" or "h4": Flush(); h3 = text; continue;
            }
            if (el.ParentElement?.Closest("li, dd, td, th, blockquote, pre") is not null && el.LocalName is "p") continue; // counted with its container
            current.AppendLine(el.LocalName == "dt" ? text + ":" : text);
        }
        Flush();
        return new ExtractedDocument(title, Meta("category"), Meta("version"), Meta("source"), blocks);
    }

    /// <summary>PDF through PdfPig, one block per page so every chunk knows its page.</summary>
    private static ExtractedDocument Pdf(string fileName, byte[] content)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            var info = pdf.Information;
            var title = string.IsNullOrWhiteSpace(info.Title) ? FallbackTitle(fileName) : info.Title.Trim();
            var blocks = new List<TextBlock>();
            foreach (var page in pdf.GetPages())
            {
                var words = page.GetWords().Select(w => w.Text);
                var text = Clean(string.Join(' ', words));
                if (text.Length > 0) blocks.Add(new TextBlock($"{title} › page {page.Number}", page.Number, text));
            }
            if (blocks.Count == 0) throw new IngestionException($"{fileName}: no text found in the PDF (a scanned PDF needs OCR, which isn't supported).");
            return new ExtractedDocument(title, info.Subject is { Length: > 0 } s ? s : null, null, null, blocks);
        }
        catch (Exception ex) when (ex is not IngestionException)
        {
            throw new IngestionException($"{fileName}: the PDF couldn't be read ({ex.Message}).", ex);
        }
    }

    private static string? SectionPath(string? a, string? b, string? c) =>
        string.Join(" › ", new[] { a, b, c }.Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } p ? p : null;

    /// <summary>Collapses whitespace and drops empty lines, keeping one space between words.</summary>
    public static string Clean(string text) => Spaces().Replace(text.Replace(' ', ' '), " ").Trim();

    /// <summary>Drops Markdown emphasis, code ticks and link targets, keeping the words.</summary>
    private static string StripInline(string line) => MdLink().Replace(line, "$1").Replace("**", "").Replace("`", "").TrimStart('-', '*', ' ', '>');

    [GeneratedRegex(@"\A---\n(.*?)\n---\n", RegexOptions.Singleline)] private static partial Regex FrontMatter();
    [GeneratedRegex(@"^(#{1,4})\s+(.+)$")] private static partial Regex Heading();
    [GeneratedRegex(@"^([a-zA-Z]+):\s*(.+)$")] private static partial Regex MetaLine();
    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")] private static partial Regex MdLink();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}
