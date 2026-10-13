using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.Services.Pipeline;
using AIWealthSimulator.Services.Rag;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

// "AIWealthSimulator --setup-database" (run by the launcher's --setup): create the database from the SQL scripts if
// SQL Server is there and the database isn't, print what happened, and exit without starting the site.
if (args.Contains("--setup-database"))
{
    var setupConfig = WebApplication.CreateBuilder(args.Where(a => a is not ("--setup-database" or "--rebuild")).ToArray()).Configuration;
    var scriptsFolder = SqlScriptRunner.FindScriptsFolder(AppContext.BaseDirectory);
    var connectionString = setupConfig.GetConnectionString("WealthDb");
    if (scriptsFolder is null || string.IsNullOrWhiteSpace(connectionString))
    {
        Console.WriteLine(scriptsFolder is null ? "The SQL Scripts folder was not found next to the app." : "No ConnectionStrings:WealthDb is configured.");
        Environment.ExitCode = 1;
        return;
    }
    var setup = await DatabaseSetup.EnsureAsync(connectionString, scriptsFolder, rebuildIfOutdated: args.Contains("--rebuild"));
    Console.WriteLine(setup.Message);
    Environment.ExitCode = setup.Outcome switch { DatabaseSetupOutcome.NoServer => 3, DatabaseSetupOutcome.Outdated => 4, _ => 0 };
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Set by AIWealthSimulator.exe, which serves the site on http://127.0.0.1 only. The cookie may then
// travel over plain http because nothing leaves the machine.
var localOnly = builder.Configuration.GetValue<bool>("Hosting:LocalOnly");

// ---------- MVC, sign-in and request safety ----------
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
// Demo documents are at most 2 MB; refuse anything much bigger before it is read into memory.
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 3 * 1024 * 1024);

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/ClientLogin";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Cookie.Name = "aiw.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() || localOnly ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        o.Events.OnRedirectToLogin = ctx =>
        {
            // Admin pages send people to the admin sign-in page, everything else to the client one.
            var admin = ctx.Request.Path.StartsWithSegments("/Admin") || ctx.Request.Path.StartsWithSegments("/Reports/Admin");
            var target = admin ? "/Account/AdminLogin" : "/Account/ClientLogin";
            if (ctx.Request.Path.StartsWithSegments("/AI")) ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else ctx.Response.Redirect(target + "?ReturnUrl=" + Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString));
            return Task.CompletedTask;
        };
        // The AI endpoints answer JSON to a script, so a wrong role gets a plain 403 rather than the HTML access-denied page.
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            if (ctx.Request.Path.StartsWithSegments("/AI")) ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            else ctx.Response.Redirect(ctx.RedirectUri);
            return Task.CompletedTask;
        };
        // Re-check the account on every request so disabling a user takes effect at once,
        // not when their 8-hour cookie runs out. One indexed lookup per request.
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var users = ctx.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
            var active = int.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                && await users.GetByIdAsync(id) is { IsActive: true } user
                && ctx.Principal!.IsInRole(user.RoleName);
            if (!active)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddAuthorization();

