using System.Net;
using System.Text;
using System.Text.Json;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Tests;

/// <summary>A chat model that replays scripted replies and records what it was sent.</summary>
public sealed class ScriptedChatModel : IChatModel
{
    public Queue<ChatModelReply> Replies { get; } = new();
    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];
    public bool Available { get; set; } = true;
    public Exception? Throws { get; set; }
    public ChatModelReply? Repeat { get; set; }
    public string ModelName => "aiwealth-advisor:3b";
    /// <summary>Other models this fake Ollama has installed (the main model always is, when <see cref="Available"/>).</summary>
    public HashSet<string> Installed { get; } = [];

    public Task<bool> IsModelAvailableAsync(string model, CancellationToken ct = default) =>
        Task.FromResult(Available && (model == ModelName || Installed.Contains(model)));

    public Task<bool> IsAvailableAsync(CancellationToken ct = default) => Task.FromResult(Available);

    public Task<ChatModelReply> ChatAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AdvisorToolDefinition> tools, CancellationToken ct = default)
    {
        Requests.Add(messages.ToList());
        if (Throws is not null) throw Throws;
        return Task.FromResult(Replies.Count > 0 ? Replies.Dequeue() : Repeat ?? new ChatModelReply("", [], false));
    }

    public static ChatModelReply Text(string text) => new(text, [], false);
    public static ChatModelReply Call(string name, string args) => new("", [new ModelToolCall(name, args)], false);
}

