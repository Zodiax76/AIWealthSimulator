using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// Set by AIWealthSimulator.exe, which serves the site on http://127.0.0.1 only. The cookie may then
// travel over plain http because nothing leaves the machine.
var localOnly = builder.Configuration.GetValue<bool>("Hosting:LocalOnly");

// ---------- MVC, auth and request safety ----------
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Cookie.Name = "aiw.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() || localOnly ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        // Re-check the account on every request so disabling a user takes effect at once,
        // not when their 8-hour cookie runs out. One indexed lookup per request.
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var users = ctx.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
            var active = int.TryParse(ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
                && await users.GetByIdAsync(id) is { IsActive: true };
            if (!active)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Slows password guessing: 10 attempts a minute per client IP.
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // Each AI call costs money: 12 a minute per signed-in user (keyed on the unique user id,
    // which is only available because UseRateLimiter runs after UseAuthentication).
    o.AddPolicy("ai", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.FindFirstValue(ClaimTypes.NameIdentifier) is { } userId ? "user:" + userId : "ip:" + ctx.Connection.RemoteIpAddress,
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddHealthChecks();

// ---------- Application services ----------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

// Data: SQL Server when it answers, otherwise the built-in demo data (Data:Mode = Auto | Sql | Demo).
var dataMode = new DataModeInfo(DataModes.Resolve(builder.Configuration["Data:Mode"],
    () => SqlProbe.CanConnect(builder.Configuration.GetConnectionString("WealthDb"), TimeSpan.FromSeconds(3))));
builder.Services.AddSingleton(dataMode);
if (dataMode.IsDemo)
{
    builder.Services.AddSingleton<DemoDataStore>();
    builder.Services.AddSingleton<IUserRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IClientRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IOnboardingRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IInvestmentRepository>(sp => sp.GetRequiredService<DemoDataStore>());
    builder.Services.AddSingleton<IReportRepository>(sp => sp.GetRequiredService<DemoDataStore>());
}
else
{
    builder.Services.AddSingleton<IDbConnectionFactory, DbConnectionFactory>();
    builder.Services.AddScoped<IUserRepository, UserRepository>();
    builder.Services.AddScoped<IClientRepository, ClientRepository>();
    builder.Services.AddScoped<IOnboardingRepository, OnboardingRepository>();
    builder.Services.AddScoped<IInvestmentRepository, InvestmentRepository>();
    builder.Services.AddScoped<IReportRepository, ReportRepository>();
}

builder.Services.AddSingleton<IReadinessService, ReadinessService>();
builder.Services.AddSingleton<ISimulationService, SimulationService>();
builder.Services.AddScoped<IAuthService, AIWealthSimulator.Services.AuthenticationService>();
builder.Services.AddScoped<IOnboardingService, OnboardingService>();
builder.Services.AddScoped<IPortfolioService, PortfolioService>();
builder.Services.AddScoped<IAIService, AIService>();

// AIWealth Advisor: the private local model (LocalAI/). Nothing is sent outside this PC.
builder.Services.Configure<LocalAiOptions>(builder.Configuration.GetSection(LocalAiOptions.Section));
builder.Services.AddHttpClient<IChatModel, OllamaChatModel>((sp, http) =>
{
    var o = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<LocalAiOptions>>().Value;
    http.BaseAddress = new Uri(o.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
});

var app = builder.Build();
app.Logger.LogInformation("Data: {Mode}", dataMode.IsDemo ? "built-in demo data (changes last until the server stops)" : "SQL Server");

// ---------- Pipeline ----------
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    if (!localOnly) app.UseHsts();
}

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
        : "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; script-src 'self'; frame-ancestors 'none'; form-action 'self'";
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
