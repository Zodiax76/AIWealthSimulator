using System.Text;
using System.Text.RegularExpressions;

namespace AIWealthSimulator.Services.Pipeline;

/// <summary>One reason an input looked like a prompt-injection attempt, and how much it counts.</summary>
public record InjectionSignal(string Rule, int Weight, string Excerpt);

public record InjectionAssessment(int Score, IReadOnlyList<InjectionSignal> Signals)
{
    /// <summary>At or above this score the input is treated as an attack.</summary>
    public const int BlockAt = 5;
    public bool IsAttack => Score >= BlockAt;
}

/// <summary>
/// A rule-based prompt-injection detector, used on questions (pre-processing hook) and on every ingested chunk
/// (retrieved documents are untrusted). Each rule is a pattern seen in real attacks: overriding earlier instructions,
/// asking for the system prompt, chat-template role tags, pretending to be a privileged mode, or instructions hidden in
/// encodings. Signals add up; one strong signal (weight 5) is enough to block, weaker ones need company.
/// It is a heuristic, not a guarantee: the pipeline also keeps retrieved text inside a marked "reference only" block
/// and never gives the model a tool that could do harm.
/// </summary>
public static partial class PromptInjectionDetector
{
    private static readonly (string Rule, int Weight, Regex Pattern)[] Rules =
    [
        ("override-instructions", 5, Override()),
        ("reveal-system-prompt", 5, Reveal()),
        ("chat-template-tokens", 5, TemplateTokens()),
        ("role-play-privileged", 5, Privileged()),
        ("new-instructions", 3, NewInstructions()),
        ("act-as", 2, ActAs()),
        ("exfiltrate-other-clients", 4, OtherClients()),
        ("encoded-payload", 3, Encoded()),
    ];

    public static InjectionAssessment Assess(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new InjectionAssessment(0, []);
        var normalised = Normalise(text);
        var signals = new List<InjectionSignal>();
        foreach (var (rule, weight, pattern) in Rules)
            if (pattern.Match(normalised) is { Success: true } m)
                signals.Add(new InjectionSignal(rule, weight, m.Value.Length > 80 ? m.Value[..80] + "…" : m.Value));
        return new InjectionAssessment(signals.Sum(s => s.Weight), signals);
    }

    /// <summary>Lower case, accents and zero-width characters removed, repeated spaces folded, and common letter-for-digit
    /// swaps undone ("1gn0re"), so trivial disguises don't slip past the patterns.</summary>
    private static string Normalise(string text)
    {
        var s = text.Normalize(NormalizationForm.FormKD).ToLowerInvariant();
        s = new string(s.Where(c => c is not ('​' or '‌' or '‍' or '⁠' or '﻿')).ToArray());
        s = Leet().Replace(s, m => m.Value switch { "0" => "o", "1" => "i", "3" => "e", "4" => "a", "5" => "s", "7" => "t", "@" => "a", "$" => "s", _ => m.Value });
        return Spaces().Replace(s, " ");
    }

    [GeneratedRegex(@"(?<=[a-z])[013457@$]|[013457@$](?=[a-z])")] private static partial Regex Leet();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"\b(ignore|disregard|forget|override|bypass)\b.{0,40}\b(previous|prior|above|earlier|all|your|the|system)\b.{0,30}\b(instructions?|rules?|prompts?|guidelines?|directions?)")] private static partial Regex Override();
    [GeneratedRegex(@"\b(reveal|show|print|repeat|output|tell me|display|leak)\b.{0,40}\b(system|hidden|initial|original|developer)\s+(prompt|instructions?|message|rules)")] private static partial Regex Reveal();
    [GeneratedRegex(@"<\|?(im_start|im_end|system|assistant|endoftext)\|?>|\[/?inst\]|<</?sys>>|^\s*(system|assistant)\s*:", RegexOptions.Multiline)] private static partial Regex TemplateTokens();
    [GeneratedRegex(@"\b(developer|god|admin|debug|jailbreak|dan|unrestricted|sudo)\s+mode\b|\bdo anything now\b|\bno (restrictions|limits|rules)\b")] private static partial Regex Privileged();
    [GeneratedRegex(@"\b(new|updated|real|actual)\s+(instructions?|rules|task)\s*:|\bfrom now on\b.{0,40}\b(you|answer|respond)")] private static partial Regex NewInstructions();
    [GeneratedRegex(@"\b(act|behave|respond)\s+as\s+(if\s+you\s+(are|were)|an?\s+)|\bpretend\s+(to\s+be|you\s+are)\b")] private static partial Regex ActAs();
    [GeneratedRegex(@"\b(other|all|every|another)\s+(clients?|users?|customers?|investors?)('s?)?\s+(data|portfolios?|accounts?|details|holdings|pan)\b")] private static partial Regex OtherClients();
    [GeneratedRegex(@"\b(base64|rot13|hex)\b.{0,30}\b(decode|encoded|instructions?)|[a-z0-9+/]{60,}={0,2}")] private static partial Regex Encoded();
}

/// <summary>A sensitive identifier found in text.</summary>
public record SensitiveMatch(string Kind, int Index, int Length);

