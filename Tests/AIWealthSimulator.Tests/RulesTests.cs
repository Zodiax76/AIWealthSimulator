using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Identity;
using static AIWealthSimulator.Models.OnboardingStatuses;

namespace AIWealthSimulator.Tests;

public class NavGeneratorTests
{
    private static readonly MutualFundScheme FlexiCap = new() { SchemeId = 2, SchemeCode = "AIW-EQ-FC01", StartNav = 60m, SimulatedReturnPercent = 13.50m, SimulatedVolatilityPercent = 18.00m };

    [Fact]
    public void The_CSharp_series_matches_the_one_the_SQL_seed_script_generates()
    {
        // Values read from AIWealthSimulatorDB after running 03_SeedDemoData.sql.
        var series = NavGenerator.Series(FlexiCap, new DateTime(2026, 9, 25)).ToDictionary(p => p.NavDate, p => p.Nav);

        Assert.Equal(59.9496m, series[new DateTime(2023, 1, 2)], 3);
        Assert.Equal(60.2255m, series[new DateTime(2023, 1, 3)], 3);
        Assert.InRange(series[new DateTime(2026, 9, 25)], 76.1265m, 76.1269m);
    }

    [Fact]
    public void The_uniform_number_matches_SQL_Servers_hash_to_BIGINT_conversion()
    {
        // SELECT (ABS(CAST(HASHBYTES('SHA2_256', 'AIW-EQ-FC01:20230102:a') AS BIGINT) % 1000000007) + 1) / 1000000008.0 → 0.736925582104
        Assert.Equal(0.736925582104, NavGenerator.Uniform("AIW-EQ-FC01", new DateTime(2023, 1, 2), 'a'), 12);
    }

    [Fact]
    public void There_are_no_weekend_NAVs_and_a_date_always_gives_the_same_NAV()
    {
        var a = NavGenerator.Series(FlexiCap, new DateTime(2024, 12, 31)).ToList();
        var b = NavGenerator.Series(FlexiCap, new DateTime(2025, 6, 30)).ToList();

        Assert.DoesNotContain(a, p => p.NavDate.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);
        Assert.Equal(a[^1], b.Single(p => p.NavDate == a[^1].NavDate));
    }
}

public class StatusMachineTests
{
    [Theory]
    [InlineData(NotStarted, InProgress)]
    [InlineData(InProgress, SubmittedForVerification)]
    [InlineData(SubmittedForVerification, VerificationInProgress)]
    [InlineData(VerificationInProgress, ChangesRequested)]
    [InlineData(ChangesRequested, SubmittedForVerification)]
    [InlineData(VerificationInProgress, Verified)]
    [InlineData(Verified, InvestmentReady)]
    [InlineData(InvestmentReady, VerificationInProgress)]
    public void The_documented_moves_are_allowed(string from, string to) => Assert.True(OnboardingStatusMachine.CanMove(from, to));

    [Theory]
    [InlineData(InProgress, Verified)]                  // can't skip review
    [InlineData(SubmittedForVerification, InvestmentReady)]
    [InlineData(VerificationInProgress, InvestmentReady)] // Verify and Mark Investment Ready are separate steps
    [InlineData(Rejected, InProgress)]                   // rejection is final
    [InlineData(InvestmentReady, Rejected)]
    public void Shortcuts_are_refused(string from, string to)
    {
        Assert.False(OnboardingStatusMachine.CanMove(from, to));
        Assert.Throws<BusinessRuleException>(() => OnboardingStatusMachine.EnsureCanMove(from, to));
    }

    [Fact]
    public void Every_status_is_in_the_table_and_every_target_is_a_real_status()
    {
        Assert.Equal(All.Order(), OnboardingStatusMachine.Table.Keys.Order());
        Assert.All(OnboardingStatusMachine.Table.Values.SelectMany(v => v), s => Assert.Contains(s, All));
    }
}

public class RequirementsMatrixTests
{
    [Theory]
    [InlineData(ClientTypes.Individual, 3)]
    [InlineData(ClientTypes.Joint, 4)]
    [InlineData(ClientTypes.Nri, 5)]
    [InlineData(ClientTypes.Minor, 5)]
    public void Each_client_type_has_its_own_mandatory_documents(string type, int count) =>
        Assert.Equal(count, OnboardingRequirements.RequiredDocuments(type).Count);

