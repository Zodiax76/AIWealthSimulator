using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Services;

/// <summary>
/// Mock mode's answer to a question, used when the local model isn't running. It recognises the common kinds of
/// question with keyword rules, calls the same read-only <see cref="AdvisorToolbox"/> tools the model would, and writes
/// the answer from the tool outputs, so every figure is still one the server computed. Returns null when it can't tell
/// what was asked; the caller then gives the general portfolio notes.
/// </summary>
public static partial class RulesAssistant
{
    public const string WhatICanAnswer =
        "In mock mode I can answer questions about your portfolio value and gains, your transactions, your onboarding, your goals, " +
        "past returns, risk, a market crash, what to invest in (suggestions), SIP what-ifs (for example \"₹10,000 a month for 15 years at 12%\") and investing terms (\"What is NAV?\").";

    public static string? Answer(AdvisorToolbox tools, PortfolioViewModel portfolio, string question)
    {
        var q = question.ToLowerInvariant();

        if (SipWhatIf(q) is { } sip) return sip.ReturnPercent is { } r
            ? SipCalculator(tools.Execute("sip_calculator", Json(new { monthly_sip = sip.Monthly, lump_sum = sip.Lump, years = sip.Years, annual_return_percent = r })))
            : SimulateSip(tools.Execute("simulate_sip", Json(new { monthly_sip = sip.Monthly, lump_sum = sip.Lump, years = sip.Years })));
        if (DefinitionQuestion().IsMatch(q) && !q.Contains(" my ")) return Knowledge(tools.Execute("lookup_knowledge", Json(new { topic = question })));
        if (Has(q, "suggest", "recommend", "rebalanc", "should i buy", "should i invest", "what should i", "which stock", "which share", "suits me", "suit me", "where should i", "what to buy"))
            return Suggest(tools.Execute("get_suggestions", "{}"));
        if (Has(q, "crash", "stress", "shock", "stagflation", "rupee fall", "rupee falls", "rates rise", "interest rate"))
            return Stress(tools.Execute("stress_test", Json(new { scenario = Scenario(q) })));
        if (Has(q, "goal", "retire", "on track", "chance") || portfolio.Goals.Any(g => Names(g, q))) return Goals(tools, portfolio, q);
        if (Has(q, "transaction", "bought", "purchase", "redeem", "redemption", "sold", "statement", "history"))
            return Transactions(tools.Execute("get_transactions", Json(new { type = TransactionType(q), limit = 5 })));
        if (Has(q, "onboard", "kyc", "pending", "verif", "document", "approv", "can i invest", "account ready", "ready to invest", "status"))
            return Onboarding(tools.Execute("get_onboarding_status", "{}"));
        if (Has(q, "return", "perform", "past year", "last year", "this year", "went up", "went down", "dropped", "fell"))
            return Performance(tools.Execute("scheme_performance", "{}"));
        if (Has(q, "risk", "volatil", "concentrat", "diversif", "safe")) return Risk(tools.Execute("risk_metrics", "{}"));
        if (Has(q, "allocation", "split", "asset class", "equity", "debt", " mix")) return Allocation(tools.Execute("get_portfolio", "{}"));
        if (Has(q, "worth", "value", "gain", "profit", "loss", "invested", "holding", "allocation", "portfolio", "how am i doing", "how much"))
            return Portfolio(tools.Execute("get_portfolio", "{}"));
        return null;
    }

    // ---------------- reading the question ----------------

    private sealed record SipQuestion(decimal Monthly, decimal Lump, int Years, decimal? ReturnPercent);

    /// <summary>"₹10,000 a month for 15 years at 12%", "5k monthly for 10 years", "1 lakh lump sum for 5 years".</summary>
    private static SipQuestion? SipWhatIf(string q)
    {
        if (YearsPattern().Match(q) is not { Success: true } y || !int.TryParse(y.Groups[1].Value, out var years)) return null;
        var rest = q.Remove(y.Index, y.Length);
        decimal? rate = null;
        if (PercentPattern().Match(rest) is { Success: true } p)
        {
            rate = decimal.Parse(p.Groups[1].Value, CultureInfo.InvariantCulture);
            rest = rest.Remove(p.Index, p.Length);
        }
        var amount = AmountPattern().Matches(rest).Select(Amount).FirstOrDefault(a => a >= 100);
        if (amount == 0) return null;
        var lump = Has(q, "lump", "one-time", "one time", "at once") && !Has(q, "month");
        return new SipQuestion(lump ? 0 : amount, lump ? amount : 0, years, rate);
    }

