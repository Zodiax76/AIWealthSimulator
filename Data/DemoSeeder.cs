using System.Text;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Data;

/// <summary>
/// Fills the in-memory <see cref="DemoDataStore"/> with the same demo world as SQL Scripts/03_SeedDemoData.sql: two
/// admins and nine clients covering all four client types and all eight onboarding statuses. It works through the
/// store's own repository methods with the script's dates, so the demo data obeys the same rules as real use and
/// writes its own history (for example, the assisted correction of Kavita Mehta's date of birth, which Vikram confirms).
/// </summary>
public static class DemoSeeder
{
    public const string AdminPassword = "Admin@123";
    public const string ClientPassword = "Demo@1234";

    public static DemoDataStore CreateSeeded(IPasswordHasher<User> hasher, DateTime today)
    {
        var store = new DemoDataStore();
        SeedAsync(store, hasher, today).GetAwaiter().GetResult();   // the store is in memory, so nothing here really waits
        return store;
    }

    public static async Task SeedAsync(DemoDataStore db, IPasswordHasher<User> hasher, DateTime today)
    {
        var adminHash = hasher.HashPassword(new User(), AdminPassword);
        var clientHash = hasher.HashPassword(new User(), ClientPassword);
        var admin = db.AddAdmin("Operations Admin", "admin@aiwealth.local", "9800000001", adminHash, new DateTime(2025, 1, 1));
        var verifier = db.AddAdmin("KYC Verifier", "verifier@aiwealth.local", "9800000002", adminHash, new DateTime(2025, 1, 1));
        var schemeId = AddSchemes(db, today);
        await SeedPeopleAsync(db, today, admin, verifier, clientHash, schemeId);
    }

