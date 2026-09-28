using System.Text;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using static AIWealthSimulator.Tests.TestWorld;

namespace AIWealthSimulator.Tests;

/// <summary>
/// The whole workflow of the brief, through the real services, written once and run twice: against the in-memory
/// store and against SQL Server (ADO.NET repositories on a throwaway database). If the two ever behave differently,
/// one of these fails.
/// </summary>
public abstract class WorkflowContract
{
    protected abstract Stores NewStores();
    protected virtual void SkipIfUnavailable() { }

    private TestWorld World()
    {
        SkipIfUnavailable();
        return new TestWorld(NewStores());
    }

    // ---------------- registration and sign-in ----------------

    [SkippableFact]
    public async Task Registration_creates_the_login_account_onboarding_and_section_rows()
    {
        var w = World();
        var result = await w.Auth.RegisterAsync(new RegistrationViewModel { FullName = "Sneha Patil", Email = $"sneha{Next()}@test.local", Mobile = "9765432109", Password = "Demo@1234", ConfirmPassword = "Demo@1234" });

        Assert.True(result.Succeeded, result.Error);
        var p = await w.ProfileAsync(result.ClientId!.Value);
        Assert.Matches("^AIW[0-9]{6}$", p.Client.DemoUcc);
        Assert.Equal(OnboardingStatuses.NotStarted, p.Onboarding.Status);
        Assert.Equal(9, p.Sections.Count);
        Assert.Equal(3, p.Sections.Values.Count(s => s.ReviewStatus == ReviewStatuses.NotApplicable));
        Assert.NotEqual("Demo@1234", (await w.S.Users.GetByIdAsync(result.User!.UserId))!.PasswordHash);   // hashed, never stored as typed
    }

    [SkippableFact]
    public async Task The_same_email_cannot_register_twice()
    {
        var w = World();
        var email = $"twice{Next()}@test.local";
        RegistrationViewModel Form() => new() { FullName = "Rahul Kulkarni", Email = email, Mobile = "9123456780", Password = "Demo@1234", ConfirmPassword = "Demo@1234" };

        Assert.True((await w.Auth.RegisterAsync(Form())).Succeeded);
        var second = await w.Auth.RegisterAsync(Form());

        Assert.False(second.Succeeded);
        Assert.Contains("already exists", second.Error);
    }

    [SkippableFact]
    public async Task Each_login_page_accepts_only_its_own_role_with_the_same_message_as_a_wrong_password()
    {
        var w = World();
        var email = $"role{Next()}@test.local";
        await w.Auth.RegisterAsync(new RegistrationViewModel { FullName = "Priya Sharma", Email = email, Mobile = "9876543210", Password = "Demo@1234", ConfirmPassword = "Demo@1234" });

        var asClient = await w.Auth.SignInAsync(email, "Demo@1234", Roles.Client);
        var asAdmin = await w.Auth.SignInAsync(email, "Demo@1234", Roles.Admin);
        var wrong = await w.Auth.SignInAsync(email, "nope", Roles.Client);

        Assert.True(asClient.Succeeded);
        Assert.NotNull(asClient.ClientId);
        Assert.False(asAdmin.Succeeded);
        Assert.Equal(wrong.Error, asAdmin.Error);
    }

    [SkippableFact]
    public async Task Five_wrong_passwords_lock_the_account_even_against_the_right_one()
    {
        var w = World();
        var email = $"lock{Next()}@test.local";
        await w.Auth.RegisterAsync(new RegistrationViewModel { FullName = "Priya Sharma", Email = email, Mobile = "9876543210", Password = "Demo@1234", ConfirmPassword = "Demo@1234" });

        for (var i = 0; i < AuthenticationService.MaxFailedAttempts; i++) await w.Auth.SignInAsync(email, "wrong", Roles.Client);
        var right = await w.Auth.SignInAsync(email, "Demo@1234", Roles.Client);

        Assert.False(right.Succeeded);
        Assert.Contains("Too many wrong passwords", right.Error);
    }