    private static decimal Amount(Match m)
    {
        var n = decimal.Parse(m.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture);
        return n * m.Groups[2].Value switch
        {
            "k" or "thousand" => 1_000,
            "l" or "lakh" or "lakhs" or "lac" => 100_000,
            "cr" or "crore" or "crores" => 10_000_000,
            _ => 1,
        };
    }

    private static string Scenario(string q) =>
        Has(q, "stagflation", "inflation") ? "Stagflation"
        : Has(q, "rupee") ? "RupeeFall"
        : Has(q, "rate") ? "RateShock"
        : "EquityCrash";

    private static string? TransactionType(string q) =>
        Has(q, "redeem", "redemption", "sold") ? "Redemption"
        : Has(q, " sip") ? "SIP"
        : Has(q, "bought", "purchase") ? "Purchase"
        : null;

    private static bool Has(string q, params string[] words) => words.Any(q.Contains);

    // ---------------- writing the answer from tool outputs ----------------

    private static string SipCalculator(ToolCallRecord call) => Read(call, o =>
        $"Investing {Inr.Format(D(o, "monthly_sip"))} a month for {o.GetProperty("years").GetInt32()} years at an assumed {N(o, "assumed_annual_return_percent")}% a year, " +
        $"you would put in {S(o, "total_invested_text")} and could end with about {S(o, "final_value_text")}, a gain of {S(o, "gain_text")}.\n{S(o, "note")}");

    private static string SimulateSip(ToolCallRecord call) => Read(call, o =>
        $"Investing {Inr.Format(D(o, "monthly_sip") > 0 ? D(o, "monthly_sip") : D(o, "lump_sum"))}{(D(o, "monthly_sip") > 0 ? " a month" : " once")} for {o.GetProperty("years").GetInt32()} years " +
        $"(in total {S(o, "total_invested_text")}), the middle outcome of the simulation is {S(o, "median_value_text")}. " +
        $"8 in 10 simulated outcomes end between {S(o, "p10_value_text")} and {S(o, "p90_value_text")}.\n{S(o, "note")}");

    private static string Knowledge(ToolCallRecord call) => Read(call, o =>
        o.GetProperty("found").GetBoolean()
            ? string.Join("\n\n", o.GetProperty("articles").EnumerateArray().Take(1).Select(a => $"{S(a, "title")}: {S(a, "text")}"))
            : "I don't have an approved explanation for that. Topics I can explain: " +
              string.Join(", ", o.GetProperty("available_topics").EnumerateArray().Select(t => t.GetString())) + ".");

    private static string Stress(ToolCallRecord call) => Read(call, o =>
        $"{S(o, "description")}: your holdings worth {Inr.Compact(D(o, "value_before"))} would be worth about {Inr.Compact(D(o, "value_after"))}, " +
        $"a {(D(o, "impact") < 0 ? "fall" : "rise")} of {Inr.Compact(Math.Abs(D(o, "impact")))}.\n" +
        string.Join("\n", o.GetProperty("by_asset_class").EnumerateArray().Where(a => D(a, "impact") != 0)
            .Select(a => $"- {S(a, "asset_class")}: {(D(a, "shock_percent") < 0 ? "down" : "up")} {N(a, "shock_percent", abs: true)}%, {Inr.Compact(Math.Abs(D(a, "impact")))}")) +
        "\nThis is an illustrative shock, not a forecast.");

    /// <summary>True when the question names this goal: "retirement" names "Retire at 55", "degree" names "Daughter's engineering degree".</summary>
    private static bool Names(Goal goal, string q) =>
        GoalWords().Matches(goal.Name.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length >= 4 && w != "goal")
            .Any(w => q.Contains(w[..Math.Min(w.Length, 5)]));

