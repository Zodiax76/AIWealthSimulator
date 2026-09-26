using AIWealthSimulator.Services;

namespace AIWealthSimulator.Tests;

public class InrTests
{
    [Theory]
    [InlineData(1000, "₹1,000")]
    [InlineData(100000, "₹1,00,000")]
    [InlineData(25000000, "₹2,50,00,000")]
    [InlineData(999.6, "₹1,000")]
    [InlineData(-4500, "−₹4,500")]
    public void Format_uses_Indian_digit_grouping(decimal amount, string expected)
    {
        Assert.Equal(expected, Inr.Format(amount));
    }

    [Theory]
    [InlineData(9999, "₹9,999")]
    [InlineData(450000, "₹4.50 L")]
    [InlineData(25000000, "₹2.50 Cr")]
    [InlineData(-1250000, "−₹12.50 L")]
    public void Compact_switches_to_lakh_and_crore(decimal amount, string expected)
    {
        Assert.Equal(expected, Inr.Compact(amount));
    }
}
