using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace AIWealthSimulator.Tests;

/// <summary>Hosts the real app (routing, auth, antiforgery, Razor views) with the in-memory store instead of SQL Server.</summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    private readonly string _environment;
    private readonly bool _localOnly;
    public InMemoryDb Db { get; } = new();
    public int GoalId { get; private set; }
    public MutualFund DebtFund { get; private set; } = null!;
    public MutualFund SmallCapFund { get; private set; } = null!;

    public AppFactory(string environment = "Development", bool localOnly = false)
    {
        _environment = environment;
        _localOnly = localOnly;
        var hasher = new PasswordHasher<User>();
        Db.Users.Add(new User { UserId = 1000, Email = "admin@aiwealth.local", FullName = "Operations Admin", Role = Roles.Admin, PasswordHash = hasher.HashPassword(new User(), "Admin@123") });

        Db.RegisterClientAsync("demo@aiwealth.local", hasher.HashPassword(new User(), "Demo@1234"), "Priya Sharma", "9876543210").GetAwaiter().GetResult();
        var priya = Db.Clients.Last();
        priya.RiskProfile = RiskProfiles.Balanced;
        priya.RiskScore = 12;
        Db.Onboardings[priya.ClientId] = new Onboarding { ClientId = priya.ClientId, Status = OnboardingStatuses.Approved, CurrentStep = 6 };
        Db.Personal[priya.ClientId] = new ClientPersonalDetails { ClientId = priya.ClientId, FirstName = "Priya", LastName = "Sharma", DateOfBirth = new DateTime(1989, 3, 14), City = "Pune" };
        Db.Kyc[priya.ClientId] = new ClientKYC { ClientId = priya.ClientId, PAN = "AKPPS4821L", AadhaarLast4 = "4821", KycStatus = KycStatuses.Verified };
        Db.Banks.Add(new BankDetails { ClientId = priya.ClientId, BankName = "Demo Bank", IFSC = "DEMO0001234", AccountNumberLast4 = "6604" });
        Db.Nominees.Add(new Nominee { ClientId = priya.ClientId, FullName = "Meera Sharma", Relationship = "Mother", SharePercent = 100 });

        var flexi = Db.AddFund("Equity", "Very High", nav: 92.18m);
        flexi.SchemeName = "Flexi Cap Fund - Direct Growth";
        DebtFund = Db.AddFund("Debt", "Moderate", nav: 34.12m);
        DebtFund.SchemeName = "Corporate Bond Fund - Direct Growth";
        SmallCapFund = Db.AddFund("Equity", "Very High", nav: 161.20m, min: 1000);
        SmallCapFund.SchemeName = "Small Cap Fund - Direct Growth";
        Db.AddHolding(priya.ClientId, flexi, 1520.3m, 110_000);
        Db.AddHolding(priya.ClientId, DebtFund, 5200, 165_000);
        GoalId = Db.SaveGoalAsync(new Goal { ClientId = priya.ClientId, Name = "Retire at 55", TargetAmountToday = 25_000_000, TargetYear = 2044, InflationPercent = 6, MonthlySip = 25_000, StepUpPercent = 8, EarmarkPercent = 70 }).GetAwaiter().GetResult();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_environment);
        builder.UseSetting("Data:Mode", "Demo"); // never probe for SQL Server in tests
        if (_localOnly) builder.UseSetting("Hosting:LocalOnly", "true");
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IUserRepository>(Db);
            s.AddSingleton<IClientRepository>(Db);
            s.AddSingleton<IOnboardingRepository>(Db);
            s.AddSingleton<IInvestmentRepository>(Db);
            s.AddSingleton<IReportRepository>(Db);
            s.AddSingleton<TimeProvider>(FixedClock.Demo);
            // Never call a real model from tests: behave like AIWealth Advisor is stopped.
            s.AddSingleton<IChatModel>(new ScriptedChatModel { Available = false, Throws = new LocalModelUnavailableException("stopped") });
        });
    }

    public HttpClient Browser() => CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
}

public class WebAppTests : IDisposable
{
    private readonly AppFactory _app = new();

    public void Dispose()
    {
        _app.Dispose();
        GC.SuppressFinalize(this);
    }

    private static async Task<string> TokenFrom(HttpClient http, string url)
    {
        var html = await http.GetStringAsync(url);
        return Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
    }

