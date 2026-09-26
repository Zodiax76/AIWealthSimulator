using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Data;

/// <summary>
/// The built-in demo database: every repository in memory, seeded exactly like
/// SQL Scripts/03_SeedDemoData.sql, and thread-safe. Used when SQL Server isn't available.
/// It enforces the same rules as the database (unique email and PAN, redemption limits,
/// the "redeem all" snap). Changes last until the server stops.
/// </summary>
public sealed class DemoDataStore : IUserRepository, IClientRepository, IOnboardingRepository, IInvestmentRepository, IReportRepository
{
    private readonly Lock _gate = new();
    private readonly TimeProvider _clock;
    private readonly List<User> _users = [];
    private readonly List<Client> _clients = [];
    private readonly Dictionary<int, Onboarding> _onboarding = [];
    private readonly Dictionary<int, ClientPersonalDetails> _personal = [];
    private readonly Dictionary<int, ClientKYC> _kyc = [];
    private readonly List<BankDetails> _banks = [];
    private readonly List<Nominee> _nominees = [];
    private readonly List<MutualFund> _funds = [];
    private readonly List<PortfolioHolding> _holdings = [];
    private readonly List<Transaction> _transactions = [];
    private readonly List<Goal> _goals = [];

    public DemoDataStore(IPasswordHasher<User> hasher, TimeProvider clock)
    {
        _clock = clock;
        Seed(hasher);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    // ---------------- seed (mirrors 03_SeedDemoData.sql) ----------------

    private void Seed(IPasswordHasher<User> hasher)
    {
        var navDate = new DateTime(2026, 9, 25);
        (string Code, string Name, string Category, string Asset, string Risk, decimal Nav, decimal Er, decimal Min)[] funds =
        [
            ("AIW-EQ-LC01", "Bluechip Index Fund - Direct Growth", "Large Cap", "Equity", "Very High", 268.45m, 0.20m, 500),
            ("AIW-EQ-FC01", "Flexi Cap Fund - Direct Growth", "Flexi Cap", "Equity", "Very High", 92.18m, 0.65m, 500),
            ("AIW-EQ-MC01", "Midcap 150 Index Fund - Direct Growth", "Mid Cap", "Equity", "Very High", 27.10m, 0.30m, 500),
            ("AIW-EQ-SC01", "Small Cap Fund - Direct Growth", "Small Cap", "Equity", "Very High", 161.20m, 0.70m, 1000),
            ("AIW-EQ-ELSS", "Tax Saver (ELSS) Fund - Direct Growth", "ELSS", "Equity", "Very High", 118.75m, 0.75m, 500),
            ("AIW-HY-BA01", "Balanced Advantage Fund - Direct Growth", "Balanced Advantage", "Hybrid", "High", 45.32m, 0.55m, 500),
            ("AIW-DT-CB01", "Corporate Bond Fund - Direct Growth", "Corporate Bond", "Debt", "Moderate", 34.12m, 0.35m, 500),
            ("AIW-DT-GL01", "Gilt Fund - Direct Growth", "Gilt", "Debt", "Moderate", 101.40m, 0.45m, 500),
            ("AIW-GD-FOF1", "Gold ETF Fund of Fund - Direct Growth", "Gold FoF", "Gold", "High", 31.85m, 0.15m, 500),
            ("AIW-LQ-0001", "Liquid Fund - Direct Growth", "Liquid", "Liquid", "Low to Moderate", 4020.55m, 0.15m, 500),
        ];
        foreach (var f in funds)
            _funds.Add(new MutualFund
            {
                FundId = _funds.Count + 1, SchemeCode = f.Code, SchemeName = f.Name, FundHouse = "Demo Mutual Fund", Category = f.Category,
                AssetClass = f.Asset, RiskLevel = f.Risk, Nav = f.Nav, NavDate = navDate, ExpenseRatio = f.Er, MinInvestment = f.Min, IsActive = true,
            });
        int Fund(string code) => _funds.Single(f => f.SchemeCode == code).FundId;

        var adminHash = hasher.HashPassword(new User(), "Admin@123");
        var demoHash = hasher.HashPassword(new User(), "Demo@1234");
        var admin = AddUser("admin@aiwealth.local", adminHash, "Operations Admin", "9800000001", Roles.Admin, new DateTime(2025, 11, 1));

        // Priya: approved, invested.
        var priya = AddClient(AddUser("demo@aiwealth.local", demoHash, "Priya Sharma", "9876543210", Roles.Client, new DateTime(2025, 11, 4)),
            RiskProfiles.Balanced, 12, new DateTime(2025, 11, 4, 9, 0, 0));
        _personal[priya] = new ClientPersonalDetails { ClientId = priya, FirstName = "Priya", LastName = "Sharma", DateOfBirth = new DateTime(1989, 3, 14), Gender = "Female",
            AddressLine = "12, Lake View Apartments, Baner", City = "Pune", State = "Maharashtra", Pincode = "411045", Occupation = "Salaried", AnnualIncomeBand = "15-25 Lakh", UpdatedAt = new DateTime(2025, 11, 4) };
        _kyc[priya] = new ClientKYC { ClientId = priya, PAN = "AKPPS4821L", AadhaarLast4 = "4821", KycStatus = KycStatuses.Verified, SubmittedAt = new DateTime(2025, 11, 4, 9, 20, 0),
            VerifiedAt = new DateTime(2025, 11, 5, 11, 0, 0), VerifiedByUserId = admin, Remarks = "Documents match." };
        _banks.Add(new BankDetails { BankDetailsId = 1, ClientId = priya, AccountHolderName = "Priya Sharma", BankName = "Demo Bank", AccountNumberLast4 = "6604", IFSC = "DEMO0001234", AccountType = "Savings", IsPrimary = true, CreatedAt = new DateTime(2025, 11, 4) });
        _nominees.Add(new Nominee { NomineeId = 1, ClientId = priya, FullName = "Meera Sharma", Relationship = "Mother", DateOfBirth = new DateTime(1962, 7, 2), SharePercent = 100 });
        _onboarding[priya] = new Onboarding { OnboardingId = priya, ClientId = priya, CurrentStep = 6, Status = OnboardingStatuses.Approved, StartedAt = new DateTime(2025, 11, 4, 9, 0, 0),
            SubmittedAt = new DateTime(2025, 11, 4, 9, 40, 0), CompletedAt = new DateTime(2025, 11, 5, 11, 0, 0), ReviewRemarks = "Approved." };
        foreach (var (code, units, invested) in new[] { ("AIW-EQ-FC01", 1520.3m, 110_000m), ("AIW-EQ-LC01", 400m, 85_000m), ("AIW-DT-CB01", 5200m, 165_000m), ("AIW-GD-FOF1", 1100m, 28_000m), ("AIW-LQ-0001", 12m, 47_000m) })
            _holdings.Add(new PortfolioHolding { HoldingId = _holdings.Count + 1, ClientId = priya, FundId = Fund(code), Units = units, InvestedAmount = invested, UpdatedAt = navDate });
        foreach (var (code, type, amount, units, date) in new[]
        {
            ("AIW-EQ-FC01", TransactionTypes.Purchase, 60_000m, 880.3m, new DateTime(2025, 11, 6, 10, 0, 0)),
            ("AIW-EQ-FC01", TransactionTypes.Sip, 50_000m, 640m, new DateTime(2026, 4, 6, 10, 0, 0)),
            ("AIW-EQ-LC01", TransactionTypes.Purchase, 85_000m, 400m, new DateTime(2025, 11, 6, 10, 5, 0)),
            ("AIW-DT-CB01", TransactionTypes.Purchase, 165_000m, 5200m, new DateTime(2025, 11, 6, 10, 10, 0)),
            ("AIW-GD-FOF1", TransactionTypes.Purchase, 28_000m, 1100m, new DateTime(2026, 1, 12, 12, 0, 0)),
            ("AIW-LQ-0001", TransactionTypes.Purchase, 47_000m, 12m, new DateTime(2026, 6, 30, 16, 0, 0)),
        })
            _transactions.Add(new Transaction { TransactionId = _transactions.Count + 1, ClientId = priya, FundId = Fund(code), TransactionType = type, Amount = amount, Units = units, Nav = Math.Round(amount / units, 4), TransactionDate = date });
        _goals.Add(new Goal { GoalId = 1, ClientId = priya, Name = "Retire at 55", TargetAmountToday = 15_000_000, TargetYear = 2044, InflationPercent = 6, MonthlySip = 40_000, StepUpPercent = 10, EarmarkPercent = 70, CreatedAt = new DateTime(2025, 11, 6) });
        _goals.Add(new Goal { GoalId = 2, ClientId = priya, Name = "Daughter's engineering degree", TargetAmountToday = 2_500_000, TargetYear = 2038, InflationPercent = 8, MonthlySip = 20_000, StepUpPercent = 10, EarmarkPercent = 30, CreatedAt = new DateTime(2025, 11, 6) });

        // Rahul: submitted, waiting for review.
        var rahul = AddClient(AddUser("rahul@aiwealth.local", demoHash, "Rahul Kulkarni", "9123456780", Roles.Client, new DateTime(2026, 9, 22)),
            RiskProfiles.Growth, 15, new DateTime(2026, 9, 22, 14, 0, 0));
        _personal[rahul] = new ClientPersonalDetails { ClientId = rahul, FirstName = "Rahul", LastName = "Kulkarni", DateOfBirth = new DateTime(1995, 8, 21), Gender = "Male",
            AddressLine = "Flat 7B, Indiranagar 2nd Stage", City = "Bengaluru", State = "Karnataka", Pincode = "560038", Occupation = "Self-employed", AnnualIncomeBand = "25-50 Lakh", UpdatedAt = new DateTime(2026, 9, 22) };
        _kyc[rahul] = new ClientKYC { ClientId = rahul, PAN = "BMRPK7310Q", AadhaarLast4 = "7310", KycStatus = KycStatuses.Submitted, SubmittedAt = new DateTime(2026, 9, 22, 14, 20, 0) };
        _banks.Add(new BankDetails { BankDetailsId = 2, ClientId = rahul, AccountHolderName = "Rahul Kulkarni", BankName = "Demo Bank", AccountNumberLast4 = "0917", IFSC = "DEMO0005678", AccountType = "Savings", IsPrimary = true, CreatedAt = new DateTime(2026, 9, 22) });
        _nominees.Add(new Nominee { NomineeId = 2, ClientId = rahul, FullName = "Sneha Kulkarni", Relationship = "Spouse", DateOfBirth = new DateTime(1996, 1, 30), SharePercent = 100 });
        _onboarding[rahul] = new Onboarding { OnboardingId = rahul, ClientId = rahul, CurrentStep = 6, Status = OnboardingStatuses.Submitted, StartedAt = new DateTime(2026, 9, 22, 14, 0, 0), SubmittedAt = new DateTime(2026, 9, 22, 14, 35, 0) };

        // Anita: stopped at the bank step.
        var anita = AddClient(AddUser("anita@aiwealth.local", demoHash, "Anita Desai", "9988776655", Roles.Client, new DateTime(2026, 9, 24)),
            null, null, new DateTime(2026, 9, 24, 18, 30, 0));
        _personal[anita] = new ClientPersonalDetails { ClientId = anita, FirstName = "Anita", LastName = "Desai", DateOfBirth = new DateTime(1978, 12, 5), Gender = "Female",
            AddressLine = "3, Sunrise Bungalows, Satellite", City = "Ahmedabad", State = "Gujarat", Pincode = "380015", Occupation = "Business", AnnualIncomeBand = "50 Lakh+", UpdatedAt = new DateTime(2026, 9, 24) };
        _kyc[anita] = new ClientKYC { ClientId = anita, PAN = "CQDPD2206M", AadhaarLast4 = "2206", KycStatus = KycStatuses.Submitted, SubmittedAt = new DateTime(2026, 9, 24, 18, 45, 0) };
        _onboarding[anita] = new Onboarding { OnboardingId = anita, ClientId = anita, CurrentStep = 3, Status = OnboardingStatuses.InProgress, StartedAt = new DateTime(2026, 9, 24, 18, 30, 0) };
    }

    private int AddUser(string email, string hash, string name, string mobile, string role, DateTime created)
    {
        var user = new User { UserId = _users.Count + 1, Email = email, PasswordHash = hash, FullName = name, Mobile = mobile, Role = role, IsActive = true, CreatedAt = created };
        _users.Add(user);
        return user.UserId;
    }

    private int AddClient(int userId, string? profile, int? score, DateTime created)
    {
        var id = _clients.Count + 1;
        _clients.Add(new Client { ClientId = id, UserId = userId, ClientCode = $"AIW{id:000000}", RiskProfile = profile, RiskScore = score, CreatedAt = created });
        return id;
    }

    // Returned objects are shallow copies (the models hold only values), so callers can't change
    // the store without going through it.
    private static readonly System.Reflection.MethodInfo CloneMethod =
        typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
    private static T Copy<T>(T item) where T : class => (T)CloneMethod.Invoke(item, null)!;

    private Client WithUser(Client c)
    {
        var copy = Copy(c);
        var user = _users.Single(u => u.UserId == c.UserId);
        copy.FullName = user.FullName;
        copy.Email = user.Email;
        copy.Mobile = user.Mobile;
        return copy;
    }

    private T Read<T>(Func<T> read) { lock (_gate) return read(); }
    private Task<T> ReadAsync<T>(Func<T> read) => Task.FromResult(Read(read));
    private Task WriteAsync(Action write) { lock (_gate) write(); return Task.CompletedTask; }

    // ---------------- IUserRepository ----------------

    public Task<User?> GetByEmailAsync(string email) =>
        ReadAsync(() => _users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)) is { } u ? Copy(u) : null);

    Task<User?> IUserRepository.GetByIdAsync(int userId) => ReadAsync(() => _users.FirstOrDefault(u => u.UserId == userId) is { } u ? Copy(u) : null);

    public Task<(int UserId, int ClientId)> RegisterClientAsync(string email, string passwordHash, string fullName, string mobile) => ReadAsync(() =>
    {
        if (_users.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
            throw new DuplicateValueException("An account with this email already exists.");
        var userId = AddUser(email, passwordHash, fullName, mobile, Roles.Client, Now);
        var clientId = AddClient(userId, null, null, Now);
        _onboarding[clientId] = new Onboarding { OnboardingId = clientId, ClientId = clientId, StartedAt = Now };
        return (userId, clientId);
    });

    public Task UpdateLastLoginAsync(int userId) => WriteAsync(() => _users.Single(u => u.UserId == userId).LastLoginAt = Now);
    public Task UpdatePasswordHashAsync(int userId, string passwordHash) => WriteAsync(() => _users.Single(u => u.UserId == userId).PasswordHash = passwordHash);

    // ---------------- IClientRepository ----------------

    public Task<Client?> GetByUserIdAsync(int userId) => ReadAsync(() => _clients.FirstOrDefault(c => c.UserId == userId) is { } c ? WithUser(c) : null);
    Task<Client?> IClientRepository.GetByIdAsync(int clientId) => ReadAsync(() => _clients.FirstOrDefault(c => c.ClientId == clientId) is { } c ? WithUser(c) : null);

    public Task UpdateRiskProfileAsync(int clientId, string riskProfile, int riskScore) => WriteAsync(() =>
    {
        var c = _clients.Single(x => x.ClientId == clientId);
        c.RiskProfile = riskProfile;
        c.RiskScore = riskScore;
    });

    public Task<(List<ClientSearchResult> Rows, int TotalCount)> SearchAsync(AdminClientSearchViewModel query) => ReadAsync(() =>
    {
        var text = query.SearchText?.Trim();
        var matches = _clients.Select(WithUser)
            .Select(c => new ClientSearchResult
            {
                ClientId = c.ClientId, ClientCode = c.ClientCode, FullName = c.FullName, Email = c.Email, Mobile = c.Mobile, RiskProfile = c.RiskProfile,
                KycStatus = _kyc.GetValueOrDefault(c.ClientId)?.KycStatus ?? KycStatuses.Pending, PAN = _kyc.GetValueOrDefault(c.ClientId)?.PAN,
                OnboardingStatus = _onboarding.GetValueOrDefault(c.ClientId)?.Status, CurrentStep = _onboarding.GetValueOrDefault(c.ClientId)?.CurrentStep,
                CreatedAt = c.CreatedAt, CurrentValue = HoldingsOf(c.ClientId).Sum(h => h.CurrentValue),
            })
            .Where(r => string.IsNullOrEmpty(text)
                || r.FullName.Contains(text, StringComparison.OrdinalIgnoreCase) || r.Email.Contains(text, StringComparison.OrdinalIgnoreCase)
                || r.ClientCode.Contains(text, StringComparison.OrdinalIgnoreCase) || (r.Mobile ?? "").Contains(text) || string.Equals(r.PAN, text, StringComparison.OrdinalIgnoreCase))
            .Where(r => string.IsNullOrEmpty(query.KycStatus) || r.KycStatus == query.KycStatus)
            .Where(r => string.IsNullOrEmpty(query.OnboardingStatus) || r.OnboardingStatus == query.OnboardingStatus)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.ClientId)
            .ToList();
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 100);
        return (matches.Skip((page - 1) * size).Take(size).ToList(), matches.Count);
    });

    // ---------------- IOnboardingRepository ----------------

    public Task<Onboarding?> GetAsync(int clientId) => ReadAsync(() => _onboarding.GetValueOrDefault(clientId) is { } o ? Copy(o) : null);
    public Task<ClientPersonalDetails?> GetPersonalDetailsAsync(int clientId) => ReadAsync(() => _personal.GetValueOrDefault(clientId) is { } p ? Copy(p) : null);
    public Task<ClientKYC?> GetKycAsync(int clientId) => ReadAsync(() => _kyc.GetValueOrDefault(clientId) is { } k ? Copy(k) : null);
    public Task<BankDetails?> GetPrimaryBankAsync(int clientId) => ReadAsync(() => _banks.LastOrDefault(b => b.ClientId == clientId && b.IsPrimary) is { } b ? Copy(b) : null);
    public Task<List<Nominee>> GetNomineesAsync(int clientId) => ReadAsync(() => _nominees.Where(n => n.ClientId == clientId).Select(Copy).ToList());

    public Task SavePersonalDetailsAsync(ClientPersonalDetails details) => WriteAsync(() =>
    {
        var copy = Copy(details);
        copy.UpdatedAt = Now;
        _personal[details.ClientId] = copy;
    });

    public Task SaveKycAsync(ClientKYC kyc) => WriteAsync(() =>
    {
        if (_kyc.Values.Any(k => k.PAN == kyc.PAN && k.ClientId != kyc.ClientId))
            throw new DuplicateValueException("This PAN is already registered with another account.");
        _kyc[kyc.ClientId] = new ClientKYC { ClientId = kyc.ClientId, PAN = kyc.PAN, AadhaarLast4 = kyc.AadhaarLast4, KycStatus = KycStatuses.Submitted, SubmittedAt = Now };
    });

    public Task SavePrimaryBankAsync(BankDetails bank) => WriteAsync(() =>
    {
        foreach (var b in _banks.Where(b => b.ClientId == bank.ClientId)) b.IsPrimary = false;
        var copy = Copy(bank);
        copy.BankDetailsId = _banks.Count + 1;
        copy.IsPrimary = true;
        copy.CreatedAt = Now;
        _banks.Add(copy);
    });

    public Task ReplaceNomineesAsync(int clientId, IReadOnlyCollection<Nominee> nominees) => WriteAsync(() =>
    {
        _nominees.RemoveAll(n => n.ClientId == clientId);
        foreach (var n in nominees)
        {
            var copy = Copy(n);
            copy.NomineeId = _nominees.Count == 0 ? 1 : _nominees.Max(x => x.NomineeId) + 1;
            _nominees.Add(copy);
        }
    });

    public Task AdvanceStepAsync(int clientId, OnboardingStep step) => WriteAsync(() =>
    {
        var o = _onboarding[clientId];
        o.CurrentStep = Math.Max(o.CurrentStep, (int)step);
    });

    public Task SubmitAsync(int clientId) => WriteAsync(() =>
    {
        var o = _onboarding[clientId];
        if (o.Status is not (OnboardingStatuses.InProgress or OnboardingStatuses.Rejected)) return;
        o.Status = OnboardingStatuses.Submitted;
        o.SubmittedAt = Now;
        o.CurrentStep = 6;
        o.ReviewRemarks = null;
    });

    public Task<bool> ReviewAsync(int clientId, bool approve, string? remarks, int reviewerUserId) => ReadAsync(() =>
    {
        // Same guard as the SQL version: only the first review of a submitted application counts.
        var o = _onboarding.GetValueOrDefault(clientId);
        if (o?.Status != OnboardingStatuses.Submitted) return false;
        o.Status = approve ? OnboardingStatuses.Approved : OnboardingStatuses.Rejected;
        o.ReviewRemarks = remarks;
        o.CompletedAt = approve ? Now : null;
        if (_kyc.GetValueOrDefault(clientId) is { } k)
        {
            k.KycStatus = approve ? KycStatuses.Verified : KycStatuses.Rejected;
            k.VerifiedAt = Now;
            k.VerifiedByUserId = reviewerUserId;
            k.Remarks = remarks;
        }
        return true;
    });

    // ---------------- IInvestmentRepository ----------------

    public Task<List<MutualFund>> GetActiveFundsAsync() => ReadAsync(() => _funds.Where(f => f.IsActive).OrderBy(f => f.AssetClass).ThenBy(f => f.Category).ThenBy(f => f.SchemeName).Select(Copy).ToList());
    public Task<MutualFund?> GetFundAsync(int fundId) => ReadAsync(() => _funds.FirstOrDefault(f => f.FundId == fundId) is { } f ? Copy(f) : null);
    public Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId) => ReadAsync(() => HoldingsOf(clientId));

    private List<PortfolioHolding> HoldingsOf(int clientId) => _holdings
        .Where(h => h.ClientId == clientId && h.Units > 0)
        .Select(h =>
        {
            var f = _funds.Single(x => x.FundId == h.FundId);
            return new PortfolioHolding
            {
                HoldingId = h.HoldingId, ClientId = h.ClientId, FundId = h.FundId, Units = h.Units, InvestedAmount = h.InvestedAmount, UpdatedAt = h.UpdatedAt,
                SchemeName = f.SchemeName, Category = f.Category, AssetClass = f.AssetClass, RiskLevel = f.RiskLevel, Nav = f.Nav, NavDate = f.NavDate,
            };
        })
        .OrderByDescending(h => h.Units * h.Nav)
        .ToList();

    public Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 50) => ReadAsync(() => _transactions
        .Where(t => t.ClientId == clientId)
        .OrderByDescending(t => t.TransactionDate).ThenByDescending(t => t.TransactionId)
        .Take(take)
        .Select(t => { var copy = Copy(t); copy.SchemeName = _funds.Single(f => f.FundId == t.FundId).SchemeName; return copy; })
        .ToList());

    /// <summary>Same rules as usp_RecordTransaction.</summary>
    public Task<long> RecordTransactionAsync(int clientId, int fundId, string transactionType, decimal amount) => ReadAsync(() =>
    {
        if (amount <= 0) throw new BusinessRuleException("Amount must be greater than zero.");
        var fund = _funds.FirstOrDefault(f => f.FundId == fundId && f.IsActive) ?? throw new BusinessRuleException("Fund not found or no longer open for investment.");
        var units = Math.Round(amount / fund.Nav, 4);
        var holding = _holdings.FirstOrDefault(h => h.ClientId == clientId && h.FundId == fundId);

        if (transactionType is TransactionTypes.Purchase or TransactionTypes.Sip)
        {
            if (holding is null) _holdings.Add(new PortfolioHolding { HoldingId = _holdings.Count + 1, ClientId = clientId, FundId = fundId, Units = units, InvestedAmount = amount, UpdatedAt = Now });
            else { holding.Units += units; holding.InvestedAmount += amount; holding.UpdatedAt = Now; }
        }
        else if (transactionType == TransactionTypes.Redemption)
        {
            // Within one paisa's worth of units, redeem exactly what is held (no failures, no dust).
            if (holding is not null && Math.Abs(holding.Units - units) <= 0.01m / fund.Nav + 0.0001m) units = holding.Units;
            if (holding is null || units > holding.Units) throw new BusinessRuleException("Redemption amount is more than the value of units held.");
            holding.InvestedAmount = Math.Round(holding.InvestedAmount * (1 - units / holding.Units), 2);
            holding.Units -= units;
            holding.UpdatedAt = Now;
        }
        else throw new BusinessRuleException("Unknown transaction type.");

        var id = _transactions.Count + 1;
        _transactions.Add(new Transaction { TransactionId = id, ClientId = clientId, FundId = fundId, TransactionType = transactionType, Amount = amount, Units = units, Nav = fund.Nav, TransactionDate = Now });
        return (long)id;
    });

    public Task<List<Goal>> GetGoalsAsync(int clientId) => ReadAsync(() => _goals.Where(g => g.ClientId == clientId).OrderBy(g => g.TargetYear).ThenBy(g => g.GoalId).Select(Copy).ToList());
    public Task<Goal?> GetGoalAsync(int clientId, int goalId) => ReadAsync(() => _goals.FirstOrDefault(g => g.ClientId == clientId && g.GoalId == goalId) is { } g ? Copy(g) : null);

    public Task<int> SaveGoalAsync(Goal goal) => ReadAsync(() =>
    {
        var copy = Copy(goal);
        if (copy.GoalId == 0)
        {
            copy.GoalId = _goals.Count == 0 ? 1 : _goals.Max(g => g.GoalId) + 1;
            copy.CreatedAt = Now;
        }
        else _goals.RemoveAll(g => g.GoalId == copy.GoalId && g.ClientId == copy.ClientId);
        _goals.Add(copy);
        return copy.GoalId;
    });

    public Task DeleteGoalAsync(int clientId, int goalId) => WriteAsync(() => _goals.RemoveAll(g => g.ClientId == clientId && g.GoalId == goalId));

    // ---------------- IReportRepository ----------------

    public Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync() => ReadAsync(() => _clients
        .SelectMany(c => HoldingsOf(c.ClientId))
        .GroupBy(h => h.AssetClass)
        .Select(g => new AumByAssetClassRow { AssetClass = g.Key, Aum = g.Sum(h => h.CurrentValue), Invested = g.Sum(h => h.InvestedAmount), Investors = g.Select(h => h.ClientId).Distinct().Count() })
        .OrderByDescending(r => r.Aum)
        .ToList());

    public Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync() => ReadAsync(() => new List<OnboardingFunnelRow>
    {
        new() { StageOrder = 1, Stage = "Registered", Clients = _clients.Count },
        new() { StageOrder = 2, Stage = "Personal details", Clients = _personal.Count },
        new() { StageOrder = 3, Stage = "KYC submitted", Clients = _kyc.Count },
        new() { StageOrder = 4, Stage = "Bank linked", Clients = _banks.Select(b => b.ClientId).Distinct().Count() },
        new() { StageOrder = 5, Stage = "Risk profiled", Clients = _clients.Count(c => c.RiskProfile is not null) },
        new() { StageOrder = 6, Stage = "Submitted for review", Clients = _onboarding.Values.Count(o => o.Status is OnboardingStatuses.Submitted or OnboardingStatuses.Approved) },
        new() { StageOrder = 7, Stage = "Approved", Clients = _onboarding.Values.Count(o => o.Status == OnboardingStatuses.Approved) },
    });

    public Task<List<TopFundRow>> GetTopFundsAsync(int top = 5) => ReadAsync(() => _clients
        .SelectMany(c => HoldingsOf(c.ClientId))
        .GroupBy(h => h.FundId)
        .Select(g => { var f = _funds.Single(x => x.FundId == g.Key); return new TopFundRow { FundId = f.FundId, SchemeName = f.SchemeName, Category = f.Category, AssetClass = f.AssetClass, Aum = g.Sum(h => h.CurrentValue), Investors = g.Select(h => h.ClientId).Distinct().Count() }; })
        .OrderByDescending(r => r.Aum)
        .Take(top)
        .ToList());
}
