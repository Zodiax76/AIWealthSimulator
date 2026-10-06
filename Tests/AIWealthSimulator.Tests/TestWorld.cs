using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Tests;

/// <summary>Clock pinned to 25 Sep 2026, 10:00 UTC (15:30 in India).</summary>
public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public static readonly FixedClock Demo = new(new DateTimeOffset(2026, 9, 25, 10, 0, 0, TimeSpan.Zero));
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>
/// The seven repositories plus the two things only tests do (add an admin, add a scheme). Either the in-memory
/// <see cref="DemoDataStore"/> or the real SQL Server repositories, so the same test can run against both.
/// </summary>
public sealed record Stores(
    IUserRepository Users, IClientRepository Clients, IOnboardingRepository Onboarding, IAdminRepository Admin,
    IInvestmentRepository Investments, IReportRepository Reports, IAiLogRepository AiLog,
    Func<string, string, string, int> AddAdmin, Func<MutualFundScheme, DateTime, int> AddScheme)
{
    public static Stores InMemory(DemoDataStore db) => new(db, db, db, db, db, db, db,
        (name, email, hash) => db.AddAdmin(name, email, "9800000009", hash, TestWorld.Today.AddYears(-1)),
        db.AddScheme);
}

/// <summary>
/// A database (empty in-memory by default) with the real services wired to it, plus helpers that take a client
/// through the real onboarding steps. Tests arrange data the way a user would, so they exercise the actual rules.
/// </summary>
public sealed class TestWorld
{
    public static readonly DateTime Today = new(2026, 9, 25);
    private static int _seq = Random.Shared.Next(1_000, 9_000);

    public Stores S { get; }
    public FixedClock Clock { get; } = FixedClock.Demo;
    public PasswordHasher<User> Hasher { get; } = new();
    public SimulationService Simulation { get; } = new();
    public int AdminId { get; }

    public TestWorld(Stores? stores = null)
    {
        S = stores ?? Stores.InMemory(new DemoDataStore());
        AdminId = S.AddAdmin("Test Admin", $"admin{Next()}@test.local", Hasher.HashPassword(new User(), "Admin@123"));
    }

    /// <summary>The in-memory store (only for tests that don't run against SQL).</summary>
    public DemoDataStore Db => (DemoDataStore)S.Users;

    public OnboardingService Onboarding => new(S.Clients, S.Onboarding, Clock);
    public VerificationService Verification => new(S.Clients, S.Onboarding, S.Admin, Clock);
    public PortfolioService Portfolio => new(S.Investments, S.Clients, Simulation, Clock);
    public AuthenticationService Auth => new(S.Users, S.Clients, S.Admin, Hasher, Clock);
    public AdminService Admin => new(S.Admin, S.Clients, S.Onboarding, S.Reports, S.AiLog, Portfolio, Clock);
    public ReportService Reports => new(S.Clients, S.Onboarding, S.Reports, Portfolio, Clock);

    public AIService Ai(IChatModel model, LocalAiOptions? options = null) =>
        new(Portfolio, S.Investments, S.Clients, S.Onboarding, S.AiLog, Simulation, model,
            Microsoft.Extensions.Options.Options.Create(options ?? new LocalAiOptions()), Clock,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AIService>.Instance);

    public Editor Assist(string reason = "The client asked us by phone to update this.", bool confirm = false) => Editor.Admin(AdminId, reason, confirm);

    public static int Next() => Interlocked.Increment(ref _seq);

    /// <summary>A demo PAN no other test uses: 5 letters, 4 digits, 1 letter.</summary>
    public static string NewPan()
    {
        var n = Next() * 7919 + Random.Shared.Next(100_000);
        string L(int i) => ((char)('A' + (n / (int)Math.Pow(26, i)) % 26)).ToString();
        return $"{L(0)}{L(1)}{L(2)}P{L(3)}{Random.Shared.Next(1000, 9999)}{L(4)}";
    }