    // ---------------- client onboarding ----------------

    [SkippableTheory]
    [InlineData(ClientTypes.Individual)]
    [InlineData(ClientTypes.Joint)]
    [InlineData(ClientTypes.Nri)]
    [InlineData(ClientTypes.Minor)]
    public async Task Every_client_type_can_complete_onboarding_and_submit(string type)
    {
        var w = World();
        var (userId, clientId) = await w.CompleteOnboardingAsync(type);
        var before = await w.ProfileAsync(clientId);

        Assert.True(w.Onboarding.Readiness(before).AllSectionsComplete, string.Join("; ", w.Onboarding.Readiness(before).Unmet.Select(c => c.Detail)));
        Ok(await w.Onboarding.SubmitAsync(clientId, userId));
        var after = await w.ProfileAsync(clientId);
        Assert.Equal(OnboardingStatuses.SubmittedForVerification, after.Onboarding.Status);
        Assert.NotNull(after.Onboarding.SubmittedAt);
        Assert.Equal(7, after.Onboarding.CurrentStep);
    }

    [SkippableFact]
    public async Task A_PAN_can_be_the_primary_holder_of_only_one_account()
    {
        var w = World();
        var pan = NewPan();
        var (u1, c1) = await w.RegisterAsync();
        var (u2, c2) = await w.RegisterAsync();

        Ok(await w.Onboarding.SaveKycAsync(c1, Kyc(pan: pan), Editor.Client(u1)));
        Fails(await w.Onboarding.SaveKycAsync(c2, Kyc(pan: pan), Editor.Client(u2)), "already registered");
    }

    [SkippableFact]
    public async Task Changing_the_client_type_removes_details_that_no_longer_apply()
    {
        var w = World();
        var (userId, clientId) = await w.CompleteOnboardingAsync(ClientTypes.Joint);
        Assert.Single((await w.ProfileAsync(clientId)).JointHolders);

        Ok(await w.Onboarding.SaveKycAsync(clientId, Kyc(ClientTypes.Individual), Editor.Client(userId)));

        var p = await w.ProfileAsync(clientId);
        Assert.Empty(p.JointHolders);
        Assert.Equal(ReviewStatuses.NotApplicable, p.Section(Sections.JointHolders).ReviewStatus);
    }

    [SkippableFact]
    public async Task A_client_cannot_change_details_while_operations_is_reviewing_them()
    {
        var w = World();
        var (userId, clientId) = await w.SubmittedAsync();

        Fails(await w.Onboarding.SaveBankAsync(clientId, Bank(), Editor.Client(userId)), "with operations");
    }

    [SkippableFact]
    public async Task A_new_document_replaces_the_old_one_and_only_its_owner_can_download_it()
    {
        var w = World();
        var (userId, clientId) = await w.CompleteOnboardingAsync();
        var (_, otherClient) = await w.RegisterAsync();
        var first = (await w.ProfileAsync(clientId)).Document(DocumentTypes.IdentityProof)!;

        Ok(await w.Onboarding.UploadDocumentAsync(clientId, DocumentTypes.IdentityProof, "new-id.pdf", DemoSeeder.SamplePdf("new"), Editor.Client(userId)));

        var current = (await w.ProfileAsync(clientId)).Document(DocumentTypes.IdentityProof)!;
        Assert.NotEqual(first.DocumentId, current.DocumentId);
        Assert.Equal("new-id.pdf", current.OriginalFileName);
        Assert.NotNull(await w.S.Clients.GetDocumentFileAsync(clientId, current.DocumentId));
        Assert.Null(await w.S.Clients.GetDocumentFileAsync(otherClient, current.DocumentId));
    }

    // ---------------- admin-assisted onboarding (brief §9) ----------------

