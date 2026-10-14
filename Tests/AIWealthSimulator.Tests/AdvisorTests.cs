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
        ClientId = 1, ClientName = "Priya Sharma", RiskProfile = RiskProfiles.Balanced, OnboardingStatus = OnboardingStatuses.InvestmentReady,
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

        Assert.Equal(["get_portfolio", "get_transactions", "scheme_performance", "get_onboarding_status", "sip_calculator", "project_goal", "simulate_sip", "stress_test", "risk_metrics", "compare_funds", "lookup_knowledge", "get_suggestions"], names);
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

    // Small models often guess a goal_id instead of reading it from get_portfolio (the 7 Oct 2026 evaluation lost most
    // goal questions that way), so project_goal also finds a goal by words from its name.
    private AdvisorToolbox TwoGoals()
    {
        var p = Portfolio();
        p.Goals.Add(new() { GoalId = 12, Name = "Daughter's engineering degree", TargetAmountToday = 2_500_000, TargetYear = 2034, InflationPercent = 8, MonthlySip = 15_000, EarmarkPercent = 30 });
        return new(p, [], _simulation, 2026);
    }

    private static string GoalOf(ToolCallRecord call) => JsonDocument.Parse(call.Output).RootElement.GetProperty("goal").GetString()!;

    [Theory]
    [InlineData("""{"goal_name": "retirement"}""", "Retire at 55")]
    [InlineData("""{"goal_name": "engineering college"}""", "Daughter's engineering degree")]
    [InlineData("""{"goal_id": 1, "goal_name": "daughter's education"}""", "Daughter's engineering degree")]   // a guessed id loses to the name
    [InlineData("""{"goal_id": 12, "goal_name": "retire"}""", "Daughter's engineering degree")]              // a real id wins
    public void project_goal_finds_a_goal_by_words_from_its_name(string input, string expected)
    {
        var call = TwoGoals().Execute("project_goal", input);

        Assert.False(call.IsError, call.Output);
        Assert.Equal(expected, GoalOf(call));
    }

    [Fact]
    public void project_goal_with_no_way_to_tell_the_goals_apart_names_each_one_and_asks_for_another_call()
    {
        var call = TwoGoals().Execute("project_goal", """{"goal_id": 1}""");

        Assert.True(call.IsError);
        var error = JsonDocument.Parse(call.Output).RootElement.GetProperty("error").GetString();
        Assert.Contains("goal_id 11 = Retire at 55", error);
        Assert.Contains("goal_id 12 = Daughter's engineering degree", error);
        Assert.Contains("Call project_goal again", error);
    }

    [Fact]
    public void project_goal_writes_every_rupee_figure_out_as_well()
    {
        // The 7B model turned 4,28,15,087 into "₹42.81 Cr" by itself; it copies a written-out figure correctly.
        var json = JsonDocument.Parse(Sut().Execute("project_goal", """{"goal_id": 11}""").Output).RootElement;

        foreach (var field in new[] { "target_inflated", "median_corpus", "p10_corpus", "p90_corpus", "total_contributed", "monthly_sip_used", "required_monthly_sip_for80_percent" })
            Assert.Equal(Inr.Compact(json.GetProperty(field).GetDecimal()), json.GetProperty(field + "_text").GetString());
    }

    [Fact]
    public void project_goal_without_an_id_uses_the_only_goal()
    {
        var call = Sut().Execute("project_goal", "{}");

        Assert.False(call.IsError, call.Output);
        Assert.Equal("Retire at 55", GoalOf(call));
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
        RiskProfile = profile, OnboardingStatus = OnboardingStatuses.InvestmentReady,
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
        var world = new TestWorld();
        var (userId, clientId) = await world.InvestmentReadyAsync();
        var model = new ScriptedChatModel();
        var sut = world.Ai(model, new LocalAiOptions { Enabled = false });

        var insights = await sut.GetInsightsAsync(clientId, userId);
        var answer = await sut.AskAsync(clientId, userId, "Am I on track?", []);

        Assert.False(sut.IsConfigured);
        Assert.Equal("rules", insights.Source);
        Assert.Equal("rules", answer.Source);
        Assert.Contains("switched off", answer.Text);
        Assert.Empty(model.Requests);
    }
}