    /// <summary>The 12 fictional schemes and 15 fictional stocks, with their synthetic NAVs and prices up to <paramref name="today"/>. Returns scheme ids by code.</summary>
    public static Dictionary<string, int> AddSchemes(DemoDataStore db, DateTime today)
    {
        (string Code, string Name, string Category, string Asset, string Risk, decimal Er, decimal Min, string Exit, string Desc, decimal Start, decimal Ret, decimal Vol)[] schemes =
        [
            ("AIW-EQ-LC01", "Bluechip Index Fund - Direct Growth", "Large Cap", "Equity", "Very High", 0.20m, 500, "Nil", "Tracks a synthetic index of the 100 largest listed companies.", 180m, 12.00m, 16.00m),
            ("AIW-EQ-FC01", "Flexi Cap Fund - Direct Growth", "Flexi Cap", "Equity", "Very High", 0.65m, 500, "1% if redeemed within 1 year", "Invests across large, mid and small companies.", 60m, 13.50m, 18.00m),
            ("AIW-EQ-MC01", "Midcap 150 Index Fund - Direct Growth", "Mid Cap", "Equity", "Very High", 0.30m, 500, "Nil", "Tracks a synthetic index of 150 mid-sized companies.", 17m, 15.00m, 22.00m),
            ("AIW-EQ-SC01", "Small Cap Fund - Direct Growth", "Small Cap", "Equity", "Very High", 0.70m, 1000, "1% if redeemed within 1 year", "Invests in smaller companies; the most volatile scheme here.", 95m, 17.00m, 26.00m),
            ("AIW-EQ-ELSS", "Tax Saver (ELSS) Fund - Direct Growth", "ELSS", "Equity", "Very High", 0.75m, 500, "3-year lock-in", "Equity-linked savings scheme with a 3-year lock-in.", 80m, 13.00m, 18.00m),
            ("AIW-HY-BA01", "Balanced Advantage Fund - Direct Growth", "Balanced Advantage", "Hybrid", "High", 0.55m, 500, "Nil", "Moves between equity and debt as markets change.", 33m, 10.00m, 9.00m),
            ("AIW-HY-AR01", "Arbitrage Fund - Direct Growth", "Arbitrage", "Hybrid", "Low", 0.35m, 500, "0.25% within 30 days", "Low-risk hybrid that earns the cash-futures price gap.", 28m, 6.80m, 0.80m),
            ("AIW-DT-CB01", "Corporate Bond Fund - Direct Growth", "Corporate Bond", "Debt", "Moderate", 0.35m, 500, "Nil", "High-rated corporate bonds.", 28m, 7.50m, 2.50m),
            ("AIW-DT-GL01", "Gilt Fund - Direct Growth", "Gilt", "Debt", "Moderate", 0.45m, 500, "Nil", "Government securities; sensitive to interest rates.", 84m, 7.00m, 4.50m),
            ("AIW-DT-SD01", "Short Duration Fund - Direct Growth", "Short Duration", "Debt", "Low to Moderate", 0.40m, 500, "Nil", "Bonds maturing in 1 to 3 years.", 24m, 7.20m, 1.80m),
            ("AIW-GD-FOF1", "Gold ETF Fund of Fund - Direct Growth", "Gold FoF", "Gold", "High", 0.15m, 500, "Nil", "Invests in a synthetic gold ETF.", 22m, 9.00m, 14.00m),
            ("AIW-LQ-0001", "Liquid Fund - Direct Growth", "Liquid", "Liquid", "Low to Moderate", 0.15m, 500, "Graded, up to 7 days", "Very short-term money market; for parking cash.", 3400m, 6.50m, 0.30m),
        ];
        var schemeId = new Dictionary<string, int>();
        foreach (var s in schemes)
        {
            schemeId[s.Code] = db.AddScheme(new MutualFundScheme
            {
                SchemeCode = s.Code, SchemeName = s.Name, FundHouse = "Demo Mutual Fund", Category = s.Category, AssetClass = s.Asset, RiskLevel = s.Risk,
                ExpenseRatio = s.Er, MinInvestment = s.Min, MinSipAmount = s.Min, ExitLoad = s.Exit, Description = s.Desc,
                StartNav = s.Start, SimulatedReturnPercent = s.Ret, SimulatedVolatilityPercent = s.Vol,
            }, today);
        }
        // 15 fictional listed companies, as in 03_SeedDemoData.sql: bought by whole quantity, priced by the same formula.
        (string Code, string Name, string Sector, decimal Start, decimal Ret, decimal Vol, string Desc)[] stocks =
        [
            ("AIW-ST-IRON", "Ironbridge Steel (Demo)", "Metals", 145m, 12.00m, 30.00m, "Makes flat and long steel products."),
            ("AIW-ST-GRID", "Brightgrid Energy (Demo)", "Power", 210m, 10.00m, 20.00m, "Generates and distributes electricity."),
            ("AIW-ST-CODE", "Codewave Technologies (Demo)", "IT Services", 1480m, 14.00m, 24.00m, "Software services for overseas clients."),
            ("AIW-ST-HRBR", "Harbour Bank (Demo)", "Banking", 890m, 13.00m, 22.00m, "Private-sector retail and business bank."),
            ("AIW-ST-FRSH", "Dailyfresh Consumer (Demo)", "FMCG", 2350m, 11.00m, 16.00m, "Packaged foods and household products."),
            ("AIW-ST-CURE", "Curewell Pharma (Demo)", "Pharma", 640m, 12.00m, 21.00m, "Generic medicines for India and export."),
            ("AIW-ST-ROAD", "Roadstar Motors (Demo)", "Automobiles", 1120m, 15.00m, 27.00m, "Cars and two-wheelers."),
            ("AIW-ST-STON", "Stonebase Cement (Demo)", "Cement", 480m, 11.00m, 25.00m, "Cement plants across western India."),
            ("AIW-ST-SKYL", "Skylink Telecom (Demo)", "Telecom", 95m, 9.00m, 32.00m, "Mobile and broadband services."),
            ("AIW-ST-PURE", "Purechem Industries (Demo)", "Chemicals", 760m, 16.00m, 29.00m, "Specialty chemicals for industry."),
            ("AIW-ST-SUNF", "Sunfield Renewables (Demo)", "Renewables", 58m, 20.00m, 38.00m, "Solar and wind power projects."),
            ("AIW-ST-CART", "Cartwheel Retail (Demo)", "Retail", 330m, 14.00m, 26.00m, "Supermarkets and online grocery."),
            ("AIW-ST-BILD", "Buildright Infra (Demo)", "Infrastructure", 172m, 13.00m, 30.00m, "Roads, bridges and metro projects."),
            ("AIW-ST-SAFE", "Safeguard Insurance (Demo)", "Insurance", 540m, 12.00m, 20.00m, "Life and health insurance."),
            ("AIW-ST-SWFT", "Swiftmove Logistics (Demo)", "Logistics", 265m, 15.00m, 28.00m, "Warehousing and freight."),
        ];
        foreach (var s in stocks)
        {
            schemeId[s.Code] = db.AddScheme(new MutualFundScheme
            {
                SchemeCode = s.Code, SchemeName = s.Name, InstrumentType = InstrumentTypes.Stock, FundHouse = "Synthetic exchange (demo)", Category = s.Sector,
                AssetClass = "Equity", RiskLevel = "Very High", ExpenseRatio = 0, MinInvestment = 1, MinSipAmount = 0, ExitLoad = "None", Description = s.Desc,
                StartNav = s.Start, SimulatedReturnPercent = s.Ret, SimulatedVolatilityPercent = s.Vol,
            }, today);
        }
        return schemeId;
    }

