using System.Security.Cryptography;
using System.Text;

namespace AIWealthSimulator.Models;

/// <summary>
/// Synthetic NAVs: the same formula as 03_SeedDemoData.sql, so the SQL seed, the in-memory demo data and the days added
/// later all agree. Business days only, starting 2 Jan 2023.
///
///     daily log return  r = (mu - sigma^2/2)/252 + sigma/sqrt(252) * z
///     NAV on day d      = StartNav * exp(r1 + r2 + ... + rd)
///
/// z is a standard normal number built (Box-Muller) from two SHA-256 hashes of the scheme code and date, so a given
/// scheme and date always produce the same NAV, on any PC. These are not real prices and predict nothing.
/// </summary>
public static class NavGenerator
{
    public static readonly DateTime SeriesStart = new(2023, 1, 2);

    public static bool IsBusinessDay(DateTime d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>Every business-day NAV from the series start to <paramref name="to"/> (inclusive), oldest first.</summary>
    public static IEnumerable<NavPoint> Series(MutualFundScheme scheme, DateTime to)
    {
        var mu = (double)scheme.SimulatedReturnPercent / 100;
        var sigma = (double)scheme.SimulatedVolatilityPercent / 100;
        var drift = (mu - sigma * sigma / 2) / 252;
        var scale = sigma / Math.Sqrt(252);
        double sum = 0;
        for (var d = SeriesStart; d <= to.Date; d = d.AddDays(1))
        {
            if (!IsBusinessDay(d)) continue;
            var z = Math.Sqrt(-2 * Math.Log(Uniform(scheme.SchemeCode, d, 'a'))) * Math.Cos(2 * Math.PI * Uniform(scheme.SchemeCode, d, 'b'));
            sum += drift + scale * z;
            yield return new NavPoint(scheme.SchemeId, d, Math.Round(scheme.StartNav * (decimal)Math.Exp(sum), 4));
        }
    }

    /// <summary>
    /// A number in (0, 1) from a hash, matching the SQL:
    /// (ABS(CAST(HASHBYTES('SHA2_256', 'code:yyyymmdd:a') AS BIGINT) % 1000000007) + 1) / 1000000008.0.
    /// SQL Server's CAST keeps the last 8 bytes of the hash, read big-endian.
    /// </summary>
    internal static double Uniform(string schemeCode, DateTime day, char salt)
    {
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes($"{schemeCode}:{day:yyyyMMdd}:{salt}"));
        long x = 0;
        for (var i = 24; i < 32; i++) x = (x << 8) | hash[i];
        var n = Math.Abs(x % 1_000_000_007) + 1;
        // SQL Server keeps 12 decimal places of this division and drops the rest (it truncates, it doesn't round).
        return (double)(Math.Truncate((decimal)n / 1_000_000_008m * 1_000_000_000_000m) / 1_000_000_000_000m);
    }
}
