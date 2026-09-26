using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;

namespace AIWealthSimulator.Tests;

/// <summary>Clock pinned to 25 Sep 2026, the date the demo data is valued at.</summary>
public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public static readonly FixedClock Demo = new(new DateTimeOffset(2026, 9, 25, 10, 0, 0, TimeSpan.Zero));
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>
/// One in-memory store behind every repository interface, so services under test see
/// consistent data. It mirrors the rules the SQL scripts enforce where tests depend on them.
/// </summary>
public sealed class InMemoryDb : IUserRepository, IClientRepository, IOnboardingRepository, IInvestmentRepository, IReportRepository
{
    public List<User> Users { get; } = [];
    public List<Client> Clients { get; } = [];
    public Dictionary<int, Onboarding> Onboardings { get; } = [];
    public Dictionary<int, ClientPersonalDetails> Personal { get; } = [];
    public Dictionary<int, ClientKYC> Kyc { get; } = [];
    public List<BankDetails> Banks { get; } = [];
    public List<Nominee> Nominees { get; } = [];
    public List<MutualFund> Funds { get; } = [];
    public List<PortfolioHolding> Holdings { get; } = [];
    public List<Transaction> Transactions { get; } = [];
    public List<Goal> Goals { get; } = [];

    public string? TransactionError { get; set; }

    // ---------- helpers for arranging tests ----------

    public Client AddClient(string name = "Priya Sharma", string? riskProfile = null, string status = OnboardingStatuses.InProgress, int step = 1)
    {
        var user = new User { UserId = Users.Count + 1, Email = $"user{Users.Count + 1}@test.local", FullName = name, Role = Roles.Client };
        Users.Add(user);
        var client = new Client { ClientId = Clients.Count + 1, UserId = user.UserId, ClientCode = $"AIW{Clients.Count + 1:000000}", FullName = name, Email = user.Email, RiskProfile = riskProfile };
        Clients.Add(client);
        Onboardings[client.ClientId] = new Onboarding { ClientId = client.ClientId, Status = status, CurrentStep = step };
        return client;
    }

    /// <summary>Adds everything a client needs to be allowed to invest.</summary>
    public Client AddReadyClient(string riskProfile = RiskProfiles.Balanced)
    {
        var c = AddClient(riskProfile: riskProfile, status: OnboardingStatuses.Approved, step: 6);
        Personal[c.ClientId] = new ClientPersonalDetails { ClientId = c.ClientId, FirstName = "Priya", LastName = "Sharma", DateOfBirth = new DateTime(1989, 3, 14) };
        Kyc[c.ClientId] = new ClientKYC { ClientId = c.ClientId, PAN = "AKPPS4821L", KycStatus = KycStatuses.Verified };
        Banks.Add(new BankDetails { ClientId = c.ClientId, IFSC = "DEMO0001234", AccountNumberLast4 = "6604" });
        Nominees.Add(new Nominee { ClientId = c.ClientId, FullName = "Meera", SharePercent = 100 });
        return c;
    }

    public MutualFund AddFund(string assetClass = "Equity", string risk = "Very High", decimal nav = 100, decimal min = 500)
    {
        var f = new MutualFund { FundId = Funds.Count + 1, SchemeName = $"{assetClass} Fund {Funds.Count + 1}", AssetClass = assetClass, RiskLevel = risk, Nav = nav, MinInvestment = min, IsActive = true, NavDate = new DateTime(2026, 9, 25) };
        Funds.Add(f);
        return f;
    }

    public void AddHolding(int clientId, MutualFund fund, decimal units, decimal invested)
    {
        Holdings.Add(new PortfolioHolding { ClientId = clientId, FundId = fund.FundId, Units = units, InvestedAmount = invested });
    }

    // ---------- IUserRepository ----------