    /// <summary>A scheme with a flat NAV (0% return and volatility), so values in tests are exact.</summary>
    public int AddScheme(string? code = null, string assetClass = "Equity", string risk = "Very High", decimal nav = 100,
        decimal simulatedReturn = 0, decimal simulatedVolatility = 0, decimal min = 500, string? name = null, bool stock = false, string? category = null) =>
        S.AddScheme(new MutualFundScheme
        {
            SchemeCode = code ?? $"T-{Next()}", SchemeName = name ?? (stock ? $"Test Company {Next()} (Demo)" : $"{assetClass} Test Fund {Next()} - Direct Growth"),
            InstrumentType = stock ? InstrumentTypes.Stock : InstrumentTypes.MutualFund, FundHouse = "Test", Category = category ?? assetClass,
            AssetClass = assetClass, RiskLevel = risk, ExpenseRatio = 0.5m, MinInvestment = min, MinSipAmount = min, ExitLoad = "Nil",
            Description = "Test scheme", StartNav = nav, SimulatedReturnPercent = simulatedReturn, SimulatedVolatilityPercent = simulatedVolatility,
        }, Today);

    public async Task<(int UserId, int ClientId)> RegisterAsync(string name = "Priya Sharma", string? email = null, string mobile = "9876543210")
    {
        email ??= $"client{Next()}.{Guid.NewGuid():N}"[..24] + "@test.local";
        return await S.Users.RegisterClientAsync(new NewClientRegistration(name, email, mobile, Hasher.HashPassword(new User(), "Demo@1234"), Today.AddDays(-10)));
    }

    public static KycInput Kyc(string type = ClientTypes.Individual, string? pan = null, DateTime? dob = null, string name = "Priya Sharma") => new()
    {
        ClientType = type, FullName = name, Gender = "Female", PanDemo = type == ClientTypes.Minor ? null : pan ?? NewPan(),
        DateOfBirth = dob ?? (type == ClientTypes.Minor ? new DateTime(2014, 6, 10) : new DateTime(1989, 3, 14)),
        HoldingMode = type == ClientTypes.Joint ? HoldingModes.Jointly : null,
    };

    public static PersonalInput Personal(bool nri = false) => nri
        ? new() { FatherOrSpouseName = "Gopinath Nair", Occupation = "Salaried", AnnualIncomeBand = "Above 50 Lakh", TaxResidency = "Abroad" }
        : new() { FatherOrSpouseName = "Rakesh Sharma", Occupation = "Salaried", AnnualIncomeBand = "15-25 Lakh", AddressLine1 = "12, Lake View", City = "Pune", State = "Maharashtra", Pincode = "411045", TaxResidency = "India" };

    public static HolderInput JointHolder(string? pan = null) => new()
    {
        HolderRole = HolderRoles.Second, FullName = "Kavita Mehta", DateOfBirth = new DateTime(1984, 11, 19), Gender = "Female", PanDemo = pan ?? NewPan(), RelationshipToPrimary = "Spouse",
    };

    public static HolderInput Guardian() => new()
    {
        HolderRole = HolderRoles.Guardian, FullName = "Lakshmi Iyer", DateOfBirth = new DateTime(1984, 8, 30), Gender = "Female", PanDemo = NewPan(), RelationshipToPrimary = "Mother",
    };

    public static NriInput Nri() => new() { NriAccountType = "NRE", CountryOfResidence = "United Arab Emirates", OverseasAddress = "Villa 12, Marina Heights", OverseasCity = "Dubai", PassportNumberDemo = "Z1234567" };

    public static NomineeInput Nominee(decimal share = 100, string name = "Meera Sharma") => new() { FullName = name, Relationship = "Mother", DateOfBirth = new DateTime(1962, 7, 2), SharePercent = share };

    public static BankInput Bank(string type = BankAccountTypes.Savings) => new()
    {
        AccountHolderName = "Priya Sharma", BankName = "Demo Bank", AccountNumber = "123456786604", ConfirmAccountNumber = "123456786604", Ifsc = "DEMO0001234", AccountType = type,
    };