    private static string Suggest(ToolCallRecord call) => Read(call, o =>
    {
        var lines = new List<string> { $"Suggestions for your {S(o, "risk_profile")} profile, worked out by the simulator's rules:" };
        var picks = o.GetProperty("fund_picks").EnumerateArray().ToList();
        if (picks.Count > 0)
            lines.Add("Funds for your model mix: " + string.Join("; ", picks.Select(p =>
                $"{S(p, "asset_class")} {N(p, "target_percent")}%: {S(p, "fund")}" + (p.GetProperty("fits_profile").GetBoolean() ? "" : " (above your profile, so it needs the risk tick)"))) + ".");
        var moves = o.GetProperty("rebalance").EnumerateArray().ToList();
        lines.Add(moves.Count == 0 ? S(o, "rebalance_note")
            : "Rebalancing: " + string.Join("; ", moves.Select(m => $"{S(m, "action")} {S(m, "amount_text")} of {S(m, "asset_class")}" + (S(m, "instrument") is { Length: > 0 } i ? $" ({i})" : ""))) + ".");
        foreach (var g in o.GetProperty("sip_per_goal").EnumerateArray()) lines.Add($"{S(g, "goal")}: {S(g, "advice")}");
        var stocks = o.GetProperty("stocks");
        var stockPicks = stocks.GetProperty("picks").EnumerateArray().ToList();
        lines.Add(stockPicks.Count == 0 ? $"Stocks: {S(stocks, "note")}"
            : "Stocks: " + string.Join("; ", stockPicks.Select(p => $"{S(p, "company")} ({S(p, "sector")}), {p.GetProperty("shares").GetInt32()} shares for about {S(p, "amount_text")}")) + $". {S(stocks, "note")}");
        lines.Add(S(o, "disclaimer"));
        return string.Join("\n", lines);
    });

    private static string Goals(AdvisorToolbox tools, PortfolioViewModel portfolio, string q)
    {
        if (portfolio.Goals.Count == 0) return "You haven't saved any goals yet. Add one on the Goals page, and I can tell you its chance of success.";
        var named = portfolio.Goals.Where(g => Names(g, q)).ToList();
        var lines = (named.Count > 0 ? named : portfolio.Goals).Select(g => Read(tools.Execute("project_goal", Json(new { goal_id = g.GoalId })), o =>
        {
            var line = $"- {S(o, "goal")}: a {N(o, "probability_percent")}% chance of reaching {Inr.Compact(D(o, "target_inflated"))} by {o.GetProperty("target_year").GetInt32()} on the current plan.";
            return o.GetProperty("required_monthly_sip_for80_percent").ValueKind == JsonValueKind.Number
                ? line + $" A monthly SIP of about {Inr.Format(D(o, "required_monthly_sip_for80_percent"))} would give an 80% chance."
                : line;
        }));
        return "From 2,000 simulated market paths:\n" + string.Join("\n", lines) + "\nThese are projections, not promises.";
    }

    private static string Transactions(ToolCallRecord call) => Read(call, o =>
        o.GetProperty("count").GetInt32() == 0
            ? "You have no transactions of that kind yet."
            : "Your latest transactions:\n" +
              string.Join("\n", o.GetProperty("transactions").EnumerateArray().Select(t => $"- {S(t, "date")}: {S(t, "type")} of {S(t, "amount_text")} in {S(t, "fund")}")) +
              $"\nIn total you have bought {S(o, "total_bought_text")} and redeemed {S(o, "total_redeemed_text")}.");

    private static string Onboarding(ToolCallRecord call) => Read(call, o =>
    {
        var lines = new List<string> { $"Your onboarding status is {S(o, "status")}, with {N(o, "complete_percent")}% of the sections complete." };
        var sections = o.GetProperty("sections").EnumerateArray().ToList();
        var missing = sections.Where(s => !s.GetProperty("complete").GetBoolean()).Select(s => S(s, "section")).ToList();
        if (missing.Count > 0) lines.Add("Still to complete: " + string.Join(", ", missing) + ".");
        foreach (var s in sections.Where(s => s.GetProperty("admin_remarks").ValueKind == JsonValueKind.String && S(s, "review") == "Changes required"))
            lines.Add($"Operations asked for a change to {S(s, "section")}: \"{S(s, "admin_remarks")}\"");
        if (sections.Any(s => s.GetProperty("awaiting_your_confirmation").GetBoolean()))
            lines.Add("Operations updated some of your details for you. Please confirm them on your dashboard.");
        lines.Add(o.GetProperty("ready_to_invest").GetBoolean() ? "You can invest now." : $"Next: {S(o, "next_action")}");
        return string.Join("\n", lines);
    });

