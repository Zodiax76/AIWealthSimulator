using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Tests;

public class DataModeTests
{
    [Theory]
    [InlineData("Sql", DataMode.Sql)]
    [InlineData("sql", DataMode.Sql)]
    [InlineData("Demo", DataMode.Demo)]
    public void An_explicit_mode_is_used_without_probing_the_database(string configured, DataMode expected)
    {
        Assert.Equal(expected, DataModes.Resolve(configured, () => throw new Xunit.Sdk.XunitException("must not probe")));
    }

    [Theory]
    [InlineData(null, true, DataMode.Sql)]
    [InlineData("Auto", true, DataMode.Sql)]
    [InlineData("Auto", false, DataMode.Demo)]
    [InlineData("", false, DataMode.Demo)]
    public void Auto_uses_SQL_only_when_a_connection_works(string? configured, bool canConnect, DataMode expected)
    {
        Assert.Equal(expected, DataModes.Resolve(configured, () => canConnect));
    }

    [Fact]
    public void An_unknown_mode_is_rejected()
    {
        Assert.Throws<InvalidOperationException>(() => DataModes.Resolve("Mongo", () => true));
    }

    [Fact]
    public void The_probe_reports_an_unreachable_server_quickly_and_without_throwing()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();

        var ok = SqlProbe.CanConnect("Server=127.0.0.1,1;Database=x;User Id=x;Password=x;TrustServerCertificate=True", TimeSpan.FromSeconds(2));

        Assert.False(ok);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
        Assert.False(SqlProbe.CanConnect(null, TimeSpan.FromSeconds(1)));
    }
}

public class DemoDataStoreTests
{
    private readonly DemoDataStore _store = new(new PasswordHasher<User>(), FixedClock.Demo);
    private PortfolioService Portfolios() => new(_store, _store, new OnboardingService(_store, _store, new ReadinessService(), FixedClock.Demo), new SimulationService(), FixedClock.Demo);
    private AuthenticationService Auth() => new(_store, _store, new PasswordHasher<User>());

    [Theory]
    [InlineData("admin@aiwealth.local", "Admin@123", Roles.Admin)]
    [InlineData("demo@aiwealth.local", "Demo@1234", Roles.Client)]
    [InlineData("rahul@aiwealth.local", "Demo@1234", Roles.Client)]
    [InlineData("anita@aiwealth.local", "Demo@1234", Roles.Client)]
    public async Task The_seed_script_logins_work(string email, string password, string role)
    {
        var result = await Auth().SignInAsync(email, password);

        Assert.True(result.Succeeded);
        Assert.Equal(role, result.User!.Role);
    }

    [Fact]
    public async Task Priya_has_the_seeded_portfolio_and_goals()
    {
        var priya = (await Auth().SignInAsync("demo@aiwealth.local", "Demo@1234")).ClientId!.Value;

        var vm = (await Portfolios().GetPortfolioAsync(priya))!;

        Assert.Equal(5, vm.Holdings.Count);
        Assert.Equal(435_000m, vm.TotalInvested);
        Assert.InRange(vm.CurrentValue, 508_000m, 508_500m);
        Assert.Equal(["Retire at 55", "Daughter's engineering degree"], vm.Goals.OrderBy(g => g.TargetYear).Reverse().Select(g => g.Name));
        Assert.True(vm.Readiness.IsReadyToInvest);
        Assert.Equal(6, vm.RecentTransactions.Count);
    }

    [Fact]
    public async Task Rahul_awaits_review_and_Anita_stopped_at_the_bank_step()
    {
        var rahul = (await Auth().SignInAsync("rahul@aiwealth.local", "Demo@1234")).ClientId!.Value;
        var anita = (await Auth().SignInAsync("anita@aiwealth.local", "Demo@1234")).ClientId!.Value;

        Assert.Equal(OnboardingStatuses.Submitted, (await _store.GetAsync(rahul))!.Status);
        var a = (await _store.GetAsync(anita))!;
        Assert.Equal(OnboardingStatuses.InProgress, a.Status);
        Assert.Equal(3, a.CurrentStep);
    }