/// <summary>
/// Mock mode (no local model) still answers the question asked, using the same read-only tools as the model, so every
/// figure in the answer is one the server computed (brief §14: explain portfolio, transactions, SIP maths, terms).
/// </summary>
public class MockModeTests
{
    private static async Task<(TestWorld World, int UserId, int ClientId)> PriyaAsync()
    {
        var store = AIWealthSimulator.Data.DemoSeeder.CreateSeeded(new Microsoft.AspNetCore.Identity.PasswordHasher<User>(), TestWorld.Today);
        var priya = (await store.GetByEmailAsync("demo@aiwealth.local"))!;
        return (new TestWorld(Stores.InMemory(store)), priya.UserId, (await store.GetClientIdForUserAsync(priya.UserId))!.Value);
    }

    private static async Task<AdvisorReply> AskAsync(string question)
    {
        var (world, userId, clientId) = await PriyaAsync();
        return await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, question, []);
    }

    private static void Grounded(AdvisorReply reply, string tool)
    {
        Assert.Equal("rules", reply.Source);
        Assert.Contains(reply.ToolCalls, c => c.Name == tool && !c.IsError);
        Assert.Empty(GroundingCheck.FindUnsupportedFigures(reply.Text, reply.ToolCalls.Select(c => c.Output)));
    }

    // The suggestion buttons under the assistant panel (Views/Shared/_Copilot.cshtml) are what a demo clicks first.
    [Theory]
    [InlineData("What is the difference between my invested amount and current value?", "get_portfolio")]
    [InlineData("What do you suggest I invest in?", "get_suggestions")]
    [InlineData("Explain my recent transactions", "get_transactions")]
    [InlineData("Am I on track for Retire at 55?", "project_goal")]
    [InlineData("What if I invest ₹10,000 a month for 15 years at 12% a year?", "sip_calculator")]
    [InlineData("What is an expense ratio?", "lookup_knowledge")]
    public async Task Every_suggestion_button_is_answered_by_the_right_tool(string question, string tool)
    {
        Grounded(await AskAsync(question), tool);
    }

    [Fact]
    public async Task A_SIP_what_if_with_a_return_is_worked_out_by_the_calculator()
    {
        var reply = await AskAsync("What if I invest ₹10,000 a month for 15 years at 12%?");

        Grounded(reply, "sip_calculator");
        var expected = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 10_000, Years = 15, AnnualReturnPercent = 12 });
        Assert.Contains(Inr.Compact(expected.FinalValue), reply.Text);
        Assert.Contains(Inr.Compact(expected.TotalInvested), reply.Text);
    }

    [Fact]
    public async Task A_SIP_what_if_without_a_return_uses_the_simulation_range()
    {
        var reply = await AskAsync("If I put 5k a month for 10 years, what could I end up with?");

        Grounded(reply, "simulate_sip");
        Assert.Contains("\"monthly_sip\":5000", reply.ToolCalls.Single(c => c.Name == "simulate_sip").Input.Replace(" ", ""));
    }

    [Fact]
    public async Task A_what_is_question_is_answered_from_the_approved_knowledge_base()
    {
        var reply = await AskAsync("What is NAV?");

        Grounded(reply, "lookup_knowledge");
        Assert.Contains(KnowledgeBase.Search("NAV")[0].Title, reply.Text);
    }

    [Fact]
    public async Task A_transactions_question_lists_the_latest_transactions()
    {
        var (world, userId, clientId) = await PriyaAsync();
        var latest = (await world.S.Investments.GetTransactionsAsync(new TransactionFilter(clientId, Take: 1)))[0];

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, "Show my recent transactions", []);

        Grounded(reply, "get_transactions");
        Assert.Contains(latest.SchemeName, reply.Text);
    }

    [Fact]
    public async Task A_portfolio_question_quotes_the_value_and_gain_from_the_portfolio_tool()
    {
        var (world, userId, clientId) = await PriyaAsync();
        var portfolio = (await world.Portfolio.GetPortfolioAsync(clientId))!;

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, "How much is my portfolio worth and how much have I gained?", []);

        Grounded(reply, "get_portfolio");
        Assert.Contains(Inr.Compact(portfolio.CurrentValue), reply.Text);
        Assert.Contains(Inr.Compact(portfolio.Gain), reply.Text);
    }

    [Fact]
    public async Task An_allocation_question_gives_the_split_by_asset_class()
    {
        var (world, userId, clientId) = await PriyaAsync();
        var portfolio = (await world.Portfolio.GetPortfolioAsync(clientId))!;

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, "How is my money split between equity and debt?", []);

        Grounded(reply, "get_portfolio");
        foreach (var slice in portfolio.Allocation) Assert.Contains($"{slice.AssetClass} {slice.Percent:0.##}%", reply.Text);
    }

    [Fact]
    public async Task An_onboarding_question_gives_the_status_and_the_next_action()
    {
        // The copilot answers only for an investment-ready client (the AI pipeline's authorization hook), so the status
        // here is Investment ready; a client still onboarding is refused (AiPipelineTests).
        var world = new TestWorld();
        var (userId, clientId) = await world.InvestmentReadyAsync();

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, "Is anything pending on my onboarding?", []);

        Grounded(reply, "get_onboarding_status");
        Assert.Contains(OnboardingStatuses.Label(OnboardingStatuses.InvestmentReady), reply.Text);
    }

    [Fact]
    public async Task A_goal_question_gives_each_goals_chance_from_the_projection()
    {
        var reply = await AskAsync("Am I on track for my goals?");

        Grounded(reply, "project_goal");
        Assert.Contains("Retire at 55", reply.Text);
        Assert.Contains("%", reply.Text);
    }

    [Fact]
    public async Task A_question_about_one_goal_answers_only_that_goal()
    {
        var reply = await AskAsync("Am I on track for retirement?");

        Grounded(reply, "project_goal");
        Assert.Contains("Retire at 55", reply.Text);
        Assert.DoesNotContain("engineering", reply.Text);
    }

    [Theory]
    [InlineData("What do you suggest I invest in?")]
    [InlineData("Should I rebalance my portfolio?")]
    [InlineData("Which stocks would you recommend for me?")]
    public async Task A_what_should_I_do_question_is_answered_from_the_rule_based_suggestions(string question)
    {
        var reply = await AskAsync(question);

        Grounded(reply, "get_suggestions");
        Assert.Contains("not investment advice", reply.Text);
        Assert.Contains("Balanced", reply.Text);   // Priya's profile drives the picks
    }

    [Fact]
    public async Task A_crash_question_runs_the_stress_test()
    {
        var reply = await AskAsync("What happens to my money if the market crashes?");

        Grounded(reply, "stress_test");
        Assert.Contains("EquityCrash", reply.ToolCalls.Single(c => c.Name == "stress_test").Input);
    }

    [Fact]
    public async Task The_admin_summary_also_summarises_the_clients_investments()
    {
        var (world, _, clientId) = await PriyaAsync();
        var portfolio = (await world.Portfolio.GetPortfolioAsync(clientId))!;

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).SummariseClientAsync(clientId, world.AdminId);

        Assert.Contains("Investment ready", reply.Text);
        Assert.Contains(Inr.Compact(portfolio.CurrentValue), reply.Text);
        Assert.Contains($"{portfolio.Holdings.Count} schemes", reply.Text);
        Assert.Contains("active SIP", reply.Text);
        Assert.Empty(GroundingCheck.FindUnsupportedFigures(reply.Text, [JsonSerializer.Serialize(portfolio)]));
    }

    [Fact]
    public async Task The_admin_summary_of_a_client_still_onboarding_has_no_investment_lines()
    {
        var world = new TestWorld();
        var (_, clientId) = await world.SubmittedAsync();

        var reply = await world.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).SummariseClientAsync(clientId, world.AdminId);

        Assert.DoesNotContain("Portfolio:", reply.Text);
    }

    [Fact]
    public async Task A_question_it_cannot_place_gets_the_portfolio_notes_and_what_it_can_answer()
    {
        var reply = await AskAsync("Tell me a joke");

        Assert.Equal("rules", reply.Source);
        Assert.Contains("Mock mode", reply.Text);
        Assert.Contains("SIP", reply.Text);   // a hint of the questions it can answer
    }
}