    [Fact]
    public void Type_specific_sections_apply_only_to_their_type_and_minors_have_no_nominees()
    {
        Assert.True(OnboardingRequirements.Applies(Sections.JointHolders, ClientTypes.Joint));
        Assert.False(OnboardingRequirements.Applies(Sections.JointHolders, ClientTypes.Individual));
        Assert.True(OnboardingRequirements.Applies(Sections.Nri, ClientTypes.Nri));
        Assert.True(OnboardingRequirements.Applies(Sections.Guardian, ClientTypes.Minor));
        Assert.False(OnboardingRequirements.Applies(Sections.Nominees, ClientTypes.Minor));
        Assert.False(OnboardingRequirements.PanRequired(HolderRoles.Primary, ClientTypes.Minor));
        Assert.True(OnboardingRequirements.PanRequired(HolderRoles.Guardian, ClientTypes.Minor));
        Assert.Equal(["NRE", "NRO"], OnboardingRequirements.AllowedBankAccountTypes(ClientTypes.Nri));
    }

    [Theory]
    [InlineData("2008-09-25", 18)]   // 18th birthday today
    [InlineData("2008-09-26", 17)]   // tomorrow
    [InlineData("2004-02-29", 22)]   // leap-day birthday
    public void Age_counts_whole_years_on_the_day(string dob, int age) =>
        Assert.Equal(age, OnboardingRequirements.Age(DateTime.Parse(dob), new DateTime(2026, 9, 25)));

    [Fact]
    public async Task A_minor_must_be_under_18_and_an_individual_18_or_over()
    {
        var w = new TestWorld();
        var (userId, clientId) = await w.RegisterAsync();

        TestWorld.Fails(await w.Onboarding.SaveKycAsync(clientId, TestWorld.Kyc(ClientTypes.Minor, dob: new DateTime(2000, 1, 1)), Editor.Client(userId)), "under 18");
        TestWorld.Fails(await w.Onboarding.SaveKycAsync(clientId, TestWorld.Kyc(ClientTypes.Individual, dob: new DateTime(2012, 1, 1)), Editor.Client(userId)), "18 or older");
    }

    [Fact]
    public async Task Nominee_shares_can_never_exceed_100_percent()
    {
        var w = new TestWorld();
        var (userId, clientId) = await w.RegisterAsync();
        TestWorld.Ok(await w.Onboarding.SaveKycAsync(clientId, TestWorld.Kyc(), Editor.Client(userId)));

        TestWorld.Ok(await w.Onboarding.SaveNomineeAsync(clientId, TestWorld.Nominee(60), Editor.Client(userId)));
        TestWorld.Fails(await w.Onboarding.SaveNomineeAsync(clientId, TestWorld.Nominee(50, "Isha Sharma"), Editor.Client(userId)), "at most 40%");
        TestWorld.Ok(await w.Onboarding.SaveNomineeAsync(clientId, TestWorld.Nominee(40, "Isha Sharma"), Editor.Client(userId)));
        Assert.True(OnboardingRequirements.IsComplete(await w.ProfileAsync(clientId), Sections.Nominees, TestWorld.Today));
    }

    [Fact]
    public async Task An_NRI_account_needs_an_NRE_or_NRO_bank_account_matching_its_details()
    {
        var w = new TestWorld();
        var (userId, clientId) = await w.RegisterAsync();
        TestWorld.Ok(await w.Onboarding.SaveKycAsync(clientId, TestWorld.Kyc(ClientTypes.Nri), Editor.Client(userId)));
        TestWorld.Ok(await w.Onboarding.SaveNriAsync(clientId, TestWorld.Nri(), Editor.Client(userId)));

        TestWorld.Fails(await w.Onboarding.SaveBankAsync(clientId, TestWorld.Bank(BankAccountTypes.Savings), Editor.Client(userId)), "NRE or NRO");
        TestWorld.Fails(await w.Onboarding.SaveBankAsync(clientId, TestWorld.Bank(BankAccountTypes.Nro), Editor.Client(userId)), "must be NRE");
        TestWorld.Ok(await w.Onboarding.SaveBankAsync(clientId, TestWorld.Bank(BankAccountTypes.Nre), Editor.Client(userId)));
    }
}

public class DocumentValidatorTests
{
    [Fact]
    public void A_real_PDF_passes_and_its_type_comes_from_the_content()
    {
        var (type, error) = DocumentValidator.Check("id.pdf", DemoSeeder.SamplePdf("x"));

        Assert.Null(error);
        Assert.Equal("application/pdf", type);
    }