    [SkippableFact]
    public async Task An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin()
    {
        var w = World();
        var (_, clientId) = await w.RegisterAsync("Anita Desai");

        Ok(await w.Onboarding.SaveKycAsync(clientId, Kyc(name: "Anita Desai"), w.Assist("The client shared her KYC by email.")));
        var bank = Bank();
        bank.AccountNumber = bank.ConfirmAccountNumber = "99990000123456";
        Ok(await w.Onboarding.SaveBankAsync(clientId, bank, w.Assist("Filled in from the cancelled cheque she emailed.")));

        var p = await w.ProfileAsync(clientId);
        Assert.Equal(OnboardingStatuses.InProgress, p.Onboarding.Status);   // an assisted first edit starts onboarding
        Assert.Equal(EditorRoles.Admin, p.Section(Sections.Bank).LastEditedByRole);
        Assert.Equal(EditorRoles.Admin, p.Bank!.EnteredByRole);
        var log = await w.S.Onboarding.GetAssistanceAsync(clientId);
        var account = Assert.Single(log, e => e.FieldName == "Account number");
        Assert.Null(account.OldValue);
        Assert.Equal("XXXXXX3456", account.NewValue);   // masked, never the full number
        Assert.Equal("Filled in from the cancelled cheque she emailed.", account.Reason);
        Assert.Equal("Test Admin", account.AdminName);
        Assert.Contains(await w.S.Onboarding.GetHistoryAsync(clientId), e => e.EventType == HistoryEvents.AssistedEdit && e.SectionCode == Sections.Bank);
    }

    [SkippableFact]
    public async Task An_assisted_edit_needs_a_reason_and_must_change_something()
    {
        var w = World();
        var (_, clientId) = await w.CompleteOnboardingAsync();

        Fails(await w.Onboarding.SaveBankAsync(clientId, Bank(), Editor.Admin(w.AdminId, "", false)), "reason");
        Fails(await w.Onboarding.SaveBankAsync(clientId, Bank(), w.Assist()), "Nothing was changed");
    }

    [SkippableFact]
    public async Task A_change_waiting_for_the_clients_confirmation_cannot_be_verified_until_confirmed()
    {
        var w = World();
        var (userId, clientId) = await w.SubmittedAsync(ClientTypes.Joint);
        var fixedHolder = JointHolder((await w.ProfileAsync(clientId)).JointHolders.Single().PanDemo);
        fixedHolder.DateOfBirth = new DateTime(1985, 1, 1);

        Ok(await w.Onboarding.SaveHolderAsync(clientId, fixedHolder, w.Assist("The client confirmed the year by phone.", confirm: true)));
        Fails(await w.Verification.ReviewSectionAsync(clientId, Sections.JointHolders, true, null, w.AdminId), "hasn't confirmed");

        var batch = (await w.S.Onboarding.GetAssistanceAsync(clientId)).First().BatchId;
        Ok(await w.Onboarding.RespondToAssistanceAsync(clientId, batch, true, null, userId));
        Ok(await w.Verification.ReviewSectionAsync(clientId, Sections.JointHolders, true, null, w.AdminId));
        Assert.Equal("Confirmed", (await w.S.Onboarding.GetAssistanceAsync(clientId)).First().ClientResponse);
    }

    [SkippableFact]
    public async Task A_disputed_change_sends_the_section_back_with_the_clients_comment()
    {
        var w = World();
        var (userId, clientId) = await w.SubmittedAsync();
        var personal = Personal();
        personal.City = "Mumbai";
        Ok(await w.Onboarding.SavePersonalAsync(clientId, personal, w.Assist("Address update requested by phone.", confirm: true)));
        var batch = (await w.S.Onboarding.GetAssistanceAsync(clientId)).First().BatchId;

        Ok(await w.Onboarding.RespondToAssistanceAsync(clientId, batch, false, "I still live in Pune.", userId));

        var section = (await w.ProfileAsync(clientId)).Section(Sections.Personal);
        Assert.Equal(ReviewStatuses.ChangesRequired, section.ReviewStatus);
        Assert.Contains("I still live in Pune.", section.ReviewRemarks);
    }