var loginsPerMinute = builder.Configuration.GetValue("Security:LoginAttemptsPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Slows password guessing: 10 attempts a minute per client IP (on top of the per-account lockout).
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = loginsPerMinute, Window = TimeSpan.FromMinutes(1) }));
    // Each AI answer keeps the PC's CPU busy for a while: 12 a minute per signed-in user (keyed on the user id,
    // which is only available because UseRateLimiter runs after UseAuthentication).
    o.AddPolicy("ai", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "user:" + userId : "ip:" + ctx.Connection.RemoteIpAddress,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddHealthChecks();

// ---------- Data: SQL Server when it answers, otherwise the built-in demo data (Data:Mode = Auto | Sql | Demo) ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

// An existing database from before stocks (1.2) would fail on every scheme query, so Auto mode treats it as unavailable.
var outdatedDatabase = false;
var dataMode = new DataModeInfo(DataModes.Resolve(builder.Configuration["Data:Mode"], () =>
{
    var connection = builder.Configuration.GetConnectionString("WealthDb");
    if (!SqlProbe.CanConnect(connection, TimeSpan.FromSeconds(3))) return false;
    outdatedDatabase = !SqlProbe.SchemaIsCurrent(connection);
    return !outdatedDatabase;
}));
builder.Services.AddSingleton(dataMode);
if (dataMode.IsDemo)
{
    builder.Services.AddSingleton(sp => DemoSeeder.CreateSeeded(sp.GetRequiredService<IPasswordHasher<User>>(), IndiaTime.Today(sp.GetRequiredService<TimeProvider>())));
    builder.Services.AddSingleton<IUserRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IClientRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IOnboardingRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IAdminRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IInvestmentRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IReportRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IAiLogRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IKnowledgeRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IAiTraceRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IAiLabRepository>(sp => sp.GetRequiredService<DemoDataStore>());
}
else
{
    builder.Services.AddSingleton<IDb, SqlDb>();
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<IClientRepository, ClientRepository>();
    builder.Services.AddScoped<IOnboardingRepository, OnboardingRepository>();
    builder.Services.AddScoped<IAdminRepository, AdminRepository>();
    builder.Services.AddScoped<IInvestmentRepository, InvestmentRepository>();
    builder.Services.AddScoped<IReportRepository, ReportRepository>();
    builder.Services.AddScoped<IAiLogRepository, AiLogRepository>();
    builder.Services.AddScoped<IKnowledgeRepository, KnowledgeRepository>();
    builder.Services.AddScoped<IAiTraceRepository, AiTraceRepository>();
    builder.Services.AddScoped<IAiLabRepository, AiLabRepository>();
}
builder.Services.AddHostedService<NavTopUpService>();

// ---------- Business services ----------
builder.Services.AddSingleton<ISimulationService, SimulationService>();
builder.Services.AddScoped<IAuthService, AIWealthSimulator.Services.AuthenticationService>();
builder.Services.AddScoped<IOnboardingService, OnboardingService>();
builder.Services.AddScoped<IVerificationService, VerificationService>();
builder.Services.AddScoped<IAdminService, AdminService>();
builder.Services.AddScoped<IPortfolioService, PortfolioService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IAIService, AIService>();
builder.Services.AddScoped<ISearchService, SearchService>();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<AIWealthSimulator.Controllers.OnboardingPageBuilder>();

// AIWealth Advisor: the private local model (LocalAI/). Nothing is sent outside this PC.
builder.Services.Configure<LocalAiOptions>(builder.Configuration.GetSection(LocalAiOptions.Section));
builder.Services.AddHttpClient<IChatModel, OllamaChatModel>((sp, http) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalAiOptions>>().Value;
    http.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
});

// RAG: the knowledge base in KnowledgeBase/, embedded by the same private Ollama (docs/ai-platform/02-STAGE2-DESIGN.md §2).
builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.Section));
builder.Services.AddHttpClient<IEmbedder, OllamaEmbedder>((sp, http) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalAiOptions>>().Value;
    http.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(120);
});
builder.Services.AddScoped<IRetriever, Retriever>();
builder.Services.AddScoped<IDocumentIngestion, DocumentIngestion>();
builder.Services.AddHostedService<KnowledgeStartupIngestion>();

// The AI middleware: every AI request runs these hooks in order and leaves a trace (docs/ai-platform/02-STAGE2-DESIGN.md §3).
builder.Services.AddScoped<IAiHook, RequestValidationHook>();
builder.Services.AddScoped<IAiHook, AuthorizationHook>();
builder.Services.AddScoped<IAiHook, PromptInjectionHook>();
builder.Services.AddScoped<IAiHook, SensitiveDataHook>();
builder.Services.AddScoped<IAiHook, ClassifyHook>();
builder.Services.AddScoped<IAiHook, RetrievalHook>();
builder.Services.AddScoped<IAiHook, TokenBudgetHook>();
builder.Services.AddScoped<IAiHook, OutputSchemaHook>();
builder.Services.AddScoped<IAiHook, CitationValidationHook>();
builder.Services.AddScoped<IAiHook, NumericGroundingHook>();
builder.Services.AddScoped<IAiHook, SensitiveOutputHook>();
builder.Services.AddScoped<IAiHook, ResponsePolicyHook>();
builder.Services.AddScoped<IToolCallHook, ToolPolicyHook>();
builder.Services.AddScoped<IAiPipeline, AiPipeline>();

