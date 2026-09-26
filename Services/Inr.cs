using System.Globalization;

namespace AIWealthSimulator.Services;

/// <summary>Indian rupee formatting: lakh/crore digit grouping and short L / Cr forms.</summary>
public static class Inr
{
    private const decimal Lakh = 100_000m, Crore = 10_000_000m;

    // Set explicitly rather than trusting the OS culture data: 3 digits, then groups of 2.
    private static readonly NumberFormatInfo Grouping = new() { NumberGroupSeparator = ",", NumberGroupSizes = [3, 2], NumberDecimalSeparator = "." };

    /// <summary>Whole rupees, e.g. ₹2,50,00,000.</summary>
    public static string Format(decimal amount) =>
        Sign(amount) + "₹" + Math.Round(Math.Abs(amount), 0, MidpointRounding.AwayFromZero).ToString("#,##0", Grouping);

    /// <summary>Short form for headlines, e.g. ₹4.50 L or ₹2.50 Cr; below a lakh it matches <see cref="Format"/>.</summary>
    public static string Compact(decimal amount)
    {
        var abs = Math.Abs(amount);
        if (abs >= Crore) return Sign(amount) + "₹" + (abs / Crore).ToString("0.00", Grouping) + " Cr";
        if (abs >= Lakh) return Sign(amount) + "₹" + (abs / Lakh).ToString("0.00", Grouping) + " L";
        return Format(amount);
    }

    private static string Sign(decimal amount) => amount < 0 ? "−" : "";
}