/// <summary>
/// compare_funds resolves the names a client (or a model) uses to the catalogue's schemes, deterministically. The
/// 14 Oct 2026 evaluation of the fine-tuned 3B failed C04 and C06 because "Gold fund of fund" and "ELSS fund" matched
/// nothing: the tool only accepted a scheme code or an exact piece of the scheme name.
/// </summary>
public class FundNameMatchingTests
{
    private static async Task<AdvisorToolbox> CatalogueAsync()
    {
        var store = AIWealthSimulator.Data.DemoSeeder.CreateSeeded(new Microsoft.AspNetCore.Identity.PasswordHasher<User>(), TestWorld.Today);
        return new AdvisorToolbox(new PortfolioViewModel(), await store.GetSchemesAsync(), new SimulationService(), 2026);
    }

    private static async Task<(bool IsError, string[] Codes, string Output)> CompareAsync(params string[] names)
    {
        var call = (await CatalogueAsync()).Execute("compare_funds", JsonSerializer.Serialize(new { funds = names }));
        using var doc = JsonDocument.Parse(call.Output);
        if (call.IsError) return (true, [], doc.RootElement.TryGetProperty("error", out var e) ? e.GetString()! : call.Output);
        return (false, [.. doc.RootElement.GetProperty("funds").EnumerateArray().Select(f => f.GetProperty("scheme_code").GetString()!)], call.Output);
    }