    private static async Task<HttpResponseMessage> PostForm(HttpClient http, string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = await TokenFrom(http, pageUrl);
        return await http.PostAsync(postUrl, new FormUrlEncodedContent(fields));
    }

    private static Task<HttpResponseMessage> SignIn(HttpClient http, string email, string password) =>
        PostForm(http, "/Account/Login", "/Account/Login", new() { ["Email"] = email, ["Password"] = password });

    [Fact]
    public async Task The_home_page_is_public_and_sends_security_headers()
    {
        var response = await _app.Browser().GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("See whether your goals will make it", await response.Content.ReadAsStringAsync());
        Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Health_details_report_the_data_mode_and_the_local_AI()
    {
        var json = JsonDocument.Parse(await _app.Browser().GetStringAsync("/health/details")).RootElement;

        Assert.Equal("healthy", json.GetProperty("status").GetString());
        Assert.Equal("demo", json.GetProperty("dataMode").GetString());
        Assert.False(json.GetProperty("localAi").GetProperty("available").GetBoolean());
        Assert.Equal("aiwealth-advisor:3b", json.GetProperty("localAi").GetProperty("model").GetString());
    }

    [Fact]
    public async Task Pages_warn_when_changes_live_only_in_the_demo_data()
    {
        Assert.Contains("Demo data", await _app.Browser().GetStringAsync("/"));
    }

    [Fact]
    public async Task Local_only_hosting_lets_sign_in_work_over_plain_http_in_production()
    {
        using var local = new AppFactory("Production", localOnly: true);
        using var strict = new AppFactory("Production");
        HttpClient Http(AppFactory f) => f.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("http://localhost"), AllowAutoRedirect = false });

        var localHttp = Http(local);
        await SignIn(localHttp, "demo@aiwealth.local", "Demo@1234");
        var strictHttp = Http(strict);
        await SignIn(strictHttp, "demo@aiwealth.local", "Demo@1234");

