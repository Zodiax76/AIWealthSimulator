using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

public class UiTests
{
    [Theory]
    [InlineData("InvestmentReady", "good")]
    [InlineData("Verified", "good")]
    [InlineData("SubmittedForVerification", "info")]
    [InlineData("VerificationInProgress", "info")]
    [InlineData("InProgress", "warn")]
    [InlineData("ChangesRequested", "warn")]
    [InlineData("Pending", "warn")]
    [InlineData("Rejected", "bad")]
    [InlineData(null, "muted")]
    public void StatusTone_maps_workflow_states_to_a_tone(string? status, string tone)
    {
        Assert.Equal(tone, Ui.StatusTone(status));
    }

    [Theory]
    [InlineData(0.85, "good", "On track")]
    [InlineData(0.80, "good", "On track")]
    [InlineData(0.65, "warn", "Needs attention")]
    [InlineData(0.30, "bad", "At risk")]
    public void Probability_bands_use_80_and_60_percent_thresholds(double p, string tone, string label)
    {
        Assert.Equal((tone, label), Ui.ProbabilityBand(p));
    }

    [Fact]
    public void Each_asset_class_has_its_own_colour_and_unknown_classes_are_grey()
    {
        var known = new[] { "Equity", "Hybrid", "Debt", "Gold", "Liquid" }.Select(Ui.AssetColor).ToList();

        Assert.Equal(known.Count, known.Distinct().Count());
        Assert.Equal("var(--asset-other)", Ui.AssetColor("Crypto"));
    }

    [Fact]
    public void Status_labels_are_written_for_people()
    {
        Assert.Equal("In progress", Ui.StatusLabel("InProgress"));
        Assert.Equal("Submitted for verification", Ui.StatusLabel("SubmittedForVerification"));
        Assert.Equal("Changes required", Ui.StatusLabel("ChangesRequired"));
    }

    [Fact]
    public void A_stored_time_is_shown_as_its_day_in_India()
    {
        // 20:00 UTC on 6 Oct is 01:30 on 7 Oct in India, the day the admin list's date filter counts it under.
        Assert.Equal("07 Oct 2026", Ui.IndiaDay(new DateTime(2026, 10, 6, 20, 0, 0)));
        Assert.Equal("06 Oct 2026", Ui.IndiaDay(new DateTime(2026, 10, 6, 18, 29, 0)));
    }
}