    public Task<User?> GetByEmailAsync(string email) =>
        Task.FromResult(Users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)));

    Task<User?> IUserRepository.GetByIdAsync(int userId) => Task.FromResult(Users.FirstOrDefault(u => u.UserId == userId));

    public Task<(int UserId, int ClientId)> RegisterClientAsync(string email, string passwordHash, string fullName, string mobile)
    {
        if (Users.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
            throw new DuplicateValueException("An account with this email already exists.");
        var user = new User { UserId = Users.Count + 1, Email = email, PasswordHash = passwordHash, FullName = fullName, Mobile = mobile, Role = Roles.Client };
        Users.Add(user);
        var client = new Client { ClientId = Clients.Count + 1, UserId = user.UserId, ClientCode = $"AIW{Clients.Count + 1:000000}", FullName = fullName, Email = email, Mobile = mobile };
        Clients.Add(client);
        Onboardings[client.ClientId] = new Onboarding { ClientId = client.ClientId };
        return Task.FromResult((user.UserId, client.ClientId));
    }

    public Task UpdateLastLoginAsync(int userId)
    {
        Users.Single(u => u.UserId == userId).LastLoginAt = DateTime.UtcNow;
        return Task.CompletedTask;
    }

    public Task UpdatePasswordHashAsync(int userId, string passwordHash)
    {
        Users.Single(u => u.UserId == userId).PasswordHash = passwordHash;
        return Task.CompletedTask;
    }

    // ---------- IClientRepository ----------

    public Task<Client?> GetByUserIdAsync(int userId) => Task.FromResult(Clients.FirstOrDefault(c => c.UserId == userId));

    Task<Client?> IClientRepository.GetByIdAsync(int clientId) => Task.FromResult(Clients.FirstOrDefault(c => c.ClientId == clientId));

    public Task UpdateRiskProfileAsync(int clientId, string riskProfile, int riskScore)
    {
        var c = Clients.Single(x => x.ClientId == clientId);
        c.RiskProfile = riskProfile;
        c.RiskScore = riskScore;
        return Task.CompletedTask;
    }

    public Task<(List<ClientSearchResult> Rows, int TotalCount)> SearchAsync(AdminClientSearchViewModel query)
    {
        var rows = Clients
            .Where(c => string.IsNullOrWhiteSpace(query.SearchText) || c.FullName.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase) || c.Email.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase))
            .Select(c => new ClientSearchResult
            {
                ClientId = c.ClientId, ClientCode = c.ClientCode, FullName = c.FullName, Email = c.Email, RiskProfile = c.RiskProfile,
                KycStatus = Kyc.GetValueOrDefault(c.ClientId)?.KycStatus ?? KycStatuses.Pending,
                OnboardingStatus = Onboardings.GetValueOrDefault(c.ClientId)?.Status, CurrentStep = Onboardings.GetValueOrDefault(c.ClientId)?.CurrentStep,
            })
            .Where(r => string.IsNullOrEmpty(query.KycStatus) || r.KycStatus == query.KycStatus)
            .Where(r => string.IsNullOrEmpty(query.OnboardingStatus) || r.OnboardingStatus == query.OnboardingStatus)
            .ToList();
        return Task.FromResult((rows, rows.Count));
    }

    // ---------- IReportRepository ----------

    public async Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync()
    {
        var all = new List<PortfolioHolding>();
        foreach (var c in Clients) all.AddRange(await GetHoldingsAsync(c.ClientId));
        return all.GroupBy(h => h.AssetClass)
            .Select(g => new AumByAssetClassRow { AssetClass = g.Key, Aum = g.Sum(h => h.CurrentValue), Invested = g.Sum(h => h.InvestedAmount), Investors = g.Select(h => h.ClientId).Distinct().Count() })
            .ToList();
    }

    public Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync() => Task.FromResult(new List<OnboardingFunnelRow>
    {
        new() { StageOrder = 1, Stage = "Registered", Clients = Clients.Count },
        new() { StageOrder = 7, Stage = "Approved", Clients = Onboardings.Values.Count(o => o.Status == OnboardingStatuses.Approved) },
    });

    public Task<List<TopFundRow>> GetTopFundsAsync(int top = 5) => Task.FromResult(Holdings
        .GroupBy(h => h.FundId)
        .Select(g => { var f = Funds.Single(x => x.FundId == g.Key); return new TopFundRow { FundId = f.FundId, SchemeName = f.SchemeName, AssetClass = f.AssetClass, Aum = g.Sum(h => h.Units) * f.Nav, Investors = g.Count() }; })
        .OrderByDescending(r => r.Aum).Take(top).ToList());

    // ---------- IOnboardingRepository ----------

    public Task<Onboarding?> GetAsync(int clientId) => Task.FromResult(Onboardings.GetValueOrDefault(clientId));
    public Task<ClientPersonalDetails?> GetPersonalDetailsAsync(int clientId) => Task.FromResult(Personal.GetValueOrDefault(clientId));
    public Task<ClientKYC?> GetKycAsync(int clientId) => Task.FromResult(Kyc.GetValueOrDefault(clientId));
    public Task<BankDetails?> GetPrimaryBankAsync(int clientId) => Task.FromResult(Banks.LastOrDefault(b => b.ClientId == clientId && b.IsPrimary));
    public Task<List<Nominee>> GetNomineesAsync(int clientId) => Task.FromResult(Nominees.Where(n => n.ClientId == clientId).ToList());

    public Task SavePersonalDetailsAsync(ClientPersonalDetails details)
    {
        Personal[details.ClientId] = details;
        return Task.CompletedTask;
    }

    public Task SaveKycAsync(ClientKYC kyc)
    {
        if (Kyc.Values.Any(k => k.PAN == kyc.PAN && k.ClientId != kyc.ClientId))
            throw new DuplicateValueException("This PAN is already registered with another account.");
        kyc.KycStatus = KycStatuses.Submitted;
        Kyc[kyc.ClientId] = kyc;
        return Task.CompletedTask;
    }

    public Task SavePrimaryBankAsync(BankDetails bank)
    {
        foreach (var b in Banks.Where(b => b.ClientId == bank.ClientId)) b.IsPrimary = false;
        bank.IsPrimary = true;
        Banks.Add(bank);
        return Task.CompletedTask;
    }

    public Task ReplaceNomineesAsync(int clientId, IReadOnlyCollection<Nominee> nominees)
    {
        Nominees.RemoveAll(n => n.ClientId == clientId);
        Nominees.AddRange(nominees);
        return Task.CompletedTask;
    }

    public Task AdvanceStepAsync(int clientId, OnboardingStep step)
    {
        var o = Onboardings[clientId];
        o.CurrentStep = Math.Max(o.CurrentStep, (int)step);
        return Task.CompletedTask;
    }

    public Task SubmitAsync(int clientId)
    {
        var o = Onboardings[clientId];
        o.Status = OnboardingStatuses.Submitted;
        o.CurrentStep = 6;
        return Task.CompletedTask;
    }

    /// <summary>Simulates another admin reviewing first: the repository then changes nothing.</summary>
    public bool ReviewAffectsNothing { get; set; }

    public Task<bool> ReviewAsync(int clientId, bool approve, string? remarks, int reviewerUserId)
    {
        if (ReviewAffectsNothing || Onboardings[clientId].Status != OnboardingStatuses.Submitted) return Task.FromResult(false);
        Kyc[clientId].KycStatus = approve ? KycStatuses.Verified : KycStatuses.Rejected;
        Onboardings[clientId].Status = approve ? OnboardingStatuses.Approved : OnboardingStatuses.Rejected;
        Onboardings[clientId].ReviewRemarks = remarks;
        return Task.FromResult(true);
    }

    // ---------- IInvestmentRepository ----------

    public Task<List<MutualFund>> GetActiveFundsAsync() => Task.FromResult(Funds.Where(f => f.IsActive).ToList());
    public Task<MutualFund?> GetFundAsync(int fundId) => Task.FromResult(Funds.FirstOrDefault(f => f.FundId == fundId));

    public Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId) => Task.FromResult(Holdings
        .Where(h => h.ClientId == clientId && h.Units > 0)
        .Select(h =>
        {
            var f = Funds.Single(x => x.FundId == h.FundId);
            return new PortfolioHolding
            {
                ClientId = h.ClientId, FundId = h.FundId, Units = h.Units, InvestedAmount = h.InvestedAmount,
                SchemeName = f.SchemeName, AssetClass = f.AssetClass, Category = f.Category, RiskLevel = f.RiskLevel, Nav = f.Nav, NavDate = f.NavDate,
            };
        })
        .ToList());

    public Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 50) =>
        Task.FromResult(Transactions.Where(t => t.ClientId == clientId).Take(take).ToList());

    public Task<long> RecordTransactionAsync(int clientId, int fundId, string transactionType, decimal amount)
    {
        if (TransactionError is not null) throw new BusinessRuleException(TransactionError);
        var fund = Funds.Single(f => f.FundId == fundId);
        var units = Math.Round(amount / fund.Nav, 4);
        var holding = Holdings.FirstOrDefault(h => h.ClientId == clientId && h.FundId == fundId);
        if (transactionType == TransactionTypes.Redemption)
        {
            // Mirrors usp_RecordTransaction's snap to the units held.
            if (holding is not null && Math.Abs(holding.Units - units) <= 0.01m / fund.Nav + 0.0001m) units = holding.Units;
            if (holding is null || units > holding.Units) throw new BusinessRuleException("Redemption amount is more than the value of units held.");
            holding.InvestedAmount = Math.Round(holding.InvestedAmount * (1 - units / holding.Units), 2);
            holding.Units -= units;
        }
        else if (holding is null) Holdings.Add(new PortfolioHolding { ClientId = clientId, FundId = fundId, Units = units, InvestedAmount = amount });
        else { holding.Units += units; holding.InvestedAmount += amount; }

        Transactions.Add(new Transaction { TransactionId = Transactions.Count + 1, ClientId = clientId, FundId = fundId, TransactionType = transactionType, Amount = amount, Units = units, Nav = fund.Nav });
        return Task.FromResult((long)Transactions.Count);
    }

    public Task<List<Goal>> GetGoalsAsync(int clientId) => Task.FromResult(Goals.Where(g => g.ClientId == clientId).ToList());
    public Task<Goal?> GetGoalAsync(int clientId, int goalId) => Task.FromResult(Goals.FirstOrDefault(g => g.ClientId == clientId && g.GoalId == goalId));

    public Task<int> SaveGoalAsync(Goal goal)
    {
        if (goal.GoalId == 0) { goal.GoalId = Goals.Count + 1; Goals.Add(goal); }
        else { Goals.RemoveAll(g => g.GoalId == goal.GoalId); Goals.Add(goal); }
        return Task.FromResult(goal.GoalId);
    }

    public Task DeleteGoalAsync(int clientId, int goalId)
    {
        Goals.RemoveAll(g => g.ClientId == clientId && g.GoalId == goalId);
        return Task.CompletedTask;
    }
}