        Assert.Equal(HttpStatusCode.OK, (await localHttp.GetAsync("/Client/Dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await strictHttp.GetAsync("/Client/Dashboard")).StatusCode); // Secure cookie isn't sent over http
    }

    [Fact]
    public async Task The_adviser_dashboard_demo_may_reach_only_the_private_local_AI()
    {
        var http = _app.Browser();

        var demo = await http.GetAsync("/demo/arthya.html");
        var home = await http.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, demo.StatusCode);
        var csp = demo.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("connect-src 'self' http://127.0.0.1:11535", csp);
        Assert.Contains("fonts.gstatic.com", csp);
        Assert.DoesNotContain("'unsafe-inline'", home.Headers.GetValues("Content-Security-Policy").Single().Split(';').Single(p => p.Trim().StartsWith("script-src")));
        Assert.Contains("AIWealth Advisor", await demo.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Signed_out_visitors_are_sent_to_sign_in()
    {
        var response = await _app.Browser().GetAsync("/Client/Dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task The_demo_client_signs_in_and_sees_holdings_and_goal_odds()
    {
        var http = _app.Browser();

        var login = await SignIn(http, "demo@aiwealth.local", "Demo@1234");
        var dashboard = await http.GetStringAsync("/Client/Dashboard");

        Assert.Equal("/Client/Dashboard", login.Headers.Location!.ToString());
        Assert.Contains("Hello, Priya", dashboard);
        Assert.Contains("Flexi Cap Fund", dashboard);
        Assert.Contains("Retire at 55", dashboard);
        Assert.Contains("chance by 2044", dashboard);
        Assert.Contains("Rules mode", dashboard);
    }

    [Fact]
    public async Task A_wrong_password_gets_the_generic_message()
    {
        var response = await SignIn(_app.Browser(), "demo@aiwealth.local", "wrong");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Email or password is incorrect.", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Forms_posted_without_an_antiforgery_token_are_rejected()
    {
        var response = await _app.Browser().PostAsync("/Account/Login",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["Email"] = "demo@aiwealth.local", ["Password"] = "Demo@1234" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_goal_planner_draws_the_fan_chart_and_applies_what_ifs()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");

        var baseline = await http.GetStringAsync($"/Investment/Planner/{_app.GoalId}");
        var withExtra = await http.GetStringAsync($"/Investment/Planner/{_app.GoalId}?extraSip=50000&haircut=1");

        Assert.Contains("<svg class=\"fan\"", baseline);
        Assert.Contains("Chance of reaching the goal", baseline);
        Assert.Contains("value=\"50000\"", withExtra);
        Assert.NotEqual(Regex.Match(baseline, "big-prob mt-1\">(\\d+)%").Groups[1].Value, Regex.Match(withExtra, "big-prob mt-1\">(\\d+)%").Groups[1].Value);
    }

    [Fact]
    public async Task The_stress_test_page_shows_every_scenario()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");

        var html = await http.GetStringAsync("/Investment/StressTest");

        Assert.All(SimulationService.Scenarios, s => Assert.Contains(s.Description, html));
    }

    [Fact]
    public async Task The_AI_endpoint_answers_from_rules_when_the_local_AI_is_down()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");
        var token = await TokenFrom(http, "/Client/Dashboard");

        var request = new HttpRequestMessage(HttpMethod.Post, "/AI/Ask") { Content = JsonContent.Create(new { question = "Am I on track?", history = Array.Empty<object>() }) };
        request.Headers.Add("RequestVerificationToken", token);
        var response = await http.SendAsync(request);
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("rules", json.GetProperty("source").GetString());
        Assert.Contains("Retire at 55", json.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Clients_are_kept_out_of_the_back_office()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");

        var response = await http.GetAsync("/Admin");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/AccessDenied", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Operations_can_search_clients_and_read_reports()
    {
        var http = _app.Browser();
        await SignIn(http, "admin@aiwealth.local", "Admin@123");

        var search = await http.GetStringAsync("/Admin?SearchText=Priya");
        var reports = await http.GetStringAsync("/Reports");

        Assert.Contains("Priya Sharma", search);
        Assert.Contains("Assets under management", reports);
    }

    [Fact]
    public async Task A_riskier_fund_needs_confirmation_before_purchase()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");
        var page = $"/Investment/Transact?fundId={_app.SmallCapFund.FundId}&type=Purchase";

        var response = await PostForm(http, page, "/Investment/Transact",
            new() { ["FundId"] = _app.SmallCapFund.FundId.ToString(), ["TransactionType"] = "Purchase", ["Amount"] = "5000" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("riskier than your Balanced profile", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(_app.Db.Transactions, t => t.FundId == _app.SmallCapFund.FundId);
    }

    private static async Task<HttpClient> RegisterNew(AppFactory app, string email)
    {
        var http = app.Browser();
        await PostForm(http, "/Account/Register", "/Account/Register", new()
        {
            ["FullName"] = "Test Person", ["Email"] = email, ["Mobile"] = "9123456789", ["Password"] = "Invest2026", ["ConfirmPassword"] = "Invest2026",
        });
        return http;
    }

    private static async Task<HttpResponseMessage> AskAi(HttpClient http, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/AI/Ask") { Content = JsonContent.Create(body) };
        request.Headers.Add("RequestVerificationToken", token);
        return await http.SendAsync(request);
    }

    [Fact]
    public async Task Onboarding_steps_cannot_be_skipped_by_posting_directly()
    {
        var http = await RegisterNew(_app, "skipper@test.local");

        var response = await PostForm(http, "/Onboarding/Personal", "/Onboarding/Risk",
            new() { ["Input.Q1"] = "4", ["Input.Q2"] = "4", ["Input.Q3"] = "4", ["Input.Q4"] = "4", ["Input.Q5"] = "4" });

        Assert.Equal("/Onboarding/Personal", response.Headers.Location!.ToString());
        Assert.Null(_app.Db.Clients.Single(c => c.Email == "skipper@test.local").RiskProfile);
    }

    [Fact]
    public async Task The_AI_rate_limit_is_per_user_not_shared()
    {
        var first = _app.Browser();
        await SignIn(first, "demo@aiwealth.local", "Demo@1234");
        var token = await TokenFrom(first, "/Client/Dashboard");
        for (var i = 0; i < 12; i++) Assert.Equal(HttpStatusCode.OK, (await AskAi(first, token, new { question = "Hi there" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await AskAi(first, token, new { question = "Hi there" })).StatusCode);

        var second = await RegisterNew(_app, "other@test.local");
        var secondToken = await TokenFrom(second, "/Onboarding/Personal");

        Assert.Equal(HttpStatusCode.OK, (await AskAi(second, secondToken, new { question = "Hi there" })).StatusCode);
    }

    [Fact]
    public async Task Oversized_AI_requests_are_refused()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");
        var token = await TokenFrom(http, "/Client/Dashboard");

        var response = await AskAi(http, token, new { question = "Hi", history = new[] { new { role = "assistant", text = new string('x', 300_000) } } });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task A_disabled_account_is_signed_out_on_its_next_request()
    {
        var http = _app.Browser();
        await SignIn(http, "demo@aiwealth.local", "Demo@1234");
        _app.Db.Users.Single(u => u.Email == "demo@aiwealth.local").IsActive = false;

        var response = await http.GetAsync("/Client/Dashboard");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/Login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task A_new_investor_goes_from_sign_up_to_first_purchase()
    {
        var client = _app.Browser();

        var registered = await PostForm(client, "/Account/Register", "/Account/Register", new()
        {
            ["FullName"] = "Kabir Rao", ["Email"] = "kabir@test.local", ["Mobile"] = "9123456789", ["Password"] = "Invest2026", ["ConfirmPassword"] = "Invest2026",
        });
        Assert.Equal("/Onboarding", registered.Headers.Location!.ToString());

        async Task Step(string action, Dictionary<string, string> fields, string next)
        {
            var r = await PostForm(client, $"/Onboarding/{action}", $"/Onboarding/{action}", fields);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal($"/Onboarding/{next}", r.Headers.Location!.ToString());
        }

        await Step("Personal", new()
        {
            ["Input.FirstName"] = "Kabir", ["Input.LastName"] = "Rao", ["Input.DateOfBirth"] = "1995-06-01", ["Input.Gender"] = "Male",
            ["Input.AddressLine"] = "4 MG Road", ["Input.City"] = "Bengaluru", ["Input.State"] = "Karnataka", ["Input.Pincode"] = "560001",
            ["Input.Occupation"] = "Salaried", ["Input.AnnualIncomeBand"] = "25-50 Lakh",
        }, "Kyc");
        await Step("Kyc", new() { ["Input.PAN"] = "bqrpr1234k", ["Input.AadhaarLast4"] = "1234", ["Input.Consent"] = "true" }, "Bank");
        await Step("Bank", new()
        {
            ["Input.AccountHolderName"] = "Kabir Rao", ["Input.BankName"] = "Demo Bank", ["Input.AccountNumber"] = "001122334455",
            ["Input.ConfirmAccountNumber"] = "001122334455", ["Input.IFSC"] = "DEMO0009999", ["Input.AccountType"] = "Savings",
        }, "Nominee");
        await Step("Nominee", new() { ["Input.FullName"] = "Asha Rao", ["Input.Relationship"] = "Mother", ["Input.DateOfBirth"] = "1968-02-10", ["Input.SharePercent"] = "100" }, "Risk");
        await Step("Risk", new() { ["Input.Q1"] = "4", ["Input.Q2"] = "3", ["Input.Q3"] = "4", ["Input.Q4"] = "3", ["Input.Q5"] = "3" }, "Review");
        await PostForm(client, "/Onboarding/Review", "/Onboarding/Submit", []);

        var kabir = _app.Db.Clients.Single(c => c.FullName == "Kabir Rao");
        Assert.Equal(OnboardingStatuses.Submitted, _app.Db.Onboardings[kabir.ClientId].Status);
        Assert.Equal(RiskProfiles.Aggressive, kabir.RiskProfile);
        Assert.Equal("001122334455"[^4..], _app.Db.Banks.Last().AccountNumberLast4);

        var admin = _app.Browser();
        await SignIn(admin, "admin@aiwealth.local", "Admin@123");
        await PostForm(admin, $"/Admin/Client/{kabir.ClientId}", "/Admin/Review",
            new() { ["Review.ClientId"] = kabir.ClientId.ToString(), ["Review.Decision"] = "approve" });
        Assert.Equal(OnboardingStatuses.Approved, _app.Db.Onboardings[kabir.ClientId].Status);

        var bought = await PostForm(client, $"/Investment/Transact?fundId={_app.DebtFund.FundId}", "/Investment/Transact",
            new() { ["FundId"] = _app.DebtFund.FundId.ToString(), ["TransactionType"] = "Purchase", ["Amount"] = "10000" });
        Assert.Equal("/Client/Dashboard", bought.Headers.Location!.ToString());
        Assert.Contains(_app.Db.Transactions, t => t.ClientId == kabir.ClientId && t.Amount == 10_000);
    }
}
