using System.Text.Json;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Tests;

public class AdvisorToolboxTests
{
    private readonly SimulationService _simulation = new();

    private static PortfolioViewModel Portfolio() => new()
    {
        ClientId = 1, ClientName = "Priya Sharma", RiskProfile = RiskProfiles.Balanced, OnboardingStatus = OnboardingStatuses.Approved,
        Holdings =
        [
            new() { SchemeName = "Flexi Cap", AssetClass = "Equity", Units = 3_000, Nav = 100, InvestedAmount = 250_000, RiskLevel = "Very High" },
            new() { SchemeName = "Corporate Bond", AssetClass = "Debt", Units = 2_000, Nav = 100, InvestedAmount = 190_000, RiskLevel = "Moderate" },
        ],
        Allocation = [new("Equity", 300_000, 60), new("Debt", 200_000, 40)],
        Goals = [new() { GoalId = 11, Name = "Retire at 55", TargetAmountToday = 25_000_000, TargetYear = 2044, InflationPercent = 6, MonthlySip = 25_000, StepUpPercent = 8, EarmarkPercent = 70 }],
    };

    private AdvisorToolbox Sut() => new(Portfolio(), [], _simulation, 2026);

    [Fact]
    public void Every_tool_has_a_valid_object_schema()
    {
        var names = Sut().Definitions.Select(d => d.Name).ToList();

        Assert.Equal(["get_portfolio", "project_goal", "simulate_sip", "stress_test", "risk_metrics", "compare_funds", "lookup_knowledge"], names);
        Assert.All(Sut().Definitions, d => Assert.Equal("object", JsonDocument.Parse(d.InputSchemaJson).RootElement.GetProperty("type").GetString()));
    }

    [Fact]
    public void project_goal_returns_exactly_what_the_simulator_computes()
    {
        var p = Portfolio();
        var expected = _simulation.ProjectGoal(GoalPlanner.BuildInput(p.Goals[0], p.CurrentValue, _simulation.AssumptionsFor(p.Allocation), new WhatIf(10_000), 2026));

        var call = Sut().Execute("project_goal", """{"goal_id": 11, "extra_monthly_sip": 10000}""");

        Assert.False(call.IsError);
        var json = JsonDocument.Parse(call.Output).RootElement;
        Assert.Equal(Math.Round(expected.Probability * 100, 1), json.GetProperty("probability_percent").GetDouble());
        Assert.Equal(expected.P50, json.GetProperty("median_corpus").GetDecimal());
    }

    [Fact]
    public void project_goal_with_an_unknown_goal_lists_the_valid_ids()
    {
        var call = Sut().Execute("project_goal", """{"goal_id": 99}""");

        Assert.True(call.IsError);
        Assert.Contains("11", call.Output);
    }

    [Fact]
    public void stress_test_reports_the_rupee_impact()
    {
        var call = Sut().Execute("stress_test", """{"scenario": "EquityCrash"}""");

        Assert.False(call.IsError);
        Assert.Equal(-300_000m * 0.38m + 200_000m * 0.03m, JsonDocument.Parse(call.Output).RootElement.GetProperty("impact").GetDecimal());
    }

    [Fact]
    public void Bad_input_is_returned_to_the_model_as_an_error_rather_than_thrown()
    {
        var sut = Sut();

        Assert.True(sut.Execute("stress_test", """{"scenario": "Meteor"}""").IsError);
        Assert.True(sut.Execute("stress_test", "not json").IsError);
        Assert.True(sut.Execute("delete_everything", "{}").IsError);
    }

    [Fact]
    public void Every_call_is_kept_for_the_audit_trail()
    {
        var sut = Sut();
        sut.Execute("get_portfolio", "{}");
        sut.Execute("stress_test", """{"scenario": "RateShock"}""");

        Assert.Equal(["get_portfolio", "stress_test"], sut.Calls.Select(c => c.Name));
    }
}

public class RuleBasedInsightsTests
{
    private static PortfolioViewModel Empty(string profile = RiskProfiles.Balanced) => new()
    {
        RiskProfile = profile, OnboardingStatus = OnboardingStatuses.Approved,
        Readiness = new ReadinessResult { IsReadyToInvest = true, Score = 100 },
    };

    [Fact]
    public void An_empty_portfolio_is_nudged_towards_a_first_SIP()
    {
        var insights = RuleBasedInsights.Generate(Empty(), []);

        Assert.Contains(insights, i => i.Contains("first SIP"));
    }

    [Fact]
    public void An_account_that_is_not_ready_leads_with_the_next_onboarding_step()
    {
        var p = Empty();
        p.Readiness = new ReadinessResult { IsReadyToInvest = false, NextAction = "Link a bank account for payments and payouts." };

        Assert.StartsWith("Link a bank account", RuleBasedInsights.Generate(p, [])[0]);
    }

    [Fact]
    public void Equity_well_above_the_profile_band_is_flagged()
    {
        var p = Empty(RiskProfiles.Balanced);
        p.Holdings = [new() { AssetClass = "Equity", Units = 900, Nav = 100 }, new() { AssetClass = "Debt", Units = 100, Nav = 100 }];
        p.Allocation = [new("Equity", 90_000, 90), new("Debt", 10_000, 10)];

        Assert.Contains(RuleBasedInsights.Generate(p, []), i => i.Contains("Equity is 90%"));
    }

    [Fact]
    public void A_goal_with_a_low_chance_of_success_is_flagged_with_its_probability()
    {
        var goal = new Goal { Name = "Retire at 55" };
        var projection = new GoalProjection(0.42, 1, 1, 1, 1, 1, []);

        Assert.Contains(RuleBasedInsights.Generate(Empty(), [(goal, projection)]), i => i.Contains("Retire at 55") && i.Contains("42%"));
    }
}

public class AIServiceTests
{
    [Fact]
    public async Task With_the_local_AI_switched_off_the_service_answers_from_rules()
    {
        var db = new InMemoryDb();
        var c = db.AddReadyClient();
        var simulation = new SimulationService();
        var portfolios = new PortfolioService(db, db, new OnboardingService(db, db, new ReadinessService(), FixedClock.Demo), simulation, FixedClock.Demo);
        var model = new ScriptedChatModel();
        var sut = new AIService(portfolios, simulation, model, Options.Create(new LocalAiOptions { Enabled = false }), FixedClock.Demo, NullLogger<AIService>.Instance);

        var insights = await sut.GetInsightsAsync(c.ClientId);
        var answer = await sut.AskAsync(c.ClientId, "Am I on track?", []);

        Assert.False(sut.IsConfigured);
        Assert.Equal("rules", insights.Source);
        Assert.Equal("rules", answer.Source);
        Assert.Contains("switched off", answer.Text);
        Assert.Empty(model.Requests);
    }
}
