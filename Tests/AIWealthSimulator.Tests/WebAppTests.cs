using System.Net;
using System.Text.RegularExpressions;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AIWealthSimulator.Tests;

/// <summary>Hosts the real app in memory on the built-in demo data, with an AI that behaves as if it isn't running.</summary>
public sealed class AppFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("Data:Mode", "Demo");
        builder.UseSetting("Hosting:LocalOnly", "true");
        builder.UseSetting("Security:LoginAttemptsPerMinute", "10000");   // the tests sign in many times a minute
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IChatModel>();
            services.AddSingleton<IChatModel>(new ScriptedChatModel { Available = false, Throws = new LocalModelUnavailableException("stopped") });
        });
    }
}

/// <summary>A browser-like client: keeps cookies, reads antiforgery tokens from pages and posts forms.</summary>
public sealed partial class Browser(HttpClient http)
{
    public HttpClient Http { get; } = http;

    public static Browser Open(AppFactory app) =>
        new(app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri("http://localhost") }));

    public async Task<string> GetAsync(string url, HttpStatusCode expect = HttpStatusCode.OK)
    {
        var response = await Http.GetAsync(url);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expect, $"GET {url} returned {(int)response.StatusCode}, expected {(int)expect}.\n{Excerpt(body)}");
        return body;
    }

    /// <summary>Loads <paramref name="pageUrl"/>, takes its antiforgery token and posts the form fields. Returns the response.</summary>
    public async Task<HttpResponseMessage> PostAsync(string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        var page = await GetAsync(pageUrl);
        fields["__RequestVerificationToken"] = Token(page);
        return await Http.PostAsync(postUrl, new FormUrlEncodedContent(fields));
    }

    /// <summary>Posts and follows the redirect, returning the page shown next (which carries the success or error message).</summary>
    public async Task<string> PostAndFollowAsync(string pageUrl, string postUrl, Dictionary<string, string> fields)
    {
        var response = await PostAsync(pageUrl, postUrl, fields);
        if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found or HttpStatusCode.SeeOther)
            return await GetAsync(response.Headers.Location!.OriginalString);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"POST {postUrl} returned {(int)response.StatusCode}.\n{Excerpt(body)}");
        return body;
    }

    public async Task SignInAsync(string email, string password, bool admin = false)
    {
        var page = admin ? "/Account/AdminLogin" : "/Account/ClientLogin";
        var response = await PostAsync(page, page, new() { ["Email"] = email, ["Password"] = password });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    public static string Token(string html) => TokenPattern().Match(html) is { Success: true } m ? m.Groups[1].Value : throw new InvalidOperationException("No antiforgery token on the page.");

    public static string Excerpt(string html)
    {
        var alert = AlertPattern().Match(html);
        return alert.Success ? "Alert: " + Regex.Replace(alert.Groups[1].Value, "<.*?>", " ").Trim() : html.Length > 600 ? html[..600] : html;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    [GeneratedRegex("class=\"alert alert-danger[^\"]*\"[^>]*>(.*?)</div>", RegexOptions.Singleline)]
    private static partial Regex AlertPattern();
}

public sealed partial class WebAppTests(AppFactory app) : IClassFixture<AppFactory>
{
    private const string AdminPassword = "Admin@123", ClientPassword = "Demo@1234";

    private async Task<Browser> AdminAsync()
    {
        var b = Browser.Open(app);
        await b.SignInAsync("admin@aiwealth.local", AdminPassword, admin: true);
        return b;
    }

    private async Task<Browser> ClientAsync(string email = "demo@aiwealth.local")
    {
        var b = Browser.Open(app);
        await b.SignInAsync(email, ClientPassword);
        return b;
    }

    private static async Task<int> ClientIdAsync(Browser admin, string ucc)
    {
        var page = await admin.GetAsync($"/Admin/Clients?q={ucc}");
        return int.Parse(ClientLink().Match(page).Groups[1].Value);
    }

    // ---------------- security ----------------

    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        var response = await Browser.Open(app).Http.GetAsync("/");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("script-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task The_landing_page_offers_separate_admin_and_client_sign_in()
    {
        var page = await Browser.Open(app).GetAsync("/");

        Assert.Contains("/Account/ClientLogin", page);
        Assert.Contains("/Account/AdminLogin", page);
    }

    [Theory]
    [InlineData("/Client/Dashboard", "/Account/ClientLogin")]
    [InlineData("/Onboarding/Kyc", "/Account/ClientLogin")]
    [InlineData("/Admin", "/Account/AdminLogin")]
    [InlineData("/Admin/Clients", "/Account/AdminLogin")]
    [InlineData("/Reports/Admin", "/Account/AdminLogin")]
    public async Task Signed_out_visitors_are_sent_to_the_right_sign_in_page(string url, string login)
    {
        var response = await Browser.Open(app).Http.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(login, response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Clients")]
    [InlineData("/Admin/Client/1")]
    [InlineData("/Admin/Assist/1/Kyc")]
    [InlineData("/Reports/Admin")]
    public async Task A_client_cannot_open_admin_pages(string url)
    {
        var client = await ClientAsync();
        var response = await client.Http.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/AccessDenied", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_client_password_does_not_open_the_admin_login_and_an_admin_password_does_not_open_the_client_login()
    {
        var page = await Browser.Open(app).PostAndFollowAsync("/Account/AdminLogin", "/Account/AdminLogin", new() { ["Email"] = "demo@aiwealth.local", ["Password"] = ClientPassword });
        Assert.Contains("Email or password is incorrect", page);

        var page2 = await Browser.Open(app).PostAndFollowAsync("/Account/ClientLogin", "/Account/ClientLogin", new() { ["Email"] = "admin@aiwealth.local", ["Password"] = AdminPassword });
        Assert.Contains("Email or password is incorrect", page2);
    }

    [Fact]
    public async Task A_form_posted_without_its_antiforgery_token_is_refused()
    {
        var client = await ClientAsync();
        var response = await client.Http.PostAsync("/Onboarding/Submit", new FormUrlEncodedContent(new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_client_cannot_download_another_clients_document()
    {
        var admin = await AdminAsync();
        var arjun = await ClientIdAsync(admin, "AIW100005");
        var docId = int.Parse(DocumentLink().Match(await admin.GetAsync($"/Admin/Client/{arjun}?tab=onboarding")).Groups[1].Value);

        var priya = await ClientAsync();
        await priya.GetAsync($"/Onboarding/Document/{docId}", HttpStatusCode.NotFound);
        await admin.GetAsync($"/Admin/Document?clientId={arjun}&id={docId}");   // the admin can
    }

    // ---------------- every page renders ----------------

    [Fact]
    public async Task Every_client_page_renders_for_an_investment_ready_client()
    {
        var client = await ClientAsync();
        string[] pages =
        [
            "/Client/Dashboard", "/Onboarding/Review", "/Onboarding/Kyc", "/Onboarding/Personal", "/Onboarding/Nominees", "/Onboarding/Bank", "/Onboarding/Documents",
            "/Investment/Schemes", "/Investment/Scheme/1", "/Investment/Scheme/1?range=Max", "/Investment/Trade?schemeId=1", "/Investment/Holdings",
            "/Investment/Transactions", "/Investment/Transactions?type=SIP&from=2026-01-01&to=2026-06-30", "/Investment/Sip", "/Investment/RiskProfile",
            "/Investment/Calculator", "/Investment/Calculator?MonthlySip=10000&Years=15&AnnualReturnPercent=12&StepUpPercent=5&LumpSum=0",
            "/Investment/Goals", "/Investment/StressTest",
            "/Reports", "/Reports?report=onboarding", "/Reports?report=verification", "/Reports?report=investments", "/Reports?report=holdings",
            "/Reports?report=transactions", "/Reports?report=sip",
        ];
        foreach (var url in pages) await client.GetAsync(url);

        var dashboard = await client.GetAsync("/Client/Dashboard");
        Assert.Contains("Investment ready", dashboard);
        Assert.Contains("Realised gain", dashboard);
        var goals = await client.GetAsync("/Investment/Goals");
        var goalId = PlannerLink().Match(goals).Groups[1].Value;
        await client.GetAsync($"/Investment/Planner/{goalId}?extraSip=5000");
        var csv = await client.Http.GetAsync("/Reports/Export?report=transactions");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("rahul@aiwealth.local", "Submitted for verification")]
    [InlineData("anita@aiwealth.local", "In progress")]
    [InlineData("vikram@aiwealth.local", "Verification in progress")]
    [InlineData("arjun@aiwealth.local", "Changes requested")]
    [InlineData("lakshmi@aiwealth.local", "Verified")]
    [InlineData("sneha@aiwealth.local", "Not started")]
    [InlineData("farhan@aiwealth.local", "Rejected")]
    public async Task Every_client_sees_their_own_status_and_the_onboarding_pages(string email, string status)
    {
        var client = await ClientAsync(email);

        Assert.Contains(status, await client.GetAsync("/Client/Dashboard"));
        foreach (var url in new[] { "/Onboarding/Kyc", "/Onboarding/Personal", "/Onboarding/Nominees", "/Onboarding/Bank", "/Onboarding/Documents", "/Onboarding/Review", "/Investment/Schemes", "/Reports" })
            await client.GetAsync(url);
    }

    [Fact]
    public async Task Arjun_sees_the_corrections_operations_asked_for()
    {
        var page = await (await ClientAsync("arjun@aiwealth.local")).GetAsync("/Client/Dashboard");

        Assert.Contains("Operations asked for these corrections", page);
        Assert.Contains("building or villa number", page);
    }

    [Fact]
    public async Task Every_admin_page_renders_for_every_demo_client()
    {
        var admin = await AdminAsync();
        foreach (var url in new[] { "/Admin", "/Admin/Clients", "/Admin/Clients?type=Joint&sort=name&dir=asc", "/Admin/Clients?status=ChangesRequested", "/Reports/Admin" })
            await admin.GetAsync(url);

        for (var ucc = 100001; ucc <= 100009; ucc++)
        {
            var id = await ClientIdAsync(admin, $"AIW{ucc}");
            foreach (var tab in new[] { "overview", "onboarding", "history", "assistance", "activity", "portfolio", "ai" })
                await admin.GetAsync($"/Admin/Client/{id}?tab={tab}");
            await admin.GetAsync($"/Reports/Admin/{id}");
            await admin.GetAsync($"/Reports/Admin/{id}?report=transactions");
            if (ucc != 100008)   // Farhan was rejected, so his record can't be assisted any more
                foreach (var step in new[] { "Registration", "Kyc", "Personal", "Nominees", "Bank", "Documents" })
                    await admin.GetAsync($"/Admin/Assist/{id}/{step}");
        }
    }

    [Fact]
    public async Task Admin_search_matches_a_PAN_and_the_dashboard_counts_all_clients()
    {
        var admin = await AdminAsync();

        Assert.Contains("Arjun Nair", await admin.GetAsync("/Admin/Clients?q=dnkpn4410j"));
        Assert.Contains("Registered clients", await admin.GetAsync("/Admin"));
    }

    [Fact]
    public async Task The_admin_AI_summary_answers_in_mock_mode_without_changing_anything()
    {
        var admin = await AdminAsync();
        var anita = await ClientIdAsync(admin, "AIW100003");
        var page = await admin.GetAsync($"/Admin/Client/{anita}");
        var request = new HttpRequestMessage(HttpMethod.Post, $"/AI/ClientSummary/{anita}");
        request.Headers.Add("RequestVerificationToken", Browser.Token(page));

        var response = await admin.Http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"source\":\"rules\"", json);
        Assert.Contains("Anita Desai", json);
        Assert.Contains("In progress", await admin.GetAsync($"/Admin/Client/{anita}"));
    }

    // ---------------- the brief's central workflow, end to end, through the real pages ----------------

    [Fact]
    public async Task Register_onboard_review_correct_verify_activate_and_invest()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"new{suffix}@test.local";
        var client = Browser.Open(app);

        // Step 1: registration signs the client in and opens step 2.
        var registered = await client.PostAsync("/Account/Register", "/Account/Register", new()
        {
            ["FullName"] = "Neha Joshi", ["Email"] = email, ["Mobile"] = "9876501234", ["Password"] = "Demo@1234", ["ConfirmPassword"] = "Demo@1234",
        });
        Assert.Equal("/Onboarding/Kyc", registered.Headers.Location!.OriginalString);

        // Steps 2 to 6.
        var pan = "NJ" + (char)('A' + Random.Shared.Next(26)) + "PJ" + Random.Shared.Next(1000, 9999) + "K";
        Ok(await client.PostAndFollowAsync("/Onboarding/Kyc", "/Onboarding/Kyc", new()
        {
            ["Input.ClientType"] = ClientTypes.Individual, ["Input.FullName"] = "Neha Joshi", ["Input.DateOfBirth"] = "1993-04-12", ["Input.Gender"] = "Female", ["Input.PanDemo"] = pan,
        }));
        Ok(await client.PostAndFollowAsync("/Onboarding/Personal", "/Onboarding/Personal", new()
        {
            ["Input.FatherOrSpouseName"] = "Arun Joshi", ["Input.Occupation"] = "Professional", ["Input.AnnualIncomeBand"] = "25-50 Lakh", ["Input.AddressLine1"] = "5, Hill Road",
            ["Input.City"] = "Nashik", ["Input.State"] = "Maharashtra", ["Input.Pincode"] = "422001", ["Input.TaxResidency"] = "India",
        }));
        Ok(await client.PostAndFollowAsync("/Onboarding/Nominees", "/Onboarding/SaveNominee", new()
        {
            ["Input.NomineeId"] = "0", ["Input.FullName"] = "Arun Joshi", ["Input.Relationship"] = "Father", ["Input.DateOfBirth"] = "1960-01-01", ["Input.SharePercent"] = "100",
        }));
        Ok(await client.PostAndFollowAsync("/Onboarding/Bank", "/Onboarding/Bank", new()
        {
            ["Input.AccountHolderName"] = "Neha Joshi", ["Input.BankName"] = "Demo Bank", ["Input.AccountNumber"] = "111122223333", ["Input.ConfirmAccountNumber"] = "111122223333",
            ["Input.Ifsc"] = "DEMO0004321", ["Input.AccountType"] = BankAccountTypes.Savings,
        }));
        foreach (var doc in OnboardingRequirements.RequiredDocuments(ClientTypes.Individual)) await UploadAsync(client, doc);

        // Step 7: submit.
        var review = await client.GetAsync("/Onboarding/Review");
        Assert.DoesNotContain("Incomplete", review.Split("Documents")[0]);
        Assert.Contains("Submitted for verification", await client.PostAndFollowAsync("/Onboarding/Review", "/Onboarding/Submit", []));

        // Operations reviews: accepts the documents, verifies every section but asks for a bank correction.
        var admin = await AdminAsync();
        var list = await admin.GetAsync($"/Admin/Clients?q={email}");
        var id = int.Parse(ClientLink().Match(list).Groups[1].Value);
        var record = $"/Admin/Client/{id}?tab=onboarding";
        foreach (Match m in DocumentLink().Matches(await admin.GetAsync(record)))
            Ok(await admin.PostAndFollowAsync(record, "/Admin/ReviewDocument", new() { ["id"] = $"{id}", ["documentId"] = m.Groups[1].Value, ["decision"] = "accept" }));
        foreach (var s in new[] { Sections.Registration, Sections.Kyc, Sections.Personal, Sections.Nominees, Sections.Documents })
            Ok(await admin.PostAndFollowAsync(record, "/Admin/ReviewSection", new() { ["id"] = $"{id}", ["section"] = s, ["decision"] = "verify" }));
        Ok(await admin.PostAndFollowAsync(record, "/Admin/ReviewSection", new() { ["id"] = $"{id}", ["section"] = Sections.Bank, ["decision"] = "changes", ["remarks"] = "The IFSC belongs to another branch." }));
        Assert.Contains("Changes requested", await admin.PostAndFollowAsync($"/Admin/Client/{id}", "/Admin/RequestChanges", new() { ["id"] = $"{id}" }));

        // The client sees the correction, fixes it and resubmits.
        Assert.Contains("IFSC belongs to another branch", await client.GetAsync("/Client/Dashboard"));
        Ok(await client.PostAndFollowAsync("/Onboarding/Bank", "/Onboarding/Bank", new()
        {
            ["Input.AccountHolderName"] = "Neha Joshi", ["Input.BankName"] = "Demo Bank", ["Input.AccountNumber"] = "111122223333", ["Input.ConfirmAccountNumber"] = "111122223333",
            ["Input.Ifsc"] = "DEMO0009999", ["Input.AccountType"] = BankAccountTypes.Savings,
        }));
        Assert.Contains("Submitted for verification", await client.PostAndFollowAsync("/Onboarding/Review", "/Onboarding/Submit", []));

        // Operations verifies the bank section, verifies the client, then separately marks them investment-ready.
        Ok(await admin.PostAndFollowAsync(record, "/Admin/ReviewSection", new() { ["id"] = $"{id}", ["section"] = Sections.Bank, ["decision"] = "verify" }));
        Assert.Contains("Client verified", await admin.PostAndFollowAsync($"/Admin/Client/{id}", "/Admin/Verify", new() { ["id"] = $"{id}", ["remarks"] = "Checked." }));
        Assert.Contains("Investment ready", await admin.PostAndFollowAsync($"/Admin/Client/{id}", "/Admin/MarkReady", new() { ["id"] = $"{id}", ["notes"] = "All documents and details match." }));

        // The client answers the risk questionnaire and makes a first simulated purchase.
        Ok(await client.PostAndFollowAsync("/Investment/RiskProfile", "/Investment/RiskProfile", new()
        {
            ["Horizon"] = "4", ["Reaction"] = "3", ["Experience"] = "3", ["IncomeStability"] = "3", ["Goal"] = "3",
        }));
        var bought = await client.PostAndFollowAsync("/Investment/Trade?schemeId=8", "/Investment/Trade", new()
        {
            ["SchemeId"] = "8", ["TransactionType"] = TransactionTypes.Purchase, ["Amount"] = "25000", ["AcknowledgeRisk"] = "true",
        });
        Assert.Contains("Purchase of", bought);
        Assert.Contains("Corporate Bond", await client.GetAsync("/Investment/Holdings"));
    }

    [Fact]
    public async Task An_admin_fills_in_a_stuck_clients_bank_details_and_the_change_is_logged()
    {
        var admin = await AdminAsync();
        var anita = await ClientIdAsync(admin, "AIW100003");

        var saved = await admin.PostAndFollowAsync($"/Admin/Assist/{anita}/Bank", $"/Admin/Assist/{anita}/Bank", new()
        {
            ["Input.AccountHolderName"] = "Anita Desai", ["Input.BankName"] = "Demo Bank of India", ["Input.AccountNumber"] = "5555666677778888",
            ["Input.ConfirmAccountNumber"] = "5555666677778888", ["Input.Ifsc"] = "DEMO0007777", ["Input.AccountType"] = BankAccountTypes.Savings,
            ["Assist.Reason"] = "She emailed her bank details and asked us to fill them in.", ["Assist.RequireClientConfirmation"] = "true",
        });
        Assert.Contains("updated on the client", saved);

        var log = await admin.GetAsync($"/Admin/Client/{anita}?tab=assistance");
        Assert.Contains("XXXXXX8888", log);
        Assert.DoesNotContain("5555666677778888", log);
        Assert.Contains("She emailed her bank details", log);

        var client = await ClientAsync("anita@aiwealth.local");
        var dashboard = await client.GetAsync("/Client/Dashboard");
        Assert.Contains("Operations updated your bank account. Please confirm.", dashboard);
    }

    [Fact]
    public async Task An_assisted_edit_without_a_reason_is_refused()
    {
        var admin = await AdminAsync();
        var anita = await ClientIdAsync(admin, "AIW100003");

        var page = await admin.PostAndFollowAsync($"/Admin/Assist/{anita}/Personal", $"/Admin/Assist/{anita}/Personal", new()
        {
            ["Input.FatherOrSpouseName"] = "Mahesh Desai", ["Input.Occupation"] = "Business", ["Input.AnnualIncomeBand"] = "Above 50 Lakh", ["Input.AddressLine1"] = "4, New Road",
            ["Input.City"] = "Ahmedabad", ["Input.State"] = "Gujarat", ["Input.Pincode"] = "380015", ["Input.TaxResidency"] = "India",
        });
        Assert.Contains("Give a reason", page);
    }

    private static async Task UploadAsync(Browser client, string documentType)
    {
        var page = await client.GetAsync("/Onboarding/Documents");
        using var form = new MultipartFormDataContent
        {
            { new StringContent(Browser.Token(page)), "__RequestVerificationToken" },
            { new StringContent(documentType), "documentType" },
        };
        var file = new ByteArrayContent(Data.DemoSeeder.SamplePdf(documentType));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", documentType + ".pdf");
        var response = await client.Http.PostAsync("/Onboarding/Upload", form);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Ok(await client.GetAsync(response.Headers.Location!.OriginalString));
    }

    private static void Ok(string page) => Assert.False(page.Contains("alert alert-danger"), Browser.Excerpt(page));

    [GeneratedRegex("href=\"/Admin/Client/(\\d+)\"")]
    private static partial Regex ClientLink();

    [GeneratedRegex("/Admin/Document\\?clientId=\\d+&amp;id=(\\d+)")]
    private static partial Regex DocumentLink();

    [GeneratedRegex("/Investment/Planner/(\\d+)")]
    private static partial Regex PlannerLink();
}