    [SkippableFact]
    public async Task Correcting_a_verified_client_sends_them_back_to_review_and_pauses_investing()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync();
        var personal = Personal();
        personal.AddressLine1 = "44, New Street";

        Ok(await w.Onboarding.SavePersonalAsync(clientId, personal, w.Assist("The client moved house.")));

        var p = await w.ProfileAsync(clientId);
        Assert.Equal(OnboardingStatuses.VerificationInProgress, p.Onboarding.Status);
        Assert.Null(p.Onboarding.InvestmentReadyAt);
        Assert.Equal(ReviewStatuses.PendingReview, p.Section(Sections.Personal).ReviewStatus);
    }

    // ---------------- verification and investment readiness (brief §8, §10) ----------------

    [SkippableFact]
    public async Task Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server()
    {
        var w = World();
        var (_, clientId) = await w.SubmittedAsync();

        Fails(await w.Verification.MarkInvestmentReadyAsync(clientId, "Looks fine to me.", w.AdminId), "Not ready");
        Ok(await w.Verification.StartReviewAsync(clientId, w.AdminId));
        Fails(await w.Verification.VerifyClientAsync(clientId, null, w.AdminId), "Not ready to verify");

        await w.VerifyEverythingAsync(clientId);
        Ok(await w.Verification.VerifyClientAsync(clientId, null, w.AdminId));
        var verified = await w.ProfileAsync(clientId);
        Assert.Equal(OnboardingStatuses.Verified, verified.Onboarding.Status);
        Assert.False(w.Onboarding.Readiness(verified).IsReadyToInvest);   // Verified alone doesn't allow investing

        Ok(await w.Verification.MarkInvestmentReadyAsync(clientId, "Every section checked against the documents.", w.AdminId));
        var ready = await w.ProfileAsync(clientId);
        Assert.Equal(OnboardingStatuses.InvestmentReady, ready.Onboarding.Status);
        Assert.Equal("Test Admin", ready.Onboarding.InvestmentReadyBy);
        Assert.Equal("Every section checked against the documents.", ready.Onboarding.InvestmentReadyNotes);
    }

    [SkippableFact]
    public async Task An_admin_cannot_verify_a_section_that_is_incomplete()
    {
        var w = World();
        var (_, joint) = await w.SubmittedAsync(ClientTypes.Joint);
        var (_, individual) = await w.SubmittedAsync();
        Ok(await w.Onboarding.RemoveHolderAsync(joint, HolderRoles.Second, w.Assist("The second holder withdrew.")));

        Fails(await w.Verification.ReviewSectionAsync(joint, Sections.JointHolders, true, null, w.AdminId), "can't be verified yet");
        Fails(await w.Verification.ReviewSectionAsync(individual, Sections.JointHolders, true, null, w.AdminId), "doesn't apply");
    }

    [SkippableFact]
    public async Task Requested_corrections_go_back_to_the_client_who_fixes_them_and_resubmits()
    {
        var w = World();
        var (userId, clientId) = await w.SubmittedAsync();

        Fails(await w.Verification.RequestChangesAsync(clientId, null, w.AdminId), "at least one section");
        Ok(await w.Verification.ReviewSectionAsync(clientId, Sections.Bank, false, "The IFSC doesn't match the bank.", w.AdminId));
        Ok(await w.Verification.RequestChangesAsync(clientId, null, w.AdminId));
        Assert.Equal(OnboardingStatuses.ChangesRequested, (await w.ProfileAsync(clientId)).Onboarding.Status);

        Fails(await w.Onboarding.SubmitAsync(clientId, userId), "corrections");
        var bank = Bank();
        bank.Ifsc = "DEMO0009999";
        Ok(await w.Onboarding.SaveBankAsync(clientId, bank, Editor.Client(userId)));
        Ok(await w.Onboarding.SubmitAsync(clientId, userId));
        Assert.Equal(OnboardingStatuses.SubmittedForVerification, (await w.ProfileAsync(clientId)).Onboarding.Status);
    }

    [SkippableFact]
    public async Task A_rejected_document_sends_the_documents_section_back()
    {
        var w = World();
        var (_, clientId) = await w.SubmittedAsync();
        var doc = (await w.ProfileAsync(clientId)).Document(DocumentTypes.PassportCopy) ?? (await w.ProfileAsync(clientId)).Document(DocumentTypes.IdentityProof)!;

        Fails(await w.Verification.ReviewDocumentAsync(clientId, doc.DocumentId, false, null, w.AdminId), "why");
        Ok(await w.Verification.ReviewDocumentAsync(clientId, doc.DocumentId, false, "The scan is blurred.", w.AdminId));

        var p = await w.ProfileAsync(clientId);
        Assert.Equal(DocumentReviewStatuses.Rejected, p.Documents.Single(d => d.DocumentId == doc.DocumentId).ReviewStatus);
        Assert.Equal(ReviewStatuses.ChangesRequired, p.Section(Sections.Documents).ReviewStatus);
        Assert.Equal(OnboardingStatuses.VerificationInProgress, p.Onboarding.Status);
    }

    [SkippableFact]
    public async Task A_status_move_based_on_an_old_status_is_refused()
    {
        var w = World();
        var (_, clientId) = await w.SubmittedAsync();
        Ok(await w.Verification.StartReviewAsync(clientId, w.AdminId));

        await Assert.ThrowsAsync<ConcurrencyException>(() => w.S.Onboarding.ChangeStatusAsync(
            new StatusChange(clientId, OnboardingStatuses.SubmittedForVerification, OnboardingStatuses.VerificationInProgress, w.AdminId, EditorRoles.Admin, Today)));
    }

    [SkippableFact]
    public async Task A_rejected_application_is_final()
    {
        var w = World();
        var (userId, clientId) = await w.SubmittedAsync();

        Fails(await w.Verification.RejectAsync(clientId, "short", w.AdminId), "reason");
        Ok(await w.Verification.RejectAsync(clientId, "The documents belong to someone else.", w.AdminId));
        Fails(await w.Onboarding.SaveBankAsync(clientId, Bank(), Editor.Client(userId)), "not accepted");
        Fails(await w.Onboarding.SaveBankAsync(clientId, Bank(), w.Assist()), "rejected");
    }

    // ---------------- investing (brief §13) ----------------

    [SkippableFact]
    public async Task Investing_is_blocked_until_the_client_is_investment_ready()
    {
        var w = World();
        var scheme = w.AddScheme();
        var (_, clientId) = await w.VerifiedAsync();

        Fails(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Amount = 5000 }), "investment-ready");
    }

    [SkippableFact]
    public async Task Buying_and_redeeming_use_average_cost_and_book_the_realised_gain()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive);
        // No volatility and 30% a year: the NAV rises steadily, so the two lots are bought at different prices.
        var rising = w.AddScheme(nav: 100, simulatedReturn: 30);
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, rising, TransactionTypes.Purchase, 10_000, new DateTime(2024, 1, 1)));
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, rising, TransactionTypes.Purchase, 10_000, new DateTime(2026, 1, 1)));
        var holding = (await w.S.Investments.GetHoldingsAsync(clientId)).Single();
        Assert.Equal(20_000, holding.InvestedAmount);

        // Redeem half the units: they carry half the cost, whatever each lot cost.
        var half = Math.Round(holding.Units / 2 * holding.Nav, 2);
        Ok(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = rising, TransactionType = TransactionTypes.Redemption, Amount = half }));
        var partial = (await w.S.Investments.GetTransactionsAsync(new TransactionFilter(clientId, TransactionType: TransactionTypes.Redemption))).Single();
        Assert.InRange(partial.CostOfUnitsSold!.Value, 9_999, 10_001);
        Assert.Equal(partial.Amount - partial.CostOfUnitsSold, partial.RealizedGain);
        Assert.True(partial.RealizedGain > 0);

        // Redeem the rest: the holding is closed and the whole cost has been booked.
        Ok(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = rising, TransactionType = TransactionTypes.Redemption, RedeemAll = true }));
        var redemptions = await w.S.Investments.GetTransactionsAsync(new TransactionFilter(clientId, TransactionType: TransactionTypes.Redemption));
        Assert.Equal(20_000, redemptions.Sum(t => t.CostOfUnitsSold));
        Assert.DoesNotContain(await w.S.Investments.GetHoldingsAsync(clientId), h => h.SchemeId == rising);
    }

    [SkippableFact]
    public async Task Redeeming_more_than_is_held_is_refused_and_changes_nothing()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive);
        var scheme = w.AddScheme(nav: 100);
        Ok(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Amount = 10_000 }));

        Fails(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Redemption, Amount = 10_001 }), "redeem up to");

        Assert.Equal(100, (await w.S.Investments.GetHoldingsAsync(clientId)).Single().Units);
        Assert.Single(await w.S.Investments.GetTransactionsAsync(new TransactionFilter(clientId)));
    }

    [SkippableFact]
    public async Task A_scheme_riskier_than_the_profile_needs_an_acknowledgement_and_the_minimum_applies()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Conservative);
        var scheme = w.AddScheme(risk: "Very High", min: 1000);

        Fails(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Amount = 500, AcknowledgeRisk = true }), "minimum");
        Fails(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Amount = 5000 }), "Tick the box");
        Ok(await w.Portfolio.TradeAsync(clientId, new TradeInput { SchemeId = scheme, TransactionType = TransactionTypes.Purchase, Amount = 5000, AcknowledgeRisk = true }));
    }

    [SkippableFact]
    public async Task Due_SIP_instalments_are_paid_once_each_at_that_days_NAV()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive);
        var scheme = w.AddScheme(nav: 100);
        var planId = await w.S.Investments.CreateSipPlanAsync(new SipPlan { ClientId = clientId, SchemeId = scheme, MonthlyAmount = 2000, DayOfMonth = 5, StartDate = new DateTime(2026, 6, 5), CreatedAt = Today });

        var (paid, error) = await w.Portfolio.RunDueInstalmentsAsync(clientId);
        var (paidAgain, _) = await w.Portfolio.RunDueInstalmentsAsync(clientId);

        Assert.Null(error);
        Assert.Equal(4, paid);   // 5 June, July, August and September 2026
        Assert.Equal(0, paidAgain);
        var plan = (await w.S.Investments.GetSipPlansAsync(clientId)).Single(p => p.SipPlanId == planId);
        Assert.Equal(new DateTime(2026, 10, 5), plan.NextInstalmentDate);
        Assert.Equal(4, plan.InstalmentsPaid);
        Assert.Equal(8000, plan.TotalInvested);
    }

    [SkippableFact]
    public async Task Transactions_can_be_filtered_by_date_and_type()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive);
        var scheme = w.AddScheme(nav: 100);
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, scheme, TransactionTypes.Purchase, 5000, new DateTime(2026, 1, 10)));
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, scheme, TransactionTypes.Purchase, 5000, new DateTime(2026, 3, 10)));
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, scheme, TransactionTypes.Redemption, 1000, new DateTime(2026, 3, 20)));

        var march = await w.Portfolio.GetTransactionsAsync(clientId, new DateTime(2026, 3, 1), new DateTime(2026, 3, 31), null);
        var redemptions = await w.Portfolio.GetTransactionsAsync(clientId, null, null, TransactionTypes.Redemption);

        Assert.Equal(2, march.Transactions.Count);
        Assert.Single(redemptions.Transactions);
    }

    // ---------------- admin search, dashboard, reports, AI log ----------------

    [SkippableFact]
    public async Task Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time()
    {
        var w = World();
        var surname = "Zed" + Next();
        var (_, joint) = await w.RegisterAsync($"Vikram {surname}");
        var pan = NewPan();
        Ok(await w.Onboarding.SaveKycAsync(joint, Kyc(ClientTypes.Joint, pan, name: $"Vikram {surname}"), w.Assist("Entered from the form.")));
        var ucc = (await w.ProfileAsync(joint)).Client.DemoUcc;
        for (var i = 0; i < 3; i++) await w.RegisterAsync($"Asha {surname}");

        Assert.Single((await w.Admin.SearchAsync(new ClientSearchCriteria(SearchText: ucc))).Rows);
        Assert.Equal(joint, (await w.Admin.SearchAsync(new ClientSearchCriteria(SearchText: pan.ToLowerInvariant()))).Rows.Single().ClientId);
        var byName = await w.Admin.SearchAsync(new ClientSearchCriteria(SearchText: surname, SortColumn: "name", SortDescending: false, PageSize: 2));
        Assert.Equal(4, byName.TotalCount);
        Assert.Equal(2, byName.Rows.Count);
        Assert.StartsWith("Asha", byName.Rows[0].FullName);
        Assert.Contains((await w.Admin.SearchAsync(new ClientSearchCriteria(SearchText: surname, ClientType: ClientTypes.Joint))).Rows, r => r.ClientId == joint);
        Assert.Equal(3, (await w.Admin.SearchAsync(new ClientSearchCriteria(SearchText: surname, Status: OnboardingStatuses.NotStarted))).TotalCount);
    }

    [SkippableFact]
    public async Task The_dashboard_counts_clients_in_each_state()
    {
        var w = World();
        var before = await w.S.Admin.GetDashboardCountsAsync();
        await w.RegisterAsync();
        await w.SubmittedAsync();

        var after = await w.S.Admin.GetDashboardCountsAsync();
        Assert.Equal(before.TotalClients + 2, after.TotalClients);
        Assert.Equal(before.IncompleteOnboarding + 1, after.IncompleteOnboarding);
        Assert.Equal(before.AwaitingVerification + 1, after.AwaitingVerification);
    }

    [SkippableFact]
    public async Task Transactions_export_as_CSV()
    {
        var w = World();
        var (_, clientId) = await w.InvestmentReadyAsync(riskProfile: RiskProfiles.Aggressive);
        var scheme = w.AddScheme(nav: 100, name: "=HYPERLINK(\"http://evil\") Fund");
        await w.S.Investments.ExecuteTradeAsync(new TradeRequest(clientId, scheme, TransactionTypes.Purchase, 5000, new DateTime(2026, 9, 1)));

        var file = await w.Reports.ExportCsvAsync(clientId, "transactions", null, null, null);

        var text = Encoding.UTF8.GetString(file!.Value.Content);
        Assert.Contains("Amount (Rs)", text);
        Assert.Contains("5000", text);
        Assert.Contains("\"'=HYPERLINK", text);   // a formula-looking cell is defused with a quote mark
    }

    [SkippableFact]
    public async Task AI_requests_are_logged_with_their_mode()
    {
        var w = World();
        var (userId, clientId) = await w.InvestmentReadyAsync();

        await w.Ai(new ScriptedChatModel(), new LocalAiOptions { Enabled = false }).AskAsync(clientId, userId, "How am I doing?", []);

        var entry = Assert.Single(await w.S.AiLog.GetRecentAsync(clientId));
        Assert.Equal(AiModes.Mock, entry.Mode);
        Assert.Equal("How am I doing?", entry.Question);
    }
}

public sealed class InMemoryWorkflowTests : WorkflowContract
{
    protected override Stores NewStores() => Stores.InMemory(new DemoDataStore());
}

[Collection("Sql")]
public sealed class SqlWorkflowTests(SqlTestDatabase database) : WorkflowContract
{
    protected override Stores NewStores() => database.Stores();
    protected override void SkipIfUnavailable() => Skip.IfNot(SqlTestDatabase.Available, "SQL Server Express (.\\SQLEXPRESS) is not reachable.");
}