    [Fact]
    public async Task The_catalogue_has_the_ten_seeded_funds()
    {
        var funds = await _store.GetActiveFundsAsync();

        Assert.Equal(10, funds.Count);
        Assert.Contains(funds, f => f.SchemeCode == "AIW-EQ-FC01" && f.Nav == 92.18m);
    }

    [Fact]
    public async Task A_purchase_updates_the_holding_and_the_ledger()
    {
        var priya = (await Auth().SignInAsync("demo@aiwealth.local", "Demo@1234")).ClientId!.Value;
        var debt = (await _store.GetActiveFundsAsync()).Single(f => f.SchemeCode == "AIW-DT-GL01");

        var result = await Portfolios().TransactAsync(priya, new InvestmentViewModel { FundId = debt.FundId, TransactionType = TransactionTypes.Purchase, Amount = 10_140 });

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(100m, (await _store.GetHoldingsAsync(priya)).Single(h => h.FundId == debt.FundId).Units);
        Assert.Equal(7, (await _store.GetTransactionsAsync(priya)).Count);
    }

    [Fact]
    public async Task Redeeming_a_whole_holding_empties_it()
    {
        var priya = (await Auth().SignInAsync("demo@aiwealth.local", "Demo@1234")).ClientId!.Value;
        var gold = (await _store.GetHoldingsAsync(priya)).Single(h => h.AssetClass == "Gold");

        var result = await Portfolios().TransactAsync(priya, new InvestmentViewModel { FundId = gold.FundId, TransactionType = TransactionTypes.Redemption, Amount = gold.CurrentValue });

        Assert.True(result.Succeeded, result.Error);
        Assert.DoesNotContain(await _store.GetHoldingsAsync(priya), h => h.FundId == gold.FundId);
    }

    [Fact]
    public async Task New_registrations_get_their_own_ids_even_in_parallel()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            Auth().RegisterAsync(new RegistrationViewModel { FullName = $"User {i}", Email = $"user{i}@test.local", Mobile = "9876543210", Password = "Secret123", ConfirmPassword = "Secret123" })));

        Assert.All(results, r => Assert.True(r.Succeeded));
        Assert.Equal(20, results.Select(r => r.ClientId).Distinct().Count());
        var clients = await Task.WhenAll(results.Select(r => _store.GetByUserIdAsync(r.User!.UserId)));
        Assert.Equal(20, clients.Select(c => c!.ClientCode).Distinct().Count());
    }

    [Fact]
    public async Task A_PAN_can_belong_to_only_one_client()
    {
        var anita = (await Auth().SignInAsync("anita@aiwealth.local", "Demo@1234")).ClientId!.Value;

        await Assert.ThrowsAsync<DuplicateValueException>(() => _store.SaveKycAsync(new ClientKYC { ClientId = anita, PAN = "AKPPS4821L", AadhaarLast4 = "0000" }));
    }

    [Fact]
    public async Task Admin_search_and_reports_see_the_seeded_clients()
    {
        var (rows, total) = await _store.SearchAsync(new AdminClientSearchViewModel { SearchText = "Kulkarni" });
        var submitted = await _store.SearchAsync(new AdminClientSearchViewModel { OnboardingStatus = OnboardingStatuses.Submitted });
        var aum = await _store.GetAumByAssetClassAsync();

        Assert.Equal("Rahul Kulkarni", rows.Single().FullName);
        Assert.Equal(1, total);
        Assert.Equal("Rahul Kulkarni", submitted.Rows.Single().FullName);
        Assert.InRange(aum.Sum(r => r.Aum), 508_000m, 508_500m);
        Assert.Equal(3, (await _store.GetOnboardingFunnelAsync()).Single(f => f.Stage == "Registered").Clients);
    }
}
