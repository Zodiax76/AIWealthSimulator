using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>One point on the portfolio chart: what the holdings were worth that day, and what they had cost.</summary>
public record ValuePoint(DateTime Date, decimal Value, decimal Invested);

/// <summary>The dashboard and holdings performance figures, worked out on the server from the ledger and NAV history.</summary>
public sealed record PortfolioPerformance(
    IReadOnlyList<ValuePoint> Series,
    decimal? XirrPercent,
    decimal? TodayChange,
    decimal? TodayChangePercent,
    DateTime? AsOf)
{
    public static readonly PortfolioPerformance Empty = new([], null, null, null, null);
}

/// <summary>
/// Portfolio performance maths, kept pure (no database) so each rule is unit-tested: the value-over-time series,
/// XIRR, today's change and the biggest contributors. The language model never works these out; it only explains them.
/// </summary>
public static class PortfolioAnalytics
{
    /// <summary>
    /// Replays the ledger day by day: units and average cost per scheme, valued at that day's NAV (or the last NAV
    /// before it). One point a week from the first transaction, plus <paramref name="asOf"/> itself.
    /// </summary>
    public static List<ValuePoint> ValueSeries(IReadOnlyList<Transaction> transactions, IReadOnlyDictionary<int, IReadOnlyList<NavPoint>> navs, DateTime asOf)
    {
        var ordered = transactions.OrderBy(t => t.NavDate).ThenBy(t => t.TransactionId).ToList();
        if (ordered.Count == 0) return [];

        var units = new Dictionary<int, decimal>();
        var cost = new Dictionary<int, decimal>();
        var points = new List<ValuePoint>();
        var next = 0;
        var start = ordered[0].NavDate.Date;
        var end = asOf.Date;

        for (var day = start; ; day = day.AddDays(7))
        {
            if (day > end) day = end;
            for (; next < ordered.Count && ordered[next].NavDate.Date <= day; next++)
            {
                var t = ordered[next];
                var held = units.GetValueOrDefault(t.SchemeId);
                var paid = cost.GetValueOrDefault(t.SchemeId);
                if (t.TransactionType == TransactionTypes.Redemption)
                {
                    var sold = Math.Min(t.Units, held);
                    units[t.SchemeId] = held - sold;
                    cost[t.SchemeId] = paid - (t.CostOfUnitsSold ?? (held == 0 ? 0 : Math.Round(paid * sold / held, 2)));
                }
                else
                {
                    units[t.SchemeId] = held + t.Units;
                    cost[t.SchemeId] = paid + t.Amount;
                }
            }
            var value = units.Where(u => u.Value > 0).Sum(u => u.Value * NavOn(navs, u.Key, day));
            points.Add(new ValuePoint(day, Math.Round(value, 2), Math.Round(cost.Values.Sum(), 2)));
            if (day == end) break;
        }
        return points;
    }

    /// <summary>The NAV on <paramref name="day"/>, or the last one before it (weekends, holidays); the first NAV if there is none before.</summary>
    public static decimal NavOn(IReadOnlyDictionary<int, IReadOnlyList<NavPoint>> navs, int schemeId, DateTime day)
    {
        if (!navs.TryGetValue(schemeId, out var list) || list.Count == 0) return 0;
        int lo = 0, hi = list.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (list[mid].NavDate.Date <= day.Date) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return list[found < 0 ? 0 : found].Nav;
    }

    /// <summary>XIRR cash flows: purchases and SIPs out (negative), redemptions in, and today's value in, as of today.</summary>
    public static List<(DateTime When, decimal Amount)> CashFlows(IEnumerable<Transaction> transactions, decimal currentValue, DateTime asOf)
    {
        var flows = transactions
            .OrderBy(t => t.NavDate)
            .Select(t => (t.NavDate.Date, t.TransactionType == TransactionTypes.Redemption ? t.Amount : -t.Amount))
            .ToList();
        if (currentValue > 0) flows.Add((asOf.Date, currentValue));
        return flows;
    }

    /// <summary>
    /// The annualised return that makes the flows' present value zero (Excel's XIRR), as a percentage. Null when it
    /// isn't meaningful: no money both in and out, or less than a month between the first and last flow.
    /// </summary>
    public static decimal? Xirr(IReadOnlyList<(DateTime When, decimal Amount)> flows)
    {
        if (flows.Count < 2 || !flows.Any(f => f.Amount < 0) || !flows.Any(f => f.Amount > 0)) return null;
        var first = flows.Min(f => f.When);
        if ((flows.Max(f => f.When) - first).TotalDays < 30) return null;

        double Npv(double rate) => flows.Sum(f => (double)f.Amount / Math.Pow(1 + rate, (f.When - first).TotalDays / 365.0));

        // Bisection: robust where Newton's method can overshoot. NPV falls as the rate rises.
        double lo = -0.99, hi = 10;
        double fLo = Npv(lo), fHi = Npv(hi);
        if (double.IsNaN(fLo) || double.IsNaN(fHi) || Math.Sign(fLo) == Math.Sign(fHi)) return null;
        for (var i = 0; i < 200 && hi - lo > 1e-9; i++)
        {
            var mid = (lo + hi) / 2;
            var fMid = Npv(mid);
            if (Math.Sign(fMid) == Math.Sign(fLo)) { lo = mid; fLo = fMid; } else hi = mid;
        }
        return Math.Round((decimal)((lo + hi) / 2 * 100), 2);
    }

    /// <summary>The holdings valued at the latest NAV against the NAV before it: the day's change in rupees and percent.</summary>
    public static (decimal Amount, decimal Percent)? TodayChange(IReadOnlyList<PortfolioHolding> holdings, IReadOnlyDictionary<int, IReadOnlyList<NavPoint>> navs)
    {
        decimal now = 0, before = 0;
        foreach (var h in holdings.Where(h => h.Units > 0))
        {
            if (!navs.TryGetValue(h.SchemeId, out var list) || list.Count < 2) continue;
            now += h.Units * list[^1].Nav;
            before += h.Units * list[^2].Nav;
        }
        if (before == 0) return null;
        var change = Math.Round(now - before, 2);
        return (change, Math.Round(change / before * 100, 2));
    }

    /// <summary>The biggest unrealised gains (contributors) and the losses (detractors), largest first.</summary>
    public static (List<PortfolioHolding> Contributors, List<PortfolioHolding> Detractors) Movers(IEnumerable<PortfolioHolding> holdings, int take = 3)
    {
        var list = holdings.Where(h => h.Units > 0).ToList();
        return (list.Where(h => h.Gain > 0).OrderByDescending(h => h.Gain).Take(take).ToList(),
                list.Where(h => h.Gain < 0).OrderBy(h => h.Gain).Take(take).ToList());
    }
}