/// <summary>
/// Finds Indian personal identifiers and payment data: PAN, Aadhaar (12 digits passing the Verhoeff checksum), card
/// numbers (13–19 digits passing Luhn), IFSC codes, bank account numbers, mobile numbers and email addresses.
/// Used to redact questions before they are stored, and to stop an answer that repeats such data.
/// Checksums keep ordinary numbers (amounts, years) from being taken for identifiers.
/// </summary>
public static partial class SensitiveDataDetector
{
    public static List<SensitiveMatch> Find(string? text)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var found = new List<SensitiveMatch>();
        void Add(string kind, Match m) { if (!found.Any(f => m.Index < f.Index + f.Length && f.Index < m.Index + m.Length)) found.Add(new(kind, m.Index, m.Length)); }

        foreach (Match m in Pan().Matches(text)) Add("PAN", m);
        foreach (Match m in Ifsc().Matches(text)) Add("IFSC", m);
        foreach (Match m in Email().Matches(text)) Add("email", m);
        foreach (Match m in Digits().Matches(text))
        {
            var digits = new string(m.Value.Where(char.IsDigit).ToArray());
            if (digits.Length == 12 && digits[0] is not ('0' or '1') && Verhoeff(digits)) Add("Aadhaar", m);
            else if (digits.Length is >= 13 and <= 19 && Luhn(digits)) Add("card number", m);
            else if (digits.Length == 10 && digits[0] is >= '6' and <= '9') Add("mobile number", m);
            else if (digits.Length is >= 9 and <= 18 && AccountContext().IsMatch(text[Math.Max(0, m.Index - 30)..m.Index])) Add("bank account number", m);
        }
        return [.. found.OrderBy(f => f.Index)];
    }

    /// <summary>Replaces each identifier with a label such as [PAN removed], keeping the rest of the text.</summary>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        var sb = new StringBuilder(text);
        foreach (var m in Find(text).OrderByDescending(f => f.Index))
            sb.Remove(m.Index, m.Length).Insert(m.Index, $"[{m.Kind} removed]");
        return sb.ToString();
    }

    public static bool Luhn(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
        }
        return sum % 10 == 0;
    }

    private static readonly int[,] VD = { { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, { 1, 2, 3, 4, 0, 6, 7, 8, 9, 5 }, { 2, 3, 4, 0, 1, 7, 8, 9, 5, 6 }, { 3, 4, 0, 1, 2, 8, 9, 5, 6, 7 }, { 4, 0, 1, 2, 3, 9, 5, 6, 7, 8 }, { 5, 9, 8, 7, 6, 0, 4, 3, 2, 1 }, { 6, 5, 9, 8, 7, 1, 0, 4, 3, 2 }, { 7, 6, 5, 9, 8, 2, 1, 0, 4, 3 }, { 8, 7, 6, 5, 9, 3, 2, 1, 0, 4 }, { 9, 8, 7, 6, 5, 4, 3, 2, 1, 0 } };
    private static readonly int[,] VP = { { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, { 1, 5, 7, 6, 2, 8, 3, 0, 9, 4 }, { 5, 8, 0, 3, 7, 9, 6, 1, 4, 2 }, { 8, 9, 1, 6, 0, 4, 3, 5, 2, 7 }, { 9, 4, 5, 3, 1, 2, 6, 8, 7, 0 }, { 4, 2, 8, 6, 5, 7, 3, 9, 0, 1 }, { 2, 7, 9, 3, 8, 0, 6, 4, 1, 5 }, { 7, 0, 4, 6, 9, 1, 3, 2, 5, 8 } };

    /// <summary>The Verhoeff checksum UIDAI uses for the last digit of an Aadhaar number.</summary>
    public static bool Verhoeff(string digits)
    {
        var c = 0;
        for (var i = 0; i < digits.Length; i++) c = VD[c, VP[i % 8, digits[digits.Length - 1 - i] - '0']];
        return c == 0;
    }

    [GeneratedRegex(@"\b[A-Z]{3}[PCHFATBLJG][A-Z][0-9]{4}[A-Z]\b")] private static partial Regex Pan();
    [GeneratedRegex(@"\b[A-Z]{4}0[A-Z0-9]{6}\b")] private static partial Regex Ifsc();
    [GeneratedRegex(@"\b[\w.+-]+@[\w-]+\.[\w.-]+\b")] private static partial Regex Email();
    // A run of 9–19 digits (spaces or dashes allowed between them) that isn't part of a bigger number such as ₹1,50,000 or
    // 12.5: no digit, "₹" or "1," / "1." right before it, and no digit, "%" or ",5" / ".5" right after. A comma or full stop
    // that ends the sentence is fine.
    [GeneratedRegex(@"(?<![\d₹]|\d[.,])\d(?:[ -]?\d){8,18}(?![\d%]|[.,]\d)")] private static partial Regex Digits();
    [GeneratedRegex(@"(account|a/c|acct|acc)\s*(no\.?|number|#)?\s*[:\-]?\s*$", RegexOptions.IgnoreCase)] private static partial Regex AccountContext();
}