    private static async Task SeedPeopleAsync(DemoDataStore db, DateTime today, int admin, int verifier, string clientHash, Dictionary<string, int> schemeId)
    {
        // ---------- helpers ----------
        async Task<(int User, int Client)> Register(string name, string email, string mobile, DateTime at) =>
            await db.RegisterClientAsync(new NewClientRegistration(name, email, mobile, clientHash, at));
        SectionEdit ByClient(int user, DateTime at, int clientId, bool first = false) =>
            new(user, EditorRoles.Client, at, StatusChange: first ? new StatusChange(clientId, OnboardingStatuses.NotStarted, OnboardingStatuses.InProgress, user, EditorRoles.Client, at) : null, ReachedStep: 7);
        Task Kyc(int c, int u, DateTime at, string type, string mode, string name, DateTime dob, string gender, string? pan) =>
            db.SaveKycAsync(c, new KycUpdate(type, mode, new ClientHolder { HolderRole = HolderRoles.Primary, FullName = name, DateOfBirth = dob, Gender = gender, PanDemo = pan },
                OnboardingRequirements.SectionApplies(type)), ByClient(u, at, c, first: true));
        Task Personal(int c, int u, DateTime at, string father, string occupation, string income, string? line1, string? line2, string? city, string? state, string? pin, string tax = "India") =>
            db.SavePersonalAsync(c, new ClientPersonalDetails
            {
                FatherOrSpouseName = father, Occupation = occupation, AnnualIncomeBand = income, AddressLine1 = line1, AddressLine2 = line2,
                City = city, State = state, Pincode = pin, TaxResidency = tax,
            }, ByClient(u, at, c));
        Task Holder(int c, int u, DateTime at, string role, string name, DateTime dob, string gender, string pan, string relationship, string? mobile = null, string? email = null) =>
            db.SaveHolderAsync(c, new ClientHolder
            {
                HolderRole = role, FullName = name, DateOfBirth = dob, Gender = gender, PanDemo = pan, RelationshipToPrimary = relationship, Mobile = mobile, Email = email,
            }, ByClient(u, at, c));
        Task Nominee(int c, int u, DateTime at, string name, string relationship, DateTime dob, decimal share, string? guardian = null) =>
            db.SaveNomineeAsync(c, new Nominee { FullName = name, Relationship = relationship, DateOfBirth = dob, SharePercent = share, GuardianName = guardian }, ByClient(u, at, c));
        Task Bank(int c, int u, DateTime at, string holder, string bank, string last4, string ifsc, string type) =>
            db.SaveBankAsync(c, new BankDetails { AccountHolderName = holder, BankName = bank, AccountNumberLast4 = last4, Ifsc = ifsc, AccountType = type }, ByClient(u, at, c));
        async Task Docs(int c, int u, DateTime at, string owner, params string[] types)
        {
            foreach (var (type, i) in types.Select((t, i) => (t, i)))
                await db.AddDocumentAsync(c, new NewDocument(type, type.ToLowerInvariant() + ".pdf", "application/pdf", SamplePdf($"{owner} - {DocumentTypes.Label(type).ToLowerInvariant()}")),
                    ByClient(u, at.AddMinutes(i), c));
        }
        Task Move(int c, string from, string to, int actor, string role, DateTime at, string? remarks = null) =>
            db.ChangeStatusAsync(new StatusChange(c, from, to, actor, role, at, remarks));
        async Task VerifyAll(int c, string type, int by, DateTime at)
        {
            var profile = (await db.GetProfileAsync(c))!;
            foreach (var d in profile.Documents)
                await db.ReviewDocumentAsync(new DocumentReviewUpdate(c, d.DocumentId, DocumentReviewStatuses.Accepted, null, by, at));
            foreach (var s in OnboardingRequirements.ApplicableSections(type))
                if (profile.Section(s).ReviewStatus != ReviewStatuses.Verified)
                    await db.ReviewSectionAsync(new SectionReviewUpdate(c, s, ReviewStatuses.Verified, null, by, at));
        }
        async Task<ClientDocument> Doc(int c, string type) => (await db.GetProfileAsync(c))!.Document(type)!;

        // ---------- 1. Priya Sharma: Individual, InvestmentReady, invested ----------
        var t = new DateTime(2025, 2, 20, 9, 0, 0);
        var (priyaU, priya) = await Register("Priya Sharma", "demo@aiwealth.local", "9876543210", t);
        await Kyc(priya, priyaU, t.AddMinutes(10), ClientTypes.Individual, HoldingModes.Single, "Priya Sharma", new(1989, 3, 14), "Female", "AKPPS4821L");
        await Personal(priya, priyaU, t.AddMinutes(15), "Rakesh Sharma", "Salaried", "15-25 Lakh", "12, Lake View Apartments", "Baner", "Pune", "Maharashtra", "411045");
        await Nominee(priya, priyaU, t.AddMinutes(20), "Meera Sharma", "Mother", new(1962, 7, 2), 60);
        await Nominee(priya, priyaU, t.AddMinutes(21), "Isha Sharma", "Daughter", new(2016, 5, 18), 40, "Priya Sharma");
        await Bank(priya, priyaU, t.AddMinutes(25), "Priya Sharma", "Demo Bank of India", "6604", "DEMO0001234", BankAccountTypes.Savings);
        await Docs(priya, priyaU, t.AddMinutes(30), "Priya Sharma", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph);
        await Move(priya, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, priyaU, EditorRoles.Client, t.AddMinutes(40));
        await Move(priya, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, verifier, EditorRoles.Admin, new(2025, 2, 21, 10, 0, 0));
        await VerifyAll(priya, ClientTypes.Individual, verifier, new(2025, 2, 21, 10, 30, 0));
        await Move(priya, OnboardingStatuses.VerificationInProgress, OnboardingStatuses.Verified, verifier, EditorRoles.Admin, new(2025, 2, 21, 11, 0, 0), "All sections verified.");
        await Move(priya, OnboardingStatuses.Verified, OnboardingStatuses.InvestmentReady, admin, EditorRoles.Admin, new(2025, 2, 21, 11, 30, 0), "All sections verified; documents match.");
        await db.SaveRiskProfileAsync(priya, RiskProfiles.Balanced, 12, t);

        // ---------- 2. Rahul Kulkarni: Individual, submitted, waiting for review ----------
        t = new DateTime(2026, 9, 22, 14, 0, 0);
        var (rahulU, rahul) = await Register("Rahul Kulkarni", "rahul@aiwealth.local", "9123456780", t);
        await Kyc(rahul, rahulU, t.AddMinutes(5), ClientTypes.Individual, HoldingModes.Single, "Rahul Kulkarni", new(1995, 8, 21), "Male", "BMRPK7310Q");
        await Personal(rahul, rahulU, t.AddMinutes(10), "Suresh Kulkarni", "SelfEmployed", "25-50 Lakh", "Flat 7B, Lotus Residency", "Indiranagar", "Bengaluru", "Karnataka", "560038");
        await Nominee(rahul, rahulU, t.AddMinutes(15), "Sneha Kulkarni", "Spouse", new(1996, 1, 30), 100);
        await Bank(rahul, rahulU, t.AddMinutes(20), "Rahul Kulkarni", "Demo Bank of India", "0917", "DEMO0005678", BankAccountTypes.Savings);
        await Docs(rahul, rahulU, t.AddMinutes(25), "Rahul Kulkarni", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph);
        await Move(rahul, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, rahulU, EditorRoles.Client, t.AddMinutes(35));

        // ---------- 3. Anita Desai: Individual, in progress, stuck at the bank step ----------
        t = new DateTime(2026, 9, 24, 18, 30, 0);
        var (anitaU, anita) = await Register("Anita Desai", "anita@aiwealth.local", "9988776655", t);
        await Kyc(anita, anitaU, t.AddMinutes(5), ClientTypes.Individual, HoldingModes.Single, "Anita Desai", new(1978, 12, 5), "Female", "CQDPD2206M");
        await Personal(anita, anitaU, t.AddMinutes(15), "Mahesh Desai", "Business", "Above 50 Lakh", "3, Sunrise Bungalows", "Satellite", "Ahmedabad", "Gujarat", "380015");
        await Nominee(anita, anitaU, t.AddMinutes(25), "Kiran Desai", "Son", new(2003, 3, 9), 100);
        await db.AddActivityAsync(new AdminActivity { AdminUserId = admin, ClientId = anita, Action = AdminActions.Note, CreatedAt = new(2026, 9, 25, 11, 0, 0),
            Details = "Called the client on 25 Sep: she will share her bank details by email and asked us to fill them in." });

        // ---------- 4. Vikram and Kavita Mehta: Joint, verification in progress ----------
        t = new DateTime(2026, 9, 18, 11, 0, 0);
        var (vikramU, vikram) = await Register("Vikram Mehta", "vikram@aiwealth.local", "9822012345", t);
        await Kyc(vikram, vikramU, t.AddMinutes(5), ClientTypes.Joint, HoldingModes.AnyoneOrSurvivor, "Vikram Mehta", new(1981, 4, 2), "Male", "AGHPM3344K");
        await Personal(vikram, vikramU, t.AddMinutes(15), "Anil Mehta", "Salaried", "25-50 Lakh", "B-404, Palm Grove", "Andheri West", "Mumbai", "Maharashtra", "400053");
        // Kavita's year of birth was mistyped as 1948; operations corrects it below.
        await Holder(vikram, vikramU, t.AddMinutes(18), HolderRoles.Second, "Kavita Mehta", new(1948, 11, 19), "Female", "AGHPM7788L", "Spouse", "9822054321", "kavita.mehta@example.com");
        await Nominee(vikram, vikramU, t.AddMinutes(20), "Riya Mehta", "Daughter", new(2012, 2, 14), 100, "Kavita Mehta");
        await Bank(vikram, vikramU, t.AddMinutes(25), "Vikram Mehta", "Sample Co-op Bank", "3321", "SMPL0004411", BankAccountTypes.Savings);
        await Docs(vikram, vikramU, t.AddMinutes(30), "Vikram Mehta", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph, DocumentTypes.JointHolderIdentityProof);
        await Move(vikram, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, vikramU, EditorRoles.Client, t.AddMinutes(40));
        await Move(vikram, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, verifier, EditorRoles.Admin, new(2026, 9, 19, 9, 0, 0));
        foreach (var s in new[] { Sections.Registration, Sections.Kyc, Sections.Personal, Sections.Nominees })
            await db.ReviewSectionAsync(new SectionReviewUpdate(vikram, s, ReviewStatuses.Verified, null, verifier, new(2026, 9, 19, 9, 30, 0)));
        await db.ReviewDocumentAsync(new DocumentReviewUpdate(vikram, (await Doc(vikram, DocumentTypes.IdentityProof)).DocumentId, DocumentReviewStatuses.Accepted, null, verifier, new(2026, 9, 19, 9, 35, 0)));
        await db.ReviewDocumentAsync(new DocumentReviewUpdate(vikram, (await Doc(vikram, DocumentTypes.AddressProof)).DocumentId, DocumentReviewStatuses.Accepted, null, verifier, new(2026, 9, 19, 9, 36, 0)));
        var reason = "Kavita's date of birth was entered as 1948; the client confirmed 1984 by phone.";
        var at = new DateTime(2026, 9, 19, 10, 0, 0);
        await db.SaveHolderAsync(vikram, new ClientHolder
        {
            HolderRole = HolderRoles.Second, FullName = "Kavita Mehta", DateOfBirth = new(1984, 11, 19), Gender = "Female", PanDemo = "AGHPM7788L",
            RelationshipToPrimary = "Spouse", Mobile = "9822054321", Email = "kavita.mehta@example.com",
        }, new SectionEdit(admin, EditorRoles.Admin, at, new AssistanceBatch(Guid.NewGuid(), reason, true, [new FieldChange("Second holder: date of birth", "19-11-1948", "19-11-1984")])));
        var batch = (await db.GetAssistanceAsync(vikram))[0].BatchId;
        await db.RespondToAssistanceAsync(new AssistanceResponse(vikram, batch, true, "Yes, 1984 is correct.", vikramU, new(2026, 9, 19, 12, 15, 0)));

        // ---------- 5. Arjun Nair: NRE/NRO, changes requested ----------
        t = new DateTime(2026, 9, 15, 6, 30, 0);
        var (arjunU, arjun) = await Register("Arjun Nair", "arjun@aiwealth.local", "9745011223", t);
        await Kyc(arjun, arjunU, t.AddMinutes(5), ClientTypes.Nri, HoldingModes.Single, "Arjun Nair", new(1990, 1, 27), "Male", "DNKPN4410J");
        await Personal(arjun, arjunU, t.AddMinutes(15), "Gopinath Nair", "Salaried", "Above 50 Lakh", null, null, null, null, null, "Abroad");
        await db.SaveNriAsync(arjun, new ClientNriDetails { NriAccountType = "NRE", CountryOfResidence = "United Arab Emirates", OverseasAddress = "Marina Heights, Dubai Marina", OverseasCity = "Dubai", PassportNumberDemo = "Z1234567" },
            ByClient(arjunU, t.AddMinutes(20), arjun));
        await Nominee(arjun, arjunU, t.AddMinutes(25), "Gopinath Nair", "Father", new(1958, 10, 1), 100);
        await Bank(arjun, arjunU, t.AddMinutes(30), "Arjun Nair", "Demo Bank of India", "7788", "DEMO0009900", BankAccountTypes.Nre);
        await Docs(arjun, arjunU, t.AddMinutes(35), "Arjun Nair", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph, DocumentTypes.PassportCopy, DocumentTypes.OverseasAddressProof);
        await Move(arjun, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, arjunU, EditorRoles.Client, t.AddMinutes(45));
        await Move(arjun, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, verifier, EditorRoles.Admin, new(2026, 9, 16, 8, 0, 0));
        foreach (var s in new[] { Sections.Registration, Sections.Kyc, Sections.Personal, Sections.Nominees, Sections.Bank })
            await db.ReviewSectionAsync(new SectionReviewUpdate(arjun, s, ReviewStatuses.Verified, null, verifier, new(2026, 9, 16, 8, 30, 0)));
        foreach (var d in new[] { DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph, DocumentTypes.OverseasAddressProof })
            await db.ReviewDocumentAsync(new DocumentReviewUpdate(arjun, (await Doc(arjun, d)).DocumentId, DocumentReviewStatuses.Accepted, null, verifier, new(2026, 9, 16, 8, 40, 0)));
        await db.ReviewSectionAsync(new SectionReviewUpdate(arjun, Sections.Nri, ReviewStatuses.ChangesRequired, "Please add the building or villa number to your overseas address.", verifier, new(2026, 9, 16, 8, 45, 0)));
        const string blurred = "The passport copy is blurred. Please upload a clear scan of the photo page.";
        await db.ReviewDocumentAsync(new DocumentReviewUpdate(arjun, (await Doc(arjun, DocumentTypes.PassportCopy)).DocumentId, DocumentReviewStatuses.Rejected, blurred, verifier, new(2026, 9, 16, 8, 50, 0)));
        await db.ReviewSectionAsync(new SectionReviewUpdate(arjun, Sections.Documents, ReviewStatuses.ChangesRequired, "Passport copy: " + blurred, verifier, new(2026, 9, 16, 8, 50, 0)));
        await Move(arjun, OnboardingStatuses.VerificationInProgress, OnboardingStatuses.ChangesRequested, verifier, EditorRoles.Admin, new(2026, 9, 16, 9, 0, 0), "2 corrections needed: NRE/NRO details and the passport copy.");
        await db.AddActivityAsync(new AdminActivity { AdminUserId = verifier, ClientId = arjun, Action = AdminActions.Note, CreatedAt = new(2026, 9, 16, 9, 5, 0),
            Details = "Everything else checks out. Waiting for a clear passport copy." });

        // ---------- 6. Aarav Iyer (minor), guardian Lakshmi Iyer: verified, not yet investment-ready ----------
        t = new DateTime(2026, 9, 10, 12, 0, 0);
        var (lakshmiU, aarav) = await Register("Lakshmi Iyer", "lakshmi@aiwealth.local", "9840098765", t);
        await Kyc(aarav, lakshmiU, t.AddMinutes(5), ClientTypes.Minor, HoldingModes.Single, "Aarav Iyer", new(2014, 6, 10), "Male", null);
        await Holder(aarav, lakshmiU, t.AddMinutes(10), HolderRoles.Guardian, "Lakshmi Iyer", new(1984, 8, 30), "Female", "BLKPI5530R", "Mother", "9840098765", "lakshmi@aiwealth.local");
        await Personal(aarav, lakshmiU, t.AddMinutes(15), "Ravi Iyer", "Student", "Below 5 Lakh", "22, Temple Street", "Mylapore", "Chennai", "Tamil Nadu", "600004");
        await Bank(aarav, lakshmiU, t.AddMinutes(20), "Aarav Iyer", "Sample Co-op Bank", "1450", "SMPL0002020", BankAccountTypes.Savings);
        await Docs(aarav, lakshmiU, t.AddMinutes(25), "Aarav Iyer", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph, DocumentTypes.MinorAgeProof, DocumentTypes.GuardianIdentityProof);
        await Move(aarav, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, lakshmiU, EditorRoles.Client, t.AddMinutes(40));
        await Move(aarav, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, verifier, EditorRoles.Admin, new(2026, 9, 12, 14, 0, 0));
        await VerifyAll(aarav, ClientTypes.Minor, verifier, new(2026, 9, 12, 14, 30, 0));
        await Move(aarav, OnboardingStatuses.VerificationInProgress, OnboardingStatuses.Verified, verifier, EditorRoles.Admin, new(2026, 9, 12, 15, 0, 0), "Minor and guardian documents verified.");

        // ---------- 7. Sneha Patil: registered only ----------
        await Register("Sneha Patil", "sneha@aiwealth.local", "9765432109", new(2026, 9, 25, 16, 45, 0));

        // ---------- 8. Farhan Qureshi: Individual, rejected ----------
        t = new DateTime(2026, 9, 5, 10, 0, 0);
        var (farhanU, farhan) = await Register("Farhan Qureshi", "farhan@aiwealth.local", "9870011122", t);
        await Kyc(farhan, farhanU, t.AddMinutes(5), ClientTypes.Individual, HoldingModes.Single, "Farhan Qureshi", new(1992, 5, 15), "Male", "EQRPQ9021A");
        await Personal(farhan, farhanU, t.AddMinutes(15), "Imran Qureshi", "Salaried", "5-15 Lakh", "9, Rose Villa", "Banjara Hills", "Hyderabad", "Telangana", "500034");
        await db.SetNomineeDecisionAsync(farhan, NomineeDecisions.OptOut, ByClient(farhanU, t.AddMinutes(18), farhan));
        await Bank(farhan, farhanU, t.AddMinutes(20), "Farhan Qureshi", "Demo Bank of India", "5012", "DEMO0003344", BankAccountTypes.Savings);
        await Docs(farhan, farhanU, t.AddMinutes(25), "Farhan Qureshi", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph);
        await Move(farhan, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, farhanU, EditorRoles.Client, t.AddMinutes(40));
        await Move(farhan, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, admin, EditorRoles.Admin, new(2026, 9, 7, 11, 30, 0));
        await db.ReviewDocumentAsync(new DocumentReviewUpdate(farhan, (await Doc(farhan, DocumentTypes.IdentityProof)).DocumentId, DocumentReviewStatuses.Rejected,
            "The name on the document does not match the application.", admin, new(2026, 9, 7, 11, 45, 0)));
        await db.ReviewSectionAsync(new SectionReviewUpdate(farhan, Sections.Documents, ReviewStatuses.ChangesRequired, "The identity document belongs to a different person.", admin, new(2026, 9, 7, 11, 50, 0)));
        await Move(farhan, OnboardingStatuses.VerificationInProgress, OnboardingStatuses.Rejected, admin, EditorRoles.Admin, new(2026, 9, 7, 12, 0, 0),
            "The identity document belongs to a different person. Please register again with your own documents.");

        // ---------- 9. Rohan and Meera Kapoor: Joint, InvestmentReady, invested ----------
        t = new DateTime(2025, 9, 15, 10, 0, 0);
        var (rohanU, rohan) = await Register("Rohan Kapoor", "rohan@aiwealth.local", "9811122233", t);
        await Kyc(rohan, rohanU, t.AddMinutes(5), ClientTypes.Joint, HoldingModes.Jointly, "Rohan Kapoor", new(1986, 2, 11), "Male", "AKLPK6612H");
        await Holder(rohan, rohanU, t.AddMinutes(10), HolderRoles.Second, "Meera Kapoor", new(1988, 9, 23), "Female", "AKLPK6613J", "Spouse", "9811199988");
        await Personal(rohan, rohanU, t.AddMinutes(15), "Vinod Kapoor", "Professional", "Above 50 Lakh", "C-12, Green Park", "Hauz Khas", "New Delhi", "Delhi", "110016");
        await Nominee(rohan, rohanU, t.AddMinutes(20), "Kabir Kapoor", "Son", new(2015, 7, 7), 100, "Rohan Kapoor");
        await Bank(rohan, rohanU, t.AddMinutes(25), "Rohan Kapoor", "Sample Co-op Bank", "8080", "SMPL0007070", BankAccountTypes.Savings);
        await Docs(rohan, rohanU, t.AddMinutes(30), "Rohan Kapoor", DocumentTypes.IdentityProof, DocumentTypes.AddressProof, DocumentTypes.Photograph, DocumentTypes.JointHolderIdentityProof);
        await Move(rohan, OnboardingStatuses.InProgress, OnboardingStatuses.SubmittedForVerification, rohanU, EditorRoles.Client, t.AddMinutes(40));
        await Move(rohan, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, verifier, EditorRoles.Admin, new(2025, 9, 16, 11, 0, 0));
        await VerifyAll(rohan, ClientTypes.Joint, verifier, new(2025, 9, 16, 11, 30, 0));
        await Move(rohan, OnboardingStatuses.VerificationInProgress, OnboardingStatuses.Verified, verifier, EditorRoles.Admin, new(2025, 9, 16, 12, 0, 0));
        await Move(rohan, OnboardingStatuses.Verified, OnboardingStatuses.InvestmentReady, admin, EditorRoles.Admin, new(2025, 9, 16, 12, 30, 0), "Joint account verified for both holders.");
        await db.SaveRiskProfileAsync(rohan, RiskProfiles.Growth, 15, t);

        // ---------- the ledger: lump sums, one redemption and monthly SIPs, in date order ----------
        var priyaFlexi = await db.CreateSipPlanAsync(new SipPlan { ClientId = priya, SchemeId = schemeId["AIW-EQ-FC01"], MonthlyAmount = 10000, DayOfMonth = 5, StartDate = new(2025, 3, 5), CreatedAt = new(2025, 3, 1, 10, 0, 0) });
        var priyaBond = await db.CreateSipPlanAsync(new SipPlan { ClientId = priya, SchemeId = schemeId["AIW-DT-CB01"], MonthlyAmount = 5000, DayOfMonth = 10, StartDate = new(2025, 6, 10), CreatedAt = new(2025, 6, 1, 10, 0, 0) });
        var rohanIndex = await db.CreateSipPlanAsync(new SipPlan { ClientId = rohan, SchemeId = schemeId["AIW-EQ-LC01"], MonthlyAmount = 15000, DayOfMonth = 1, StartDate = new(2025, 10, 1), CreatedAt = new(2025, 9, 20, 10, 0, 0) });

        List<TradeRequest> trades =
        [
            new(priya, schemeId["AIW-EQ-LC01"], TransactionTypes.Purchase, 85000, new(2025, 3, 3, 10, 0, 0)),
            new(priya, schemeId["AIW-DT-CB01"], TransactionTypes.Purchase, 100000, new(2025, 3, 3, 10, 5, 0)),
            new(priya, schemeId["AIW-GD-FOF1"], TransactionTypes.Purchase, 28000, new(2025, 8, 12, 11, 0, 0)),
            new(priya, schemeId["AIW-LQ-0001"], TransactionTypes.Purchase, 60000, new(2026, 1, 15, 16, 0, 0)),
            new(priya, schemeId["AIW-LQ-0001"], TransactionTypes.Redemption, 20000, new(2026, 7, 1, 12, 0, 0)),
            new(rohan, schemeId["AIW-HY-BA01"], TransactionTypes.Purchase, 200000, new(2025, 10, 3, 10, 0, 0)),
            new(rohan, schemeId["AIW-DT-GL01"], TransactionTypes.Purchase, 100000, new(2026, 2, 2, 10, 0, 0)),
        ];
        var sipEnd = new DateTime(2026, 9, 25);
        foreach (var (client, plan, scheme, amount, start) in new[]
                 {
                     (priya, priyaFlexi, "AIW-EQ-FC01", 10000m, new DateTime(2025, 3, 5)),
                     (priya, priyaBond, "AIW-DT-CB01", 5000m, new DateTime(2025, 6, 10)),
                     (rohan, rohanIndex, "AIW-EQ-LC01", 15000m, new DateTime(2025, 10, 1)),
                 })
            for (var d = start; d <= sipEnd && d <= today; d = d.AddMonths(1))
                trades.Add(new TradeRequest(client, schemeId[scheme], TransactionTypes.Sip, amount, d.AddHours(9), SipPlanId: plan));

        foreach (var trade in trades.Where(x => x.At.Date <= today).OrderBy(x => x.At))
            await db.ExecuteTradeAsync(trade);

        // ---------- goals for the planner ----------
        await db.SaveGoalAsync(new Goal { ClientId = priya, Name = "Retire at 55", TargetAmountToday = 15_000_000, TargetYear = 2044, InflationPercent = 6, MonthlySip = 40_000, StepUpPercent = 10, EarmarkPercent = 70, CreatedAt = new(2025, 3, 1, 10, 0, 0) });
        await db.SaveGoalAsync(new Goal { ClientId = priya, Name = "Daughter's engineering degree", TargetAmountToday = 2_500_000, TargetYear = 2038, InflationPercent = 8, MonthlySip = 20_000, StepUpPercent = 10, EarmarkPercent = 30, CreatedAt = new(2025, 3, 1, 10, 5, 0) });
        await db.SaveGoalAsync(new Goal { ClientId = rohan, Name = "Home down payment", TargetAmountToday = 3_000_000, TargetYear = 2031, InflationPercent = 6, MonthlySip = 30_000, StepUpPercent = 5, EarmarkPercent = 100, CreatedAt = new(2025, 9, 20, 10, 0, 0) });
    }

    /// <summary>A tiny one-page PDF that says it is a synthetic sample (the same text as the SQL seed's documents).</summary>
    public static byte[] SamplePdf(string label)
    {
        var safe = new string(label.Where(c => c is >= ' ' and <= '~' and not ('(' or ')' or '\\')).ToArray());
        var pdf = "%PDF-1.4\n" +
                  "1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                  "2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n" +
                  "3 0 obj<</Type/Page/MediaBox[0 0 420 200]/Parent 2 0 R/Resources<</Font<</F1 4 0 R>>>>/Contents 5 0 R>>endobj\n" +
                  "4 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj\n" +
                  "5 0 obj<</Length 150>>stream\n" +
                  $"BT /F1 16 Tf 24 140 Td (SAMPLE DOCUMENT - SYNTHETIC DEMO DATA) Tj 0 -32 Td /F1 12 Tf ({safe}) Tj 0 -24 Td (AI Wealth Simulator - not a real KYC document) Tj ET\n" +
                  "endstream endobj\ntrailer<</Root 1 0 R>>\n%%EOF";
        return Encoding.ASCII.GetBytes(pdf);
    }
}