    private static string Performance(ToolCallRecord call) => Read(call, o =>
    {
        var schemes = o.GetProperty("schemes").EnumerateArray().ToList();
        if (schemes.Count == 0) return "You don't hold any schemes yet, so there are no returns to show.";
        return "Over the past year, from the simulator's synthetic NAV history:\n" +
               string.Join("\n", schemes.Select(s => s.GetProperty("one_year_return_percent").ValueKind == JsonValueKind.Number
                   ? $"- {S(s, "fund")}: {(D(s, "one_year_return_percent") < 0 ? "down" : "up")} {N(s, "one_year_return_percent", abs: true)}%"
                   : $"- {S(s, "fund")}: less than a year of history")) +
               "\nPast returns don't predict future ones.";
    });

    private static string Risk(ToolCallRecord call) => Read(call, o =>
        $"Your mix has an expected return of about {N(o, "expected_return_percent")}% a year, with volatility of {N(o, "volatility_percent")}%. " +
        $"In a bad year (1 in 20), it could fall by about {S(o, "one_year_value_at_risk_text")}. " +
        $"Equity is {N(o, "equity_percent")}% of the portfolio, against about {N(o, "equity_ceiling_percent")}% for your profile." +
        (o.GetProperty("largest_holding").ValueKind == JsonValueKind.String ? $" Your largest holding is {S(o, "largest_holding")}, at {N(o, "largest_holding_percent")}%." : "") +
        "\nThese use the simulator's illustrative assumptions.");

    private static string Portfolio(ToolCallRecord call) => Read(call, o =>
    {
        var holdings = o.GetProperty("holdings").EnumerateArray().ToList();
        if (holdings.Count == 0)
            return o.GetProperty("ready_to_invest").GetBoolean() ? "You have no investments yet. Browse the schemes to make a first purchase or start a SIP." : $"You have no investments yet. {S(o, "next_action")}";
        var gain = D(o, "unrealised_gain");
        var lines = new List<string>
        {
            $"Your portfolio is worth {S(o, "current_value_text")}. The units you hold cost {S(o, "invested_text")}, " +
            $"so your unrealised {(gain < 0 ? "loss" : "gain")} is {S(o, "unrealised_gain_text")} ({N(o, "overall_return_percent", abs: true)}%).",
        };
        if (D(o, "realised_gain") != 0) lines.Add($"Redemptions so far have booked a realised {(D(o, "realised_gain") < 0 ? "loss" : "gain")} of {S(o, "realised_gain_text")}.");
        var biggest = holdings.MaxBy(h => D(h, "value"));
        lines.Add($"Your largest holding is {S(biggest, "fund")}, worth {S(biggest, "value_text")}.");
        return string.Join("\n", lines);
    });

    private static string Allocation(ToolCallRecord call) => Read(call, o =>
    {
        var slices = o.GetProperty("allocation").EnumerateArray().ToList();
        if (slices.Count == 0) return "You have no investments yet, so there is no split to show.";
        var model = o.GetProperty("model_allocation_for_profile").EnumerateArray().Select(a => $"{S(a, "asset_class")} {N(a, "percent")}%").ToList();
        return "Your money is split: " + string.Join(", ", slices.Select(a => $"{S(a, "asset_class")} {N(a, "percent")}% ({Inr.Compact(D(a, "value"))})")) + "." +
               (model.Count > 0 ? $"\nThe model mix for a {S(o, "risk_profile")} profile is {string.Join(", ", model)}." : "");
    });

    // ---------------- helpers ----------------

    private static string Read(ToolCallRecord call, Func<JsonElement, string> write)
    {
        using var doc = JsonDocument.Parse(call.Output);
        return call.IsError ? "I couldn't work that out: " + S(doc.RootElement, "error") : write(doc.RootElement);
    }

    private static string Json(object args) => JsonSerializer.Serialize(args, new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    private static string S(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    private static decimal D(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : 0;
    private static string N(JsonElement e, string name, bool abs = false) =>
        (abs ? Math.Abs(D(e, name)) : D(e, name)).ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\s*(what\s+(is|are|does)\b|what's\s+(a|an|the)\b|explain\b|define\b|meaning of\b)")]
    private static partial Regex DefinitionQuestion();

    [GeneratedRegex(@"[a-z]+")]
    private static partial Regex GoalWords();

    [GeneratedRegex(@"\b(\d{1,2})\s*(?:years?|yrs?)\b")]
    private static partial Regex YearsPattern();

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*(?:%|percent\b)")]
    private static partial Regex PercentPattern();

    [GeneratedRegex(@"(?:₹|rs\.?|inr)?\s*(\d[\d,]*(?:\.\d+)?)\s*(k|thousand|lakhs?|lac|l|crores?|cr)?\b")]
    private static partial Regex AmountPattern();
}