/// <summary>HTTP handler that records requests and answers from a callback.</summary>
public sealed class FakeHttp(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Sent.Add((request, body));
        return respond(request, body);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public class OllamaChatModelTests
{
    private static readonly AdvisorToolDefinition StressTool = new("stress_test", "Shock the holdings.",
        """{"type":"object","properties":{"scenario":{"type":"string"}},"required":["scenario"]}""");

    private static (OllamaChatModel Model, FakeHttp Http) Create(Func<HttpRequestMessage, string, HttpResponseMessage> respond)
    {
        var http = new FakeHttp(respond);
        var options = Options.Create(new LocalAiOptions { Model = "aiwealth-advisor:3b", Temperature = 0.2, ContextTokens = 8192, KeepAlive = "30m" });
        return (new OllamaChatModel(new HttpClient(http) { BaseAddress = new Uri("http://127.0.0.1:11535/") }, options), http);
    }

    private const string TextReply = """{"model":"aiwealth-advisor:3b","message":{"role":"assistant","content":"Hello"},"done":true,"done_reason":"stop"}""";

    [Fact]
    public async Task Requests_go_to_the_private_instance_with_model_options_and_tools()
    {
        var (model, http) = Create((_, _) => FakeHttp.Json(TextReply));

        await model.ChatAsync([new ChatMessage("system", "rules"), new ChatMessage("user", "hi")], [StressTool]);

        var (request, body) = http.Sent.Single();
        Assert.Equal("http://127.0.0.1:11535/api/chat", request.RequestUri!.ToString());
        var json = JsonDocument.Parse(body).RootElement;
        Assert.Equal("aiwealth-advisor:3b", json.GetProperty("model").GetString());
        Assert.False(json.GetProperty("stream").GetBoolean());
        Assert.Equal("30m", json.GetProperty("keep_alive").GetString());
        Assert.Equal(0.2, json.GetProperty("options").GetProperty("temperature").GetDouble());
        Assert.Equal(8192, json.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Equal("system", json.GetProperty("messages")[0].GetProperty("role").GetString());
        var fn = json.GetProperty("tools")[0];
        Assert.Equal("function", fn.GetProperty("type").GetString());
        Assert.Equal("stress_test", fn.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("object", fn.GetProperty("function").GetProperty("parameters").GetProperty("type").GetString());
    }

    [Fact]
    public async Task Earlier_tool_calls_and_results_are_sent_back_in_Ollama_format()
    {
        var (model, http) = Create((_, _) => FakeHttp.Json(TextReply));

        await model.ChatAsync(
        [
            new ChatMessage("user", "crash?"),
            new ChatMessage("assistant", "", [new ModelToolCall("stress_test", """{"scenario":"EquityCrash"}""")]),
            new ChatMessage("tool", """{"impact":-1000}""", ToolName: "stress_test"),
        ], [StressTool]);

        var messages = JsonDocument.Parse(http.Sent.Single().Body).RootElement.GetProperty("messages");
        var call = messages[1].GetProperty("tool_calls")[0].GetProperty("function");
        Assert.Equal("stress_test", call.GetProperty("name").GetString());
        Assert.Equal("EquityCrash", call.GetProperty("arguments").GetProperty("scenario").GetString());
        Assert.Equal("tool", messages[2].GetProperty("role").GetString());
        Assert.Equal("stress_test", messages[2].GetProperty("tool_name").GetString());
    }

    [Fact]
    public async Task Native_tool_calls_are_parsed_with_their_arguments()
    {
        var (model, _) = Create((_, _) => FakeHttp.Json("""
            {"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"stress_test","arguments":{"scenario":"RateShock"}}}]},"done":true,"done_reason":"stop"}
            """));

        var reply = await model.ChatAsync([new ChatMessage("user", "x")], [StressTool]);

        var call = reply.ToolCalls.Single();
        Assert.Equal("stress_test", call.Name);
        Assert.Equal("RateShock", JsonDocument.Parse(call.ArgumentsJson).RootElement.GetProperty("scenario").GetString());
    }

    [Theory]
    [InlineData("<tool_call>\n{\"name\": \"stress_test\", \"arguments\": {\"scenario\": \"RupeeFall\"}}\n</tool_call>")]
    [InlineData("{\"name\": \"stress_test\", \"arguments\": {\"scenario\": \"RupeeFall\"}}")]
    [InlineData("```json\n{\"name\": \"stress_test\", \"parameters\": {\"scenario\": \"RupeeFall\"}}\n```")]
    public async Task Tool_calls_written_as_text_by_small_models_are_recovered(string content)
    {
        var (model, _) = Create((_, _) => FakeHttp.Json(JsonSerializer.Serialize(new { message = new { role = "assistant", content }, done = true })));

        var reply = await model.ChatAsync([new ChatMessage("user", "x")], [StressTool]);

        Assert.Equal("stress_test", reply.ToolCalls.Single().Name);
        Assert.Contains("RupeeFall", reply.ToolCalls.Single().ArgumentsJson);
        Assert.Equal("", reply.Content);
    }

    [Fact]
    public async Task Text_that_merely_mentions_JSON_is_left_as_an_answer()
    {
        var (model, _) = Create((_, _) => FakeHttp.Json(JsonSerializer.Serialize(new { message = new { role = "assistant", content = "{\"name\": \"unknown_tool\", \"arguments\": {}}" }, done = true })));

        var reply = await model.ChatAsync([new ChatMessage("user", "x")], [StressTool]);

        Assert.Empty(reply.ToolCalls);
    }

    [Fact]
    public async Task A_reply_cut_off_by_the_length_limit_is_marked_truncated()
    {
        var (model, _) = Create((_, _) => FakeHttp.Json("""{"message":{"role":"assistant","content":"Your portf"},"done":true,"done_reason":"length"}"""));

        Assert.True((await model.ChatAsync([new ChatMessage("user", "x")], [])).Truncated);
    }

    [Fact]
    public async Task A_missing_model_is_reported_as_unavailable()
    {
        var (model, _) = Create((_, _) => FakeHttp.Json("""{"error":"model 'aiwealth-advisor:3b' not found"}""", HttpStatusCode.NotFound));

        var ex = await Assert.ThrowsAsync<LocalModelUnavailableException>(() => model.ChatAsync([new ChatMessage("user", "x")], []));

        Assert.Contains("not found", ex.Message);
    }

    [Fact]
    public async Task A_connection_failure_is_reported_as_unavailable()
    {
        var (model, _) = Create((_, _) => throw new HttpRequestException("refused"));

        await Assert.ThrowsAsync<LocalModelUnavailableException>(() => model.ChatAsync([new ChatMessage("user", "x")], []));
    }

    [Theory]
    [InlineData("""{"models":[{"name":"aiwealth-advisor:3b"},{"name":"qwen2.5:3b"}]}""", true)]
    [InlineData("""{"models":[{"name":"qwen2.5:3b"}]}""", false)]
    public async Task Availability_means_the_server_answers_and_has_the_model(string tags, bool expected)
    {
        var (model, http) = Create((_, _) => FakeHttp.Json(tags));

        Assert.Equal(expected, await model.IsAvailableAsync());
        Assert.EndsWith("/api/tags", http.Sent.Single().Request.RequestUri!.ToString());
    }

    [Fact]
    public async Task Availability_is_false_when_the_server_is_down()
    {
        var (model, _) = Create((_, _) => throw new HttpRequestException("refused"));

        Assert.False(await model.IsAvailableAsync());
    }
}

public class LocalAIServiceTests
{
    private readonly TestWorld _world = new();
    private readonly ScriptedChatModel _model = new();
    private readonly (int UserId, int ClientId) _client;

    public LocalAIServiceTests()
    {
        // A flat NAV of 100 and ₹3 lakh bought: the portfolio is worth exactly ₹3.00 L.
        var scheme = _world.AddScheme("AIW-TEST-EQ", nav: 100);
        _client = _world.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive).GetAwaiter().GetResult();
        _world.Db.ExecuteTradeAsync(new TradeRequest(_client.ClientId, scheme, TransactionTypes.Purchase, 300_000, new DateTime(2026, 9, 1))).GetAwaiter().GetResult();
        _world.Db.SaveGoalAsync(new Goal { ClientId = _client.ClientId, Name = "Retire at 55", TargetAmountToday = 20_000_000, TargetYear = 2046, InflationPercent = 6, MonthlySip = 20_000, StepUpPercent = 5, EarmarkPercent = 100 }).GetAwaiter().GetResult();
    }

    private AIService Sut(int maxRounds = 5) => _world.Ai(_model, new LocalAiOptions { MaxToolRounds = maxRounds });

    [Fact]
    public async Task The_conversation_starts_with_the_system_prompt_and_ends_with_the_question()
    {
        _model.Replies.Enqueue(ScriptedChatModel.Text("Hello Priya."));

        await Sut().AskAsync(_client.ClientId, _client.UserId, "Hi", [new ChatTurn("user", "earlier"), new ChatTurn("assistant", "reply")]);

        var sent = _model.Requests.Single();
        Assert.Equal("system", sent[0].Role);
        Assert.Contains("Priya Sharma", sent[0].Content);
        Assert.Equal(["user", "assistant", "user"], sent.Skip(1).Select(m => m.Role));
        Assert.Equal("Hi", sent[^1].Content);
    }

    [Fact]
    public async Task Tool_calls_are_executed_and_their_results_sent_back_before_the_answer()
    {
        _model.Replies.Enqueue(ScriptedChatModel.Call("get_portfolio", "{}"));
        _model.Replies.Enqueue(ScriptedChatModel.Text("Your portfolio is worth ₹3.00 L."));

        var reply = await Sut().AskAsync(_client.ClientId, _client.UserId, "What is my portfolio worth?", []);

        Assert.Equal("local", reply.Source);
        Assert.Equal("aiwealth-advisor:3b", reply.Model);
        Assert.Equal("get_portfolio", reply.ToolCalls.Single().Name);
        var second = _model.Requests[1];
        Assert.Equal("get_portfolio", second[^2].ToolCalls!.Single().Name);
        Assert.Equal("tool", second[^1].Role);
        Assert.Equal("get_portfolio", second[^1].ToolName);
        Assert.Contains("current_value", second[^1].Content);
        Assert.Empty(reply.UnverifiedFigures!);
    }

    [Fact]
    public async Task Figures_no_tool_produced_are_flagged()
    {
        _model.Replies.Enqueue(ScriptedChatModel.Call("get_portfolio", "{}"));
        _model.Replies.Enqueue(ScriptedChatModel.Text("You will have ₹9.99 Cr by 2046."));

        var reply = await Sut().AskAsync(_client.ClientId, _client.UserId, "How much will I have?", []);

        Assert.Equal(["₹9.99 Cr"], reply.UnverifiedFigures);
    }

    [Fact]
    public async Task A_cut_off_reply_never_runs_its_tools()
    {
        _model.Replies.Enqueue(new ChatModelReply("Let me che", [new ModelToolCall("get_portfolio", "{}")], Truncated: true));

        var reply = await Sut().AskAsync(_client.ClientId, _client.UserId, "How is my portfolio doing?", []);

        Assert.Empty(reply.ToolCalls);
        Assert.Contains("cut short", reply.Text);
    }

    [Fact]
    public async Task The_loop_stops_after_the_maximum_number_of_tool_rounds()
    {
        _model.Repeat = ScriptedChatModel.Call("get_portfolio", "{}");

        var reply = await Sut(maxRounds: 2).AskAsync(_client.ClientId, _client.UserId, "How is my portfolio doing?", []);

        Assert.Equal(2, _model.Requests.Count);
        Assert.Contains("maximum number of calculations", reply.Text);
    }

    [Fact]
    public async Task An_empty_answer_is_replaced_by_the_rules_answer()
    {
        _model.Replies.Enqueue(ScriptedChatModel.Text("   "));

        var reply = await Sut().AskAsync(_client.ClientId, _client.UserId, "How is my portfolio doing?", []);

        Assert.Equal("rules", reply.Source);
        Assert.False(string.IsNullOrWhiteSpace(reply.Text));
    }

    [Fact]
    public async Task When_the_model_is_down_the_rules_engine_answers()
    {
        _model.Throws = new LocalModelUnavailableException("connection refused");

        // A question the rules can't place, so the answer is the general notes (which list the goals).
        var reply = await Sut().AskAsync(_client.ClientId, _client.UserId, "Any thoughts?", []);

        Assert.Equal("rules", reply.Source);
        Assert.Contains("AIWealth Advisor isn't running", reply.Text);
        Assert.Contains("Retire at 55", reply.Text);
    }

    [Fact]
    public async Task Portfolio_review_also_runs_through_the_local_model()
    {
        _model.Replies.Enqueue(ScriptedChatModel.Text("- Your equity share is high."));

        var reply = await Sut().GetInsightsAsync(_client.ClientId, _client.UserId);

        Assert.Equal("local", reply.Source);
        Assert.Contains("observations", _model.Requests.Single()[^1].Content);
    }

    [Fact]
    public async Task Availability_comes_from_the_model_when_enabled()
    {
        _model.Available = false;

        Assert.True(Sut().IsConfigured);
        Assert.False(await Sut().IsAvailableAsync());
    }
}

public class GroundingCheckTests
{
    private const string Tools = """{"current_value":508227.35,"probability_percent":57.9,"target_inflated":25400000,"monthly_sip_used":25000}""";

    [Theory]
    [InlineData("Your portfolio is worth ₹5.08 L.")]
    [InlineData("Your portfolio is worth ₹5,08,227.")]
    [InlineData("There is a 58% chance of reaching it.")]
    [InlineData("You need ₹2.54 Cr by then.")]
    [InlineData("You need 2.54 crore by then.")]
    [InlineData("Keep investing ₹25,000 a month.")]
    public void Figures_that_match_a_tool_result_pass(string answer)
    {
        Assert.Empty(GroundingCheck.FindUnsupportedFigures(answer, [Tools]));
    }

    [Theory]
    [InlineData("You will earn ₹7.2 L.", "₹7.2 L")]
    [InlineData("Expect 12% a year.", "12%")]
    [InlineData("That is ₹4,00,000 more.", "₹4,00,000")]
    public void Figures_that_match_nothing_are_reported(string answer, string expected)
    {
        Assert.Equal([expected], GroundingCheck.FindUnsupportedFigures(answer, [Tools]));
    }

    [Fact]
    public void Years_and_plain_counts_are_not_checked()
    {
        Assert.Empty(GroundingCheck.FindUnsupportedFigures("By 2044, in 18 years, across 5 funds.", [Tools]));
    }

    [Theory]
    [InlineData("Your portfolio is worth ₹5.08 L.", 508227.35, true)]
    [InlineData("It's about ₹5,08,227 today.", 508227.35, true)]
    [InlineData("A 57.9% chance.", 57.9, true)]
    [InlineData("A 58% chance.", 57.9, true)]
    [InlineData("A 64% chance.", 57.9, false)]
    [InlineData("You need 2.54 crore.", 25400000, true)]
    [InlineData("No figures here.", 100, false)]
    public void Mentions_recognises_a_value_in_any_common_format(string answer, double value, bool expected)
    {
        Assert.Equal(expected, GroundingCheck.Mentions(answer, (decimal)value));
    }

    [Theory]
    [InlineData("The crash would cut your portfolio by ₹1.93 L.")]
    [InlineData("Equity would fall 38%.")]
    public void A_loss_written_without_its_minus_sign_matches_the_negative_tool_value(string answer)
    {
        Assert.Empty(GroundingCheck.FindUnsupportedFigures(answer, ["""{"impact":-193126.4,"shock_percent":-38}"""]));
    }

    [Fact]
    public void Figures_from_the_question_count_as_supported()
    {
        Assert.Empty(GroundingCheck.FindUnsupportedFigures("Investing ₹5,000 a month is a good start.", [Tools], "What if I invest ₹5,000 monthly?"));
    }
}

public class KnowledgeBaseTests
{
    [Theory]
    [InlineData("what is the riskometer", "riskometer")]
    [InlineData("ELSS lock in period", "elss")]
    [InlineData("how is long term capital gains taxed", "capital-gains")]
    [InlineData("expense ratio direct plan", "expense-ratio")]
    public void Search_finds_the_right_article(string query, string expectedId)
    {
        Assert.Equal(expectedId, KnowledgeBase.Search(query)[0].Id);
    }

    [Fact]
    public void Search_returns_nothing_for_unrelated_words()
    {
        Assert.Empty(KnowledgeBase.Search("zzqx blorp"));
    }

    [Fact]
    public void Every_article_is_complete_and_uniquely_identified()
    {
        Assert.True(KnowledgeBase.Articles.Count >= 15);
        Assert.Equal(KnowledgeBase.Articles.Count, KnowledgeBase.Articles.Select(a => a.Id).Distinct().Count());
        Assert.All(KnowledgeBase.Articles, a => Assert.True(a.Title.Length > 0 && a.Body.Length > 80 && a.Keywords.Length > 0));
    }
}

public class NewAdvisorToolTests
{
    private readonly SimulationService _simulation = new();

    private static PortfolioViewModel Portfolio() => new()
    {
        ClientName = "Priya Sharma", RiskProfile = RiskProfiles.Balanced, OnboardingStatus = OnboardingStatuses.InvestmentReady,
        Holdings =
        [
            new() { SchemeId = 1, SchemeName = "Flexi Cap Fund", Category = "Flexi Cap", AssetClass = "Equity", Units = 3_000, Nav = 100, InvestedAmount = 250_000, RiskLevel = "Very High" },
            new() { SchemeId = 2, SchemeName = "Corporate Bond Fund", Category = "Corporate Bond", AssetClass = "Debt", Units = 2_000, Nav = 100, InvestedAmount = 190_000, RiskLevel = "Moderate" },
        ],
        Allocation = [new("Equity", 300_000, 60), new("Debt", 200_000, 40)],
    };

    private static readonly MutualFundScheme[] Funds =
    [
        new() { SchemeId = 1, SchemeCode = "AIW-EQ-FC01", SchemeName = "Flexi Cap Fund - Direct Growth", Category = "Flexi Cap", AssetClass = "Equity", RiskLevel = "Very High", ExpenseRatio = 0.65m, Nav = 100, MinInvestment = 500, IsActive = true },
        new() { SchemeId = 2, SchemeCode = "AIW-DT-CB01", SchemeName = "Corporate Bond Fund - Direct Growth", Category = "Corporate Bond", AssetClass = "Debt", RiskLevel = "Moderate", ExpenseRatio = 0.35m, Nav = 100, MinInvestment = 500, IsActive = true },
        new() { SchemeId = 3, SchemeCode = "AIW-LQ-0001", SchemeName = "Liquid Fund - Direct Growth", Category = "Liquid", AssetClass = "Liquid", RiskLevel = "Low to Moderate", ExpenseRatio = 0.15m, Nav = 4000, MinInvestment = 500, IsActive = true },
    ];

    private AdvisorToolbox Sut() => new(Portfolio(), Funds, _simulation, 2026);
    private static JsonElement Out(ToolCallRecord r) => JsonDocument.Parse(r.Output).RootElement;

    [Fact]
    public void get_portfolio_adds_readable_amounts_and_each_schemes_share_of_the_gain()
    {
        var json = Out(Sut().Execute("get_portfolio", "{}"));

        Assert.Equal("₹5.00 L", json.GetProperty("current_value_text").GetString());
        var flexi = json.GetProperty("holdings")[0];
        Assert.Equal(83.3m, flexi.GetProperty("share_of_total_gain_percent").GetDecimal()); // 50,000 of the 60,000 total gain
        Assert.Equal(20m, flexi.GetProperty("return_percent").GetDecimal());
    }

    [Fact]
    public void simulate_sip_matches_the_simulator_for_the_same_plan()
    {
        var a = _simulation.AssumptionsFor(Portfolio().Allocation);
        var expected = _simulation.ProjectGoal(new GoalSimulationInput(0, 5_000, 0, 5, a.ExpectedReturnPercent, a.VolatilityPercent, 1, 0));

        var json = Out(Sut().Execute("simulate_sip", """{"monthly_sip": 5000, "years": 5}"""));

        Assert.Equal(300_000m, json.GetProperty("total_invested").GetDecimal());
        Assert.Equal(expected.P50, json.GetProperty("median_value").GetDecimal());
        Assert.Equal(expected.P10, json.GetProperty("p10_value").GetDecimal());
    }

    [Fact]
    public void simulate_sip_says_what_its_range_covers()
    {
        var json = Out(Sut().Execute("simulate_sip", """{"monthly_sip": 5000, "years": 5}"""));

        Assert.Equal(80, json.GetProperty("range_coverage_percent").GetInt32());
        Assert.Contains("8 in 10", json.GetProperty("range_meaning").GetString());
    }

    [Fact]
    public void project_goal_states_the_confidence_target_and_the_money_set_aside()
    {
        var p = Portfolio();
        p.Goals = [new Goal { GoalId = 1, Name = "Retire", TargetAmountToday = 5_000_000, TargetYear = 2044, MonthlySip = 20_000, EarmarkPercent = 70 }];

        var json = Out(new AdvisorToolbox(p, Funds, _simulation, 2026).Execute("project_goal", """{"goal_id": 1}"""));

        Assert.Equal(80, json.GetProperty("target_confidence_percent").GetInt32());
        Assert.Equal(350_000m, json.GetProperty("corpus_set_aside_today").GetDecimal());
        Assert.False(json.TryGetProperty("corpus_today", out _));
    }

    [Theory]
    [InlineData("""{"monthly_sip": 5000, "years": 0}""")]
    [InlineData("""{"monthly_sip": 5000, "years": 41}""")]
    [InlineData("""{"years": 5}""")]
    [InlineData("""{"monthly_sip": -100, "years": 5}""")]
    public void simulate_sip_rejects_impossible_plans(string input)
    {
        Assert.True(Sut().Execute("simulate_sip", input).IsError);
    }

    [Fact]
    public void risk_metrics_reports_volatility_value_at_risk_and_concentration()
    {
        var a = _simulation.AssumptionsFor(Portfolio().Allocation);

        var json = Out(Sut().Execute("risk_metrics", "{}"));

        Assert.Equal(Math.Round(a.VolatilityPercent, 2), json.GetProperty("volatility_percent").GetDouble());
        var var95 = Math.Round(500_000m * (decimal)((1.645 * a.VolatilityPercent - a.ExpectedReturnPercent) / 100), 2);
        Assert.Equal(Math.Max(0, var95), json.GetProperty("one_year_value_at_risk").GetDecimal());
        Assert.Equal(95, json.GetProperty("value_at_risk_confidence_percent").GetInt32());
        Assert.Equal(60m, json.GetProperty("equity_percent").GetDecimal());
        Assert.Equal(60, json.GetProperty("equity_ceiling_percent").GetInt32());
        Assert.Equal("Flexi Cap Fund", json.GetProperty("largest_holding").GetString());
        Assert.Equal(60m, json.GetProperty("largest_holding_percent").GetDecimal());
        Assert.Contains("illustrative", json.GetProperty("data_limitations").GetString());
    }

    [Fact]
    public void compare_funds_lines_up_the_chosen_schemes()
    {
        var json = Out(Sut().Execute("compare_funds", """{"funds": ["flexi", "AIW-DT-CB01"]}"""));

        var funds = json.GetProperty("funds");
        Assert.Equal(2, funds.GetArrayLength());
        Assert.Equal(0.65m, funds[0].GetProperty("expense_ratio_percent").GetDecimal());
        Assert.False(funds[0].GetProperty("suitable_for_profile").GetBoolean());
        Assert.True(funds[1].GetProperty("suitable_for_profile").GetBoolean());
        Assert.Contains("synthetic NAV history", json.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData("""{"funds": ["flexi"]}""")]
    [InlineData("""{"funds": ["flexi", "moon fund"]}""")]
    public void compare_funds_needs_two_or_three_known_schemes(string input)
    {
        Assert.True(Sut().Execute("compare_funds", input).IsError);
    }

    [Fact]
    public void lookup_knowledge_returns_approved_explanations()
    {
        var json = Out(Sut().Execute("lookup_knowledge", """{"topic": "what is a riskometer"}"""));

        Assert.True(json.GetProperty("found").GetBoolean());
        Assert.Contains("Riskometer", json.GetProperty("articles")[0].GetProperty("title").GetString());
    }

    [Fact]
    public void lookup_knowledge_lists_topics_when_nothing_matches()
    {
        var json = Out(Sut().Execute("lookup_knowledge", """{"topic": "zzqx"}"""));

        Assert.False(json.GetProperty("found").GetBoolean());
        Assert.True(json.GetProperty("available_topics").GetArrayLength() >= 15);
    }
}
