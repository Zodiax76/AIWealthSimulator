using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>One paragraph of the "AI perspective" on a fund or stock page. Icon is a Bootstrap Icons name.</summary>
public record PerspectiveItem(string Title, string Icon, string Text);

/// <summary>
/// The "AI perspective" block on a fund or stock page: what the simulator's own data says about it, compared with the
/// other funds of the same asset class (or the other stocks) in this catalogue. Fixed rules over synthetic data, so the
/// same fund always reads the same way; the assistant can explain it further, but never changes a figure.
/// </summary>
public static class FundPerspective
{
    public static List<PerspectiveItem> Build(MutualFundScheme scheme, SchemeReturns returns, IReadOnlyList<(MutualFundScheme Scheme, SchemeReturns Returns)> peers,
        bool isSuitable, string? riskProfile)
    {
        var kind = scheme.IsStock ? "stock" : "fund";
        var group = scheme.IsStock ? "the other stocks" : $"the other {scheme.AssetClass.ToLowerInvariant()} funds";
        List<PerspectiveItem> items = [];

        // Performance against peers.
        var peerOne = Average(peers.Select(p => p.Returns.OneYearPercent));
        var peerThree = Average(peers.Select(p => p.Returns.ThreeYearAnnualPercent));
        string performance;
        if (returns.OneYearPercent is not { } one) performance = $"There is not enough price history yet to judge this {kind}'s performance.";
        else
        {
            performance = $"Over the past year this {kind} returned {Signed(one)}.";
            if (peerOne is { } avg)
                performance += $" That is {(one >= avg ? "above" : "below")} the {Signed(avg)} average of {group} in the simulator ({peers.Count}).";
            if (returns.ThreeYearAnnualPercent is { } three)
                performance += $" Over three years it made {Signed(three)} a year" + (peerThree is { } a3 ? $", against {Signed(a3)} for its peers." : ".");
        }
        items.Add(new PerspectiveItem("Performance", "graph-up-arrow", performance));

        // Risk: the riskometer and how much the price swings.
        var peerVol = Average(peers.Select(p => (decimal?)p.Scheme.SimulatedVolatilityPercent));
        var risk = $"Its riskometer is {scheme.RiskLevel}. Its price swings about {scheme.SimulatedVolatilityPercent:0}% a year";
        risk += peerVol is { } v ? $", {(scheme.SimulatedVolatilityPercent <= v ? "below" : "above")} the {v:0}% typical of {group}." : ".";
        items.Add(new PerspectiveItem("Risk", "activity", risk));

        items.Add(new PerspectiveItem("What it is", "info-circle", Purpose(scheme)));

        if (!scheme.IsStock)
        {
            var peerCost = Average(peers.Where(p => !p.Scheme.IsStock).Select(p => (decimal?)p.Scheme.ExpenseRatio));
            var cost = $"It charges {scheme.ExpenseRatio:0.00}% a year (the expense ratio), taken from the fund's value whether it does well or not.";
            if (peerCost is { } c) cost += $" That is {(scheme.ExpenseRatio <= c ? "cheaper than" : "dearer than")} the {c:0.00}% average of {group}.";
            items.Add(new PerspectiveItem("Cost", "receipt", cost));
        }

        items.Add(new PerspectiveItem("Fit for you", "person-check", riskProfile is null
            ? "Take the risk questionnaire to see whether this suits you: your profile sets how much risk is sensible."
            : isSuitable
                ? $"Its riskometer is within what your {riskProfile} profile allows."
                : $"Its riskometer is above your {riskProfile} profile, so you'll be asked to confirm before buying."));

        items.Add(new PerspectiveItem("Limitations", "exclamation-circle",
            "This reading uses synthetic prices and a simple comparison within this simulator's small catalogue. Past returns don't predict future ones, and this is not investment advice."));
        return items;
    }

    private static string Purpose(MutualFundScheme s) => s.IsStock
        ? $"A share in one company in the {s.Category.ToLowerInvariant()} sector. Owning one company is riskier than a fund that spreads money across many."
        : s.AssetClass switch
        {
            "Equity" => "An equity fund owns company shares: the highest long-term growth, with the biggest falls along the way. Usually for goals five or more years away.",
            "Debt" => "A debt fund lends to governments and companies for interest: steadier and usually lower returns. Often used for goals one to three years away.",
            "Hybrid" => "A hybrid fund mixes shares and bonds, so it swings less than pure equity while still aiming to grow.",
            "Gold" => "A gold fund tracks the price of gold, which often holds up when shares fall: a small slice can steady a portfolio.",
            "Liquid" => "A liquid fund holds very short-term debt: for parking money for days or weeks, not for growth.",
            _ => $"A {s.Category.ToLowerInvariant()} fund.",
        };

    private static decimal? Average(IEnumerable<decimal?> values)
    {
        var list = values.OfType<decimal>().ToList();
        return list.Count == 0 ? null : Math.Round(list.Average(), 2);
    }

    private static string Signed(decimal v) => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.0") + "%";
}