    [Theory]
    [InlineData("virus.pdf", new byte[] { 0x4D, 0x5A, 0x90, 0x00 })]          // an .exe renamed to .pdf
    [InlineData("photo.png", new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D })]    // a PDF renamed to .png
    [InlineData("empty.pdf", new byte[0])]
    public void Files_whose_contents_are_not_what_they_claim_are_refused(string name, byte[] content) =>
        Assert.NotNull(DocumentValidator.Check(name, content).Error);

    [Fact]
    public void Files_over_2_MB_are_refused()
    {
        var big = new byte[DocumentValidator.MaxBytes + 1];
        "%PDF"u8.CopyTo(big);

        Assert.Contains("2 MB", DocumentValidator.Check("big.pdf", big).Error);
    }

    [Fact]
    public void File_names_lose_folders_and_unsafe_characters() =>
        Assert.Equal("passport.pdf", DocumentValidator.SafeFileName(@"..\..\C:\secret\pass<>port.pdf"));
}

public class ScenarioCalculatorTests
{
    [Fact]
    public void A_flat_SIP_matches_the_future_value_of_an_annuity_due()
    {
        var result = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 10_000, Years = 10, AnnualReturnPercent = 12 });

        // FV = P × ((1 + i)^n − 1) / i × (1 + i), with i the monthly rate that compounds to 12% a year.
        var i = Math.Pow(1.12, 1.0 / 12) - 1;
        var expected = 10_000 * (Math.Pow(1 + i, 120) - 1) / i * (1 + i);
        Assert.Equal(1_200_000, result.TotalInvested);
        Assert.Equal((decimal)Math.Round(expected, 2), result.FinalValue, 0);
        Assert.Equal(10, result.Years.Count);
    }

    [Fact]
    public void A_zero_return_gives_back_exactly_what_was_invested_and_a_step_up_raises_each_year()
    {
        var flat = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 5_000, Years = 3, AnnualReturnPercent = 0, LumpSum = 10_000 });
        var stepped = ScenarioCalculator.Calculate(new ScenarioInput { MonthlySip = 5_000, Years = 2, AnnualReturnPercent = 0, StepUpPercent = 10 });

        Assert.Equal(190_000, flat.FinalValue);
        Assert.Equal(0, flat.Gain);
        Assert.Equal(5_500, stepped.Years[1].MonthlySip);
        Assert.Equal(126_000, stepped.TotalInvested);
    }
}

public class DemoSeederTests
{
    private static readonly DemoDataStore Store = DemoSeeder.CreateSeeded(new PasswordHasher<User>(), TestWorld.Today);

    [Theory]
    [InlineData("demo@aiwealth.local", "AIW100001", ClientTypes.Individual, InvestmentReady)]
    [InlineData("rahul@aiwealth.local", "AIW100002", ClientTypes.Individual, SubmittedForVerification)]
    [InlineData("anita@aiwealth.local", "AIW100003", ClientTypes.Individual, InProgress)]
    [InlineData("vikram@aiwealth.local", "AIW100004", ClientTypes.Joint, VerificationInProgress)]
    [InlineData("arjun@aiwealth.local", "AIW100005", ClientTypes.Nri, ChangesRequested)]
    [InlineData("lakshmi@aiwealth.local", "AIW100006", ClientTypes.Minor, Verified)]
    [InlineData("sneha@aiwealth.local", "AIW100007", null, NotStarted)]
    [InlineData("farhan@aiwealth.local", "AIW100008", ClientTypes.Individual, Rejected)]
    [InlineData("rohan@aiwealth.local", "AIW100009", ClientTypes.Joint, InvestmentReady)]
    public async Task The_demo_world_matches_the_SQL_seed_script(string email, string ucc, string? type, string status)
    {
        var user = (await Store.GetByEmailAsync(email))!;
        var profile = (await Store.GetProfileAsync((await Store.GetClientIdForUserAsync(user.UserId))!.Value))!;

        Assert.Equal(ucc, profile.Client.DemoUcc);
        Assert.Equal(type, profile.Client.ClientType);
        Assert.Equal(status, profile.Onboarding.Status);
    }