// The AI Laboratory: imports training runs and evaluation reports, trains the MLP classifier, reads the serving status.
builder.Services.Configure<AIWealthSimulator.Services.AiLab.AiLabOptions>(builder.Configuration.GetSection(AIWealthSimulator.Services.AiLab.AiLabOptions.Section));
builder.Services.AddSingleton<AIWealthSimulator.Services.AiLab.ArtifactSyncState>();
builder.Services.AddScoped<AIWealthSimulator.Services.AiLab.ArtifactSync>();
builder.Services.AddScoped<AIWealthSimulator.Services.AiLab.MlpTrainer>();
builder.Services.AddHttpClient<AIWealthSimulator.Services.AiLab.OllamaStatus>((sp, http) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalAiOptions>>().Value;
    http.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(5);
});

var app = builder.Build();
app.Logger.LogInformation("Data: {Mode}", dataMode.IsDemo ? "built-in demo data (changes last until the server stops)" : "SQL Server");
if (!dataMode.IsDemo && SqlScriptRunner.FindScriptsFolder(AppContext.BaseDirectory) is { } scripts)
{
    try
    {
        if (await DatabaseSetup.RefreshConfiguredDatabaseAsync(builder.Configuration.GetConnectionString("WealthDb")!, scripts))
            app.Logger.LogInformation("Updated the database's stored procedures to this version (script 04; no data changed).");
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Could not update the stored procedures; searching clients by registration date may not work until set-up runs.");
    }
}
if (outdatedDatabase)
    app.Logger.LogWarning("AIWealthSimulatorDB was made by an older version of the app (no stocks), so the built-in demo data is used. " +
                          "Run set-up (AIWealthSimulator --setup) to rebuild it, or run SQL Scripts 02 to 04.");

// ---------- Pipeline ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (!localOnly) app.UseHsts();
}
// A friendly page for 404, 403 and the like (a page or file that isn't there, a client opening another's document).
app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");

var localAiOrigin = new Uri(app.Configuration[$"{LocalAiOptions.Section}:BaseUrl"] ?? new LocalAiOptions().BaseUrl).GetLeftPart(UriPartial.Authority);
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h.ContentSecurityPolicy = ctx.Request.Path.StartsWithSegments("/demo")
        // The Arthya dashboard demo is one self-contained file with inline code and Google Fonts,
        // and its co-pilot talks straight to AIWealth Advisor. It may reach only that private instance.
        ? $"default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; font-src https://fonts.gstatic.com; " +
          $"script-src 'self' 'unsafe-inline'; connect-src 'self' {localAiOrigin}; frame-ancestors 'none'; form-action 'self'"
        : "default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; frame-ancestors 'none'; form-action 'self'";
    await next();
});

if (!localOnly) app.UseHttpsRedirection();

// Indian formats everywhere: ₹, lakh grouping, dd-MM-yyyy dates.
var india = new CultureInfo("en-IN");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(india),
    SupportedCultures = [india],
    SupportedUICultures = [india],
});

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapStaticAssets();
app.MapHealthChecks("/health");
// What AIWealthSimulator.exe shows at start-up: which data store is in use and whether the local AI answers.
app.MapGet("/health/details", async (DataModeInfo mode, IChatModel ai, Microsoft.Extensions.Options.IOptions<LocalAiOptions> aiOptions, CancellationToken ct) => Results.Json(new
{
    status = "healthy",
    dataMode = mode.IsDemo ? "demo" : "sql",
    localAi = new { available = aiOptions.Value.Enabled && await ai.IsAvailableAsync(ct), model = aiOptions.Value.Model, url = aiOptions.Value.BaseUrl },
}));
app.MapControllerRoute(name: "default", pattern: "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

/// <summary>Exposed so integration tests can host the app with WebApplicationFactory.</summary>
public partial class Program;