    /// <summary>Fills in every step for a client type, as the client would. Status afterwards: InProgress.</summary>
    public async Task<(int UserId, int ClientId)> CompleteOnboardingAsync(string type = ClientTypes.Individual, string name = "Priya Sharma")
    {
        var (userId, clientId) = await RegisterAsync(name);
        var me = Editor.Client(userId);
        Ok(await Onboarding.SaveKycAsync(clientId, Kyc(type, name: name), me));
        Ok(await Onboarding.SavePersonalAsync(clientId, Personal(nri: type == ClientTypes.Nri), me));
        switch (type)
        {
            case ClientTypes.Joint: Ok(await Onboarding.SaveHolderAsync(clientId, JointHolder(), me)); break;
            case ClientTypes.Nri: Ok(await Onboarding.SaveNriAsync(clientId, Nri(), me)); break;
            case ClientTypes.Minor: Ok(await Onboarding.SaveHolderAsync(clientId, Guardian(), me)); break;
        }
        if (type != ClientTypes.Minor) Ok(await Onboarding.SaveNomineeAsync(clientId, Nominee(), me));
        Ok(await Onboarding.SaveBankAsync(clientId, Bank(type == ClientTypes.Nri ? BankAccountTypes.Nre : BankAccountTypes.Savings), me));
        foreach (var doc in OnboardingRequirements.RequiredDocuments(type))
            Ok(await Onboarding.UploadDocumentAsync(clientId, doc, doc + ".pdf", DemoSeeder.SamplePdf(doc), me));
        return (userId, clientId);
    }

    public async Task<(int UserId, int ClientId)> SubmittedAsync(string type = ClientTypes.Individual, string name = "Priya Sharma")
    {
        var ids = await CompleteOnboardingAsync(type, name);
        Ok(await Onboarding.SubmitAsync(ids.ClientId, ids.UserId));
        return ids;
    }

    /// <summary>Submitted, every document accepted, every section verified, then Verify Client.</summary>
    public async Task<(int UserId, int ClientId)> VerifiedAsync(string type = ClientTypes.Individual, string name = "Priya Sharma")
    {
        var ids = await SubmittedAsync(type, name);
        await VerifyEverythingAsync(ids.ClientId);
        Ok(await Verification.VerifyClientAsync(ids.ClientId, "All good.", AdminId));
        return ids;
    }

    public async Task VerifyEverythingAsync(int clientId)
    {
        var profile = await ProfileAsync(clientId);
        foreach (var d in profile.Documents) Ok(await Verification.ReviewDocumentAsync(clientId, d.DocumentId, true, null, AdminId));
        foreach (var s in OnboardingRequirements.ApplicableSections(profile.Client.ClientType))
            Ok(await Verification.ReviewSectionAsync(clientId, s, true, null, AdminId));
    }

    public async Task<(int UserId, int ClientId)> InvestmentReadyAsync(string type = ClientTypes.Individual, string riskProfile = RiskProfiles.Balanced, string name = "Priya Sharma")
    {
        var ids = await VerifiedAsync(type, name);
        Ok(await Verification.MarkInvestmentReadyAsync(ids.ClientId, "Checked every section.", AdminId));
        await S.Clients.SaveRiskProfileAsync(ids.ClientId, riskProfile, 12, Today);
        return ids;
    }

    public async Task<ClientProfile> ProfileAsync(int clientId) => (await S.Clients.GetProfileAsync(clientId))!;

    public static void Ok(ServiceResult result) => Assert.True(result.Succeeded, result.Error);

    public static void Fails(ServiceResult result, string containing)
    {
        Assert.False(result.Succeeded, "Expected a failure containing: " + containing);
        Assert.Contains(containing, result.Error, StringComparison.OrdinalIgnoreCase);
    }
}