    // The seven comparison cases of the evaluation (C05 asks for past returns, not a comparison), in the words the
    // questions use; C04 and C06 also as the fine-tuned model sent them.
    [Theory]
    [InlineData("C01", "Flexi Cap fund|Bluechip Index fund", "AIW-EQ-FC01|AIW-EQ-LC01")]
    [InlineData("C02", "Corporate Bond fund|Gilt fund", "AIW-DT-CB01|AIW-DT-GL01")]
    [InlineData("C03", "Small Cap fund|Liquid fund", "AIW-EQ-SC01|AIW-LQ-0001")]
    [InlineData("C04", "Gold fund of fund|Liquid fund", "AIW-GD-FOF1|AIW-LQ-0001")]
    [InlineData("C06", "ELSS fund|Flexi Cap fund", "AIW-EQ-ELSS|AIW-EQ-FC01")]
    [InlineData("C07", "Small Cap fund|Midcap 150 fund", "AIW-EQ-SC01|AIW-EQ-MC01")]
    [InlineData("C08", "Balanced Advantage|Corporate Bond|Liquid", "AIW-HY-BA01|AIW-DT-CB01|AIW-LQ-0001")]
    public async Task Every_comparison_case_resolves_to_the_right_schemes(string caseId, string names, string codes)
    {
        var (isError, found, output) = await CompareAsync(names.Split('|'));

        Assert.False(isError, $"{caseId}: {output}");
        Assert.Equal(codes.Split('|'), found);
    }

    [Theory]
    [InlineData("Gold FoF", "AIW-GD-FOF1")]               // the category's abbreviation
    [InlineData("Tax Saver", "AIW-EQ-ELSS")]
    [InlineData("midcap", "AIW-EQ-MC01")]                 // one word for the name's "Midcap"
    [InlineData("mid cap fund", "AIW-EQ-MC01")]           // two words for it
    [InlineData("the gilt fund", "AIW-DT-GL01")]
    [InlineData("AIW-DT-SD01", "AIW-DT-SD01")]            // a scheme code still works
    [InlineData("Short Duration Fund - Direct Growth", "AIW-DT-SD01")]
    public async Task Common_aliases_and_exact_names_resolve(string name, string code)
    {
        var (isError, found, output) = await CompareAsync(name, "Liquid fund");

        Assert.False(isError, output);
        Assert.Equal(code, found[0]);
    }

    [Fact]
    public async Task An_ambiguous_name_is_refused_with_the_candidates_not_guessed()
    {
        var (isError, _, output) = await CompareAsync("Index fund", "Liquid fund");

        Assert.True(isError);
        Assert.Contains("Bluechip Index Fund", output);
        Assert.Contains("Midcap 150 Index Fund", output);
    }

    [Fact]
    public async Task An_unknown_name_is_refused_with_the_catalogue()
    {
        var (isError, _, output) = await CompareAsync("Crypto fund", "Liquid fund");

        Assert.True(isError);
        Assert.Contains("No fund matches 'Crypto fund'", output);
        Assert.Contains("Gilt Fund", output);
    }
}