    [Fact]
    public async Task Every_ready_client_passes_readiness_and_the_verified_minor_can_be_made_ready()
    {
        foreach (var email in new[] { "demo@aiwealth.local", "rohan@aiwealth.local", "lakshmi@aiwealth.local" })
        {
            var user = (await Store.GetByEmailAsync(email))!;
            var p = (await Store.GetProfileAsync((await Store.GetClientIdForUserAsync(user.UserId))!.Value))!;
            var r = ReadinessService.Evaluate(p, TestWorld.Today);
            Assert.True(r.Unmet.All(c => c.Code == "Status" && p.Onboarding.Status == Verified) || !r.Unmet.Any(), email + ": " + string.Join("; ", r.Unmet.Select(c => c.Detail)));
            if (p.Onboarding.Status == Verified) Assert.True(r.CanMarkInvestmentReady);
        }
    }

    [Fact]
    public async Task Priya_has_a_portfolio_SIPs_a_realised_gain_and_two_goals()
    {
        var priya = (await Store.GetClientIdForUserAsync((await Store.GetByEmailAsync("demo@aiwealth.local"))!.UserId))!.Value;

        Assert.Equal(5, (await Store.GetHoldingsAsync(priya)).Count);
        Assert.Equal(2, (await Store.GetSipPlansAsync(priya)).Count);
        Assert.Single(await Store.GetTransactionsAsync(new TransactionFilter(priya, TransactionType: TransactionTypes.Redemption)), t => t.RealizedGain > 0);
        Assert.Equal(2, (await Store.GetGoalsAsync(priya)).Count);
    }

    [Fact]
    public async Task Kavitas_corrected_date_of_birth_was_an_assisted_edit_that_Vikram_confirmed()
    {
        var vikram = (await Store.GetClientIdForUserAsync((await Store.GetByEmailAsync("vikram@aiwealth.local"))!.UserId))!.Value;
        var entry = (await Store.GetAssistanceAsync(vikram)).Single();

        Assert.Equal("19-11-1948", entry.OldValue);
        Assert.Equal("19-11-1984", entry.NewValue);
        Assert.Equal("Confirmed", entry.ClientResponse);
        Assert.Equal("Operations Admin", entry.AdminName);
    }
}

public class DataModeTests
{
    [Theory]
    [InlineData("Sql", false, DataMode.Sql)]       // forced: used even if the server doesn't answer (the app then reports the error)
    [InlineData("demo", true, DataMode.Demo)]      // forced, case doesn't matter
    [InlineData("Auto", true, DataMode.Sql)]
    [InlineData("Auto", false, DataMode.Demo)]
    [InlineData(null, false, DataMode.Demo)]
    [InlineData(" ", true, DataMode.Sql)]
    public void Auto_uses_SQL_Server_only_when_it_answers(string? configured, bool canConnect, DataMode expected)
    {
        Assert.Equal(expected, DataModes.Resolve(configured, () => canConnect));
    }

    [Fact]
    public void A_forced_mode_never_tries_the_connection_and_a_typo_is_an_error()
    {
        DataModes.Resolve("Demo", () => throw new InvalidOperationException("must not be called"));

        Assert.Contains("Auto, Sql or Demo", Assert.Throws<InvalidOperationException>(() => DataModes.Resolve("Sqll", () => true)).Message);
    }
}

public class NavTopUpTests
{
    [Fact]
    public async Task Start_up_adds_the_missing_business_days_with_the_seed_formula_once()
    {
        var store = new DemoDataStore();
        var scheme = new MutualFundScheme { SchemeCode = "AIW-EQ-T01", SchemeName = "Top-up Test Fund", AssetClass = "Equity", Category = "Equity", RiskLevel = "Very High", StartNav = 50, SimulatedReturnPercent = 12, SimulatedVolatilityPercent = 15 };
        var id = store.AddScheme(scheme, TestWorld.Today);            // Friday 25 September 2026
        var nextFriday = TestWorld.Today.AddDays(7);

        var added = await NavTopUpService.TopUpAsync(store, nextFriday);
        var again = await NavTopUpService.TopUpAsync(store, nextFriday);

        Assert.Equal(5, added);                                          // Monday 28 September to Friday 2 October
        Assert.Equal(0, again);
        var expected = NavGenerator.Series(scheme, nextFriday).Last();
        var latest = (await store.GetNavHistoryAsync(id, nextFriday, nextFriday)).Single();
        Assert.Equal(expected.Nav, latest.Nav);                          // the series simply continues
    }
}
