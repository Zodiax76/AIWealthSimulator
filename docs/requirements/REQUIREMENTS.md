# Requirements: AI Wealth Simulator (college project brief)

Every requirement from the project brief ("MASTER DEVELOPMENT PROMPT — AI Wealth Simulator", 26 Sep 2026), numbered so that
each one can be traced to the code, a test and a demo step. This file is also the build checklist.

Status: ☐ not started · ◐ in progress · ☑ done and verified · ✎ changed by a documented decision (see "Decisions")

Brief sections 19 and 20 set the way of working, not features. They are covered by the phase plan in [DESIGN.md](../DESIGN.md).

Last audited 30 Sep 2026 against commit `5a32899`: `dotnet test AIWealthSimulator.slnx` passed 378 of 378, none skipped, with SQL Server Express running. After the version 1.3 redesign (6 Oct 2026) it passed 429 of 429, and after 1.3.1 (7 Oct 2026) 447 of 447; every test named below still passes.
Test names are `Class.Method`. `WorkflowContractTests.*` are written once and run twice, as `InMemoryWorkflowTests` and
`SqlWorkflowTests` (ADO.NET on a throwaway SQL Server database). `StatusMachineTests`, `RequirementsMatrixTests`,
`DocumentValidatorTests`, `ScenarioCalculatorTests`, `NavGeneratorTests` and `DemoSeederTests` are in `RulesTests.cs`.
`AdvisorToolboxTests`, `AIServiceTests` and `MockModeTests` are in `AdvisorTests.cs`; `OllamaChatModelTests`, `LocalAIServiceTests`,
`GroundingCheckTests` and `NewAdvisorToolTests` are in `LocalAiTests.cs`; `LoginRateLimitTests` is in `WebAppTests.cs`.

## 1. Environment and stack

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R1.1 | ASP.NET Core MVC, C#, a single web project (no separate UI/BAL/DAL projects) | ☑ | `AIWealthSimulator.csproj` is the only web project; `Launcher/` is just the start-up exe, not a layer |
| R1.2 | ADO.NET for all database access: `SqlConnection`, `SqlCommand`, `SqlDataReader`, `SqlDataAdapter` where it fits, `SqlTransaction` for all-or-nothing work. No Entity Framework | ☑ | `Data/Db.cs`; `Data/ReportRepository.cs` (SqlDataAdapter); `Data/InvestmentRepository.cs` (SqlTransaction); only package is Microsoft.Data.SqlClient; `SqlWorkflowTests.*` |
| R1.3 | SQL Server database `AIWealthSimulatorDB`, built from scripts | ☑ | `SQL Scripts/01..04`, `Data/SqlScriptRunner.cs`; `SqlSeedTests.*` build it from the scripts |
| R1.4 | HTML, CSS, Bootstrap, JavaScript. Chart.js for charts where useful | ☑ | `wwwroot/lib/bootstrap`, `wwwroot/lib/chartjs`, `wwwroot/js/site.js`; charts on `Views/Admin/Index`, `Reports/Overview`, `Investment/Scheme`, `Investment/Calculator` |
| R1.5 | Git and GitHub, repository `AIWealthSimulator` | ☑ | Private repo `Zodiax76/AIWealthSimulator`; `origin/college-brief` = local HEAD (checked with `git ls-remote`) |
| R1.6 | AI that works in demo mode without a paid API key | ✎ | `Services/LocalChatModel.cs` (local model), `RuleBasedInsights` in `Services/AIService.cs`; `AIServiceTests.With_the_local_AI_switched_off_the_service_answers_from_rules`, `MockModeTests.A_question_it_cannot_place_gets_the_portfolio_notes_and_what_it_can_answer` |
| R1.7 | Nothing needs installing without a stated reason | ☑ | One NuGet package; installs listed in "Decisions"; `LocalAI/README.md` says why the optional AI engine is needed |
| R1.8 | Folders: Controllers, Models, Views, Data (ADO.NET), Services (only where useful), wwwroot, SQL Scripts, Tests. Each folder and major class explained in simple language | ☑ | `docs/DESIGN.md` §2; a class-level `/// <summary>` in every file in `Controllers/`, `Services/`, `Data/`, `Models/` |
| R1.9 | Educational simulator only: no real investments, payments or links to real transaction systems | ☑ | Footer in `Views/Shared/_Layout.cshtml`; the only outbound call is the local AI: `OllamaChatModelTests.Requests_go_to_the_private_instance_with_model_options_and_tools` |

## 2. Portal, login and security (brief §4)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R2.1 | Landing page with two separate options: **Admin Login** and **Client Login** | ☑ | `Views/Home/Index.cshtml`, `AccountController`; `WebAppTests.The_landing_page_offers_separate_admin_and_client_sign_in` |
| R2.2 | Role-based authorisation on controller actions, not just hidden menus. Clients can't reach admin pages | ☑ | `[Authorize(Roles = ...)]` on every controller; `WebAppTests.A_client_cannot_open_admin_pages`, `Signed_out_visitors_are_sent_to_the_right_sign_in_page`, `A_client_calling_an_admin_AI_endpoint_gets_403_not_a_page` |
| R2.3 | Hashed passwords (never plaintext), auth cookies, roles or policies, session where needed, proper logout | ☑ | `Program.cs` (PasswordHasher, cookie); `WorkflowContractTests.Registration_creates_the_login_account_onboarding_and_section_rows`, `Five_wrong_passwords_lock_the_account_even_against_the_right_one`; logout: `WebAppTests.Signing_out_ends_the_session`; sign-in rate limit: `LoginRateLimitTests.Sign_in_attempts_beyond_the_limit_are_refused_with_429` |
| R2.4 | Demo admin created only by a development seed. No production credentials or secrets in git | ☑ | `SQL Scripts/03_SeedDemoData.sql`, `Data/DemoSeeder.cs`; `SqlSeedTests.The_seeded_demo_logins_work_through_the_ADO_NET_repositories` |

## 3. Client onboarding (brief §5)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R3.1 | Step 1, registration: full name, email, mobile, password, confirm password. Required fields checked; duplicate accounts blocked | ☑ | `ViewModels/RegistrationViewModel.cs`; `WorkflowContractTests.The_same_email_cannot_register_twice`, `WebAppTests.Registration_with_a_bad_field_is_shown_again_with_the_reason_and_creates_no_account` |
| R3.2 | Step 2, KYC: demo UCC, PAN-like demo identifier, date of birth, client type (Individual, Joint, NRE/NRO, Minor). Synthetic identifiers only, never checked against real databases | ✎ | `Views/Onboarding/Kyc.cshtml`, `OnboardingService.SaveKycAsync`; `WorkflowContractTests.A_PAN_can_be_the_primary_holder_of_only_one_account` |
| R3.3 | Step 3, personal information that depends on the client type | ☑ | `Views/Onboarding/Personal.cshtml`; `WorkflowContractTests.Every_client_type_can_complete_onboarding_and_submit` |
| R3.4 | Step 4, nominees: add one or more, edit, remove, or record an allowed opt-out | ☑ | `OnboardingController.SaveNominee/RemoveNominee/OptOut`; `RequirementsMatrixTests.Nominee_shares_can_never_exceed_100_percent`, `WorkflowContractTests.Nominees_can_be_edited_and_removed_but_never_past_three_or_100_percent`, `Opting_out_removes_the_nominees_and_records_the_decision_but_a_minor_cannot_opt_out`, `Another_clients_nominee_can_be_neither_edited_nor_removed` |
| R3.5 | Step 5, synthetic bank details. No real credentials, PINs or OTPs | ☑ | `Views/Onboarding/Bank.cshtml` (warning, last 4 digits only); `WorkflowContractTests.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin` (masked) |
| R3.6 | Step 6, demo document upload with file type and size checks. Labelled as a demo; never claims real KYC verification | ☑ | `Services/DocumentValidator.cs`, banner in `Views/Onboarding/Documents.cshtml`; `DocumentValidatorTests.*` |
| R3.7 | Step 7, review of everything entered, with edit links, then submit. Status becomes `SubmittedForVerification` | ☑ | `Views/Onboarding/Review.cshtml`, `OnboardingService.SubmitAsync`; `WorkflowContractTests.Every_client_type_can_complete_onboarding_and_submit` |
| R3.8 | The client can see their progress and any action they need to take | ☑ | `Views/Shared/_OnboardingHeader.cshtml`, `Views/Client/Dashboard.cshtml`; `WebAppTests.Every_client_sees_their_own_status_and_the_onboarding_pages` |

## 4. Onboarding status system (brief §6)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R4.1 | Statuses: NotStarted, InProgress, SubmittedForVerification, VerificationInProgress, ChangesRequested, Verified, InvestmentReady, Rejected | ☑ | `Models/Constants.cs` (OnboardingStatuses), SQL CHECK; `StatusMachineTests.Every_status_is_in_the_table_and_every_target_is_a_real_status` |
| R4.2 | Allowed transitions defined and enforced | ☑ | `Services/OnboardingStatusMachine.cs`; `StatusMachineTests.Shortcuts_are_refused`, `WorkflowContractTests.A_status_move_based_on_an_old_status_is_refused` |
| R4.3 | Client dashboard shows: current status, completed steps, pending steps, admin verification status, requested corrections, next action, and whether investing is available | ☑ | `Views/Client/Dashboard.cshtml`; `WebAppTests.Arjun_sees_the_corrections_operations_asked_for`, `Every_client_sees_their_own_status_and_the_onboarding_pages` |
| R4.4 | No simulated investing until the client is `InvestmentReady` | ☑ | `PortfolioService.BlockedReason`; `WorkflowContractTests.Investing_is_blocked_until_the_client_is_investment_ready` |
| R4.5 | `Verified` alone doesn't allow investing if any required step is incomplete | ☑ | `ReadinessService.Evaluate`; `WorkflowContractTests.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |

## 5. Admin dashboard, search and list (brief §7)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R5.1 | Summary cards: total clients, awaiting verification, incomplete onboarding, changes requested, verified, investment-ready | ☑ | `Views/Admin/Index.cshtml`, `SQL Scripts/04_StoredProcedures.sql` (usp_GetAdminDashboardCounts); `WorkflowContractTests.The_dashboard_counts_clients_in_each_state` |
| R5.2 | Search by UCC, PAN/demo id, full name, email, mobile, client type or onboarding status | ☑ | `04_StoredProcedures.sql` (usp_SearchClients); `WorkflowContractTests.Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time`; by mobile: `WebAppTests.Admin_search_matches_a_PAN_and_the_dashboard_counts_all_clients` |
| R5.3 | Filtering, sorting, pagination, and a clear search/reset | ☑ | `Views/Admin/Clients.cshtml`; same search test (sort, page size), `WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| R5.4 | Search runs as parameterised SQL on the server (no loading every record to filter in the browser) | ☑ | usp_SearchClients with `OFFSET/FETCH`, `Data/AdminRepository.cs`; `SqlWorkflowTests.Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time` |
| R5.5 | List columns: name, UCC, email, mobile, client type, registration date, onboarding status, verification status, investment-ready status, actions | ☑ | `Views/Admin/Clients.cshtml`; `WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| R5.6 | Actions: view details, review onboarding, assist client, request corrections, verify, mark investment-ready (only when all conditions are met), view reports | ☑ | `Views/Admin/Clients.cshtml`: every row has View, Review, Assist and Reports, plus the next decision for its status: Request corrections and Verify while in review, Mark ready once Verified. They open the record's Actions panel (`Views/Admin/Client.cshtml`), where each button stays disabled until its checks pass and the server checks again. `WebAppTests.Admin_search_matches_a_PAN_and_the_dashboard_counts_all_clients` |

## 6. Admin client detail and verification (brief §8)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R6.1 | Profile in sections or tabs: registration, KYC, personal, joint holders, NRE/NRO, guardian and minor, nominees, bank, documents, onboarding progress, verification history, reports, admin notes and activity | ☑ | Tabs in `Views/Admin/Client.cshtml`, section cards in `Views/Shared/_ProfileSections.cshtml`; `WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| R6.2 | Each section marked Pending review, Verified, Changes required, or Not applicable | ☑ | `ReviewStatuses`, table `OnboardingSectionStatus`; `WorkflowContractTests.Registration_creates_the_login_account_onboarding_and_section_rows`, `A_rejected_document_sends_the_documents_section_back` |
| R6.3 | Remarks when requesting changes or verifying | ☑ | `VerificationService` (remark required for changes, optional for verify); `WorkflowContractTests.Requested_corrections_go_back_to_the_client_who_fixes_them_and_resubmits` |
| R6.4 | Who did each action, and when, is recorded | ☑ | Tables `ClientVerificationHistory`, `AdminActivityLog`; `WorkflowContractTests.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |

## 7. Admin-assisted onboarding (brief §9, a core feature)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R7.1 | Workflow: search, open the record, find the incomplete or wrong section, **Assist Client / Edit Onboarding**, save, audit log, progress recalculated, client sees the update and remarks, verification continues | ☑ | `Controllers/AssistController.cs`, `OnboardingService`; `WebAppTests.An_admin_fills_in_a_stuck_clients_bank_details_and_the_change_is_logged` |
| R7.2 | Covers: registered but no personal details, no nominee, no bank details, wrong information, an invalid document, and a submission needing corrections | ☑ | Assist pages exist for every step. Tested: bank, KYC, personal and holder (`WorkflowContractTests.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin`, `WebAppTests.An_admin_fills_in_a_stuck_clients_bank_details_and_the_change_is_logged`), and a nominee, a document upload and `ResumeReview` after corrections (`WorkflowContractTests.An_admin_can_add_a_nominee_and_upload_a_document_for_a_client_then_resume_the_review`) |
| R7.3 | Never silently overwrites: previous and new values recorded for important changes | ☑ | Table `AdminAssistanceLog` (OldValue, NewValue); `WorkflowContractTests.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin` |
| R7.4 | Log records admin id, time, client id, section and reason | ☑ | `AdminAssistanceLog` columns; same test, plus `WorkflowContractTests.An_assisted_edit_needs_a_reason_and_must_change_something` |
| R7.5 | Client-entered and admin-assisted information are told apart | ☑ | `EnteredByRole`, `LastEditedByRole`, "Assisted" tag in `_ProfileSections.cshtml`; `WorkflowContractTests.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin` |
| R7.6 | The admin can ask the client to confirm sensitive corrections | ☑ | `OnboardingController.Respond`; `WorkflowContractTests.A_change_waiting_for_the_clients_confirmation_cannot_be_verified_until_confirmed`, `A_disputed_change_sends_the_section_back_with_the_clients_comment` |
| R7.7 | The admin can't impersonate the client or see their password | ☑ | `AssistController` has no password field and no sign-in-as route. No test: there is nothing to call |
| R7.8 | The admin can't mark unverified information as verified to skip onboarding | ☑ | `VerificationService.ReviewSectionAsync`; `WorkflowContractTests.An_admin_cannot_verify_a_section_that_is_incomplete` |
| R7.9 | Investment-ready is impossible while mandatory requirements are incomplete | ☑ | `VerificationService.MarkInvestmentReadyAsync`; `WorkflowContractTests.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| R7.10 | Any allowed exception needs a reason, is recorded, and never skips essential checks | ✎ | No override path exists in `VerificationService` or `ReadinessService`; see "Decisions" |
| R7.11 | The UI makes it obvious when an admin is editing on a client's behalf | ☑ | Banner in `Views/Shared/_OnboardingHeader.cshtml`; `WebAppTests.An_assist_page_says_plainly_that_the_admin_is_editing_on_the_clients_behalf` |

## 8. Verification and investment readiness (brief §10)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R8.1 | Workflow: registration, onboarding, submission, admin review, corrections, verification, investment ready | ☑ | `WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| R8.2 | Separate **Verify Client** and **Mark Investment Ready** actions | ☑ | `AdminController.Verify`, `AdminController.MarkReady`; `WorkflowContractTests.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| R8.3 | Readiness checks: required details, type-specific details, nominee decision, bank details, document checks, no open mandatory corrections, required sections approved by an admin | ☑ | `Services/ReadinessService.cs` (10 checks); `DemoSeederTests.Every_ready_client_passes_readiness_and_the_verified_minor_can_be_made_ready` |
| R8.4 | Readiness worked out on the server, never trusted from the browser | ☑ | `MarkReady` takes only the id and notes, then re-runs `ReadinessService`; `WorkflowContractTests.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| R8.5 | If not ready, the admin sees exactly what's missing | ☑ | Readiness checklist on the Overview tab of `Views/Admin/Client.cshtml`; the "Not ready" error lists each unmet check (same test) |
| R8.6 | Once ready: status updated, approving admin, time and notes recorded, investing unlocked | ☑ | `ClientOnboarding.InvestmentReadyAt/ByUserId/Notes`; same test checks the admin and the notes |

## 9. Client types (brief §11)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R9.1 | Individual: one person | ☑ | `OnboardingRequirements`; `WorkflowContractTests.Every_client_type_can_complete_onboarding_and_submit` (Individual) |
| R9.2 | Joint: several holders, one marked primary | ☑ | `ClientHolders.HolderRole` (Primary, Second, Third); same test (Joint), `WorkflowContractTests.Changing_the_client_type_removes_details_that_no_longer_apply` |
| R9.3 | NRE/NRO: extra demo fields for the NRI case | ☑ | Table `ClientNriDetails`; `RequirementsMatrixTests.An_NRI_account_needs_an_NRE_or_NRO_bank_account_matching_its_details` |
| R9.4 | Minor: minor's details plus guardian details | ☑ | Guardian row in `ClientHolders`; `RequirementsMatrixTests.A_minor_must_be_under_18_and_an_individual_18_or_over` |
| R9.5 | Forms and checks depend on the type (not every field for every type) | ☑ | `OnboardingRequirements.Applies`; `RequirementsMatrixTests.Type_specific_sections_apply_only_to_their_type_and_minors_have_no_nominees` |
| R9.6 | A requirements matrix (mandatory, optional, not applicable) per type, documented as educational assumptions rather than regulation | ☑ | `docs/DESIGN.md` §4.1, `Services/OnboardingRequirements.cs`; `RequirementsMatrixTests.Each_client_type_has_its_own_mandatory_documents` |

## 10. Reports (brief §12)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R10.1 | Per client: profile, onboarding completion, verification history, investment summary, holdings, transactions, profit/loss, SIP summary | ☑ | `Services/ReportService.cs` (7 reports), `Views/Reports/Client.cshtml`; `WebAppTests.Every_client_page_renders_for_an_investment_ready_client` |
| R10.2 | Filters: date range and transaction type | ☑ | Filter form in `Views/Reports/Client.cshtml`; `WorkflowContractTests.Transactions_can_be_filtered_by_date_and_type` |
| R10.3 | View on screen, plus CSV or PDF export where practical | ☑ | `ReportService.ExportCsvAsync`; Print / Save as PDF uses the browser (`@media print` in `site.css`); `WorkflowContractTests.Transactions_export_as_CSV` |
| R10.4 | Clients see only their own reports; admins see everyone's | ☑ | `ReportsController` (client id from the cookie; `/Reports/Admin/*` is Admin-only); `WebAppTests.A_client_cannot_open_admin_pages` |
| R10.5 | Changing an id in the URL never exposes another client | ☑ | Client routes take no client id; `WebAppTests.A_client_cannot_download_another_clients_document`, `A_client_cannot_touch_another_clients_goal_or_SIP_by_changing_an_id` |

## 11. Investment simulator (brief §13)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R11.1 | Available only once the client is investment-ready | ☑ | `PortfolioService.BlockedReason`; `WorkflowContractTests.Investing_is_blocked_until_the_client_is_investment_ready` |
| R11.2 | Demo schemes, scheme details and NAV history | ☑ | `Views/Investment/Schemes.cshtml`, `Scheme.cshtml`; `NavGeneratorTests.*`, `WebAppTests.Every_client_page_renders_for_an_investment_ready_client` |
| R11.3 | Buy and redeem simulation | ☑ | `InvestmentRepository.ExecuteTradeAsync`; `WorkflowContractTests.Buying_and_redeeming_use_average_cost_and_book_the_realised_gain`, `Redeeming_more_than_is_held_is_refused_and_changes_nothing` |
| R11.4 | Transaction history, holdings, current value, invested amount, unrealised and realised profit/loss | ☑ | `Views/Investment/Holdings.cshtml`, `Transactions.cshtml`; `WorkflowContractTests.Buying_and_redeeming_use_average_cost_and_book_the_realised_gain` |
| R11.5 | SIP simulation | ☑ | `PortfolioService.RunDueInstalmentsAsync`; `WorkflowContractTests.Due_SIP_instalments_are_paid_once_each_at_that_days_NAV`, `A_SIP_can_be_paused_resumed_and_cancelled_only_by_its_owner` |
| R11.6 | NAV data is AMFI history where allowed, or synthetic and clearly labelled. Never presented as live prices | ☑ | Synthetic, labelled on `Schemes`, `Stocks`, `Scheme` and `Trade` pages; `SqlSeedTests.Every_seeded_NAV_matches_the_CSharp_generator_exactly` |
| R11.7 | No link to BSE StAR MF, payment systems or any real execution provider | ☑ | `Services/PortfolioService.cs`; the only HttpClient is the local AI (`Program.cs`) |

## 12. AI features (brief §14)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R12.1 | AI never does the financial calculations and never approves onboarding | ☑ | `AdvisorToolbox` read-only tools; `AdvisorToolboxTests.project_goal_returns_exactly_what_the_simulator_computes`, `WebAppTests.The_admin_AI_summary_answers_in_mock_mode_without_changing_anything` |
| R12.2 | Client assistant: explain portfolio, value changes, allocation, invested vs current value, transaction history, SIP maths, and terminology | ☑ | The local model does all of it through tools (`NewAdvisorToolTests.lookup_knowledge_returns_approved_explanations`, `get_portfolio_adds_readable_amounts_and_each_schemes_share_of_the_gain`). Mock mode (`Services/RulesAssistant.cs`) now answers the question asked, from the same tools: value and gain, allocation by asset class, transactions, SIP maths, terms, past returns, risk, goals and a crash (`MockModeTests.*`, including `An_allocation_question_gives_the_split_by_asset_class`) |
| R12.3 | Portfolio explanation uses values the server calculated; the AI can't invent holdings, returns, NAVs, transactions or client data | ☑ | `Services/GroundingCheck.cs` flags (doesn't block) unsupported figures. It compares sizes, so a loss written without its minus sign still matches; `LocalAIServiceTests.Figures_no_tool_produced_are_flagged`, `GroundingCheckTests.A_loss_written_without_its_minus_sign_matches_the_negative_tool_value` |
| R12.4 | Scenario simulator: monthly SIP, duration, assumed annual return, worked out in deterministic C#, labelled as an illustration and not a guarantee or recommendation | ☑ | `Services/ScenarioCalculator.cs` (Disclaimer), `Views/Investment/Calculator.cshtml`; `ScenarioCalculatorTests.A_flat_SIP_matches_the_future_value_of_an_annuity_due` |
| R12.5 | Admin AI summaries: onboarding progress, incomplete sections, verification remarks, client report summaries. Only an admin can verify or approve | ☑ | `AIService.SummariseClientAsync` with `RuleBasedInsights.SummariseOnboarding` (progress, incomplete sections, requested changes and their remarks, readiness) and `SummariseInvestments` (portfolio value, schemes, P&L, SIPs and the latest transaction, once the client is investment-ready or has transactions); `WebAppTests.The_admin_AI_summary_answers_in_mock_mode_without_changing_anything`, `MockModeTests.The_admin_summary_also_summarises_the_clients_investments`, `The_admin_summary_of_a_client_still_onboarding_has_no_investment_lines` |
| R12.6 | Synthetic data only; nothing sent to an outside AI service; no leaks between clients; no keys in code; mock mode without a key; AI content labelled; AI output explanatory, not authoritative | ☑ | Client id from the cookie in `AIController`; "Local AI"/"Mock mode" labels in `_Copilot.cshtml`; `WorkflowContractTests.AI_requests_are_logged_with_their_mode` |

## 13. Database (brief §15–16)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R13.1 | New database `AIWealthSimulatorDB`, normalised, with no redundant tables | ✎ | `SQL Scripts/02_CreateTables.sql` (21 tables); table list differs from the brief, see "Decisions" |
| R13.2 | Every table has a primary key, foreign keys, types, required fields, constraints, and indexes where useful | ☑ | `02_CreateTables.sql`: 21 primary keys, 39 foreign keys, 60 CHECKs, 15 extra indexes; `SqlSeedTests.*` run it |
| R13.3 | Scripts `01_CreateDatabase.sql`, `02_CreateTables.sql`, `03_SeedDemoData.sql`, plus stored procedures and sample queries | ☑ | `SQL Scripts/01..05` (`04_StoredProcedures.sql`, `05_SampleQueries.sql`); `SqlSeedTests.*` |
| R13.4 | Synthetic seed clients covering all four types and several onboarding states | ☑ | `03_SeedDemoData.sql` (9 clients, 4 types, 8 statuses); `SqlSeedTests.The_SQL_seed_and_the_in_memory_demo_world_have_the_same_clients_and_statuses` |
| R13.5 | Exact steps for running the scripts in SSMS | ☑ | `docs/college/SETUP-SSMS.md`; run order in the `01_CreateDatabase.sql` header |
| R13.6 | ADO.NET operations: register, authenticate, search clients, load profile, save onboarding section, update details, record verification, update status, mark investment-ready, load reports, create simulated order, update portfolio, load AI context | ☑ | `Data/*Repository.cs` (an order is a `Transactions` row); every `SqlWorkflowTests.*` scenario goes through them |
| R13.7 | Parameterised queries only; `using` for every resource; async where it fits; transactions for multi-step money operations | ☑ | `Data/Db.cs` (AddParam), `await using` throughout; `SqlWorkflowTests.Redeeming_more_than_is_held_is_refused_and_changes_nothing` |
| R13.8 | Authorisation never trusts a user id sent by the browser | ☑ | `User.GetClientId()` from the cookie in every client controller; `WebAppTests.A_client_cannot_download_another_clients_document` |
| R13.9 | Connection string kept out of committed source | ✎ | `appsettings.json` holds a Windows-authentication string with no password; see "Decisions" |
| R13.10 | ADO.NET code explained simply, for the viva | ☑ | `docs/college/VIVA.md`, `docs/DESIGN.md` §13, the pattern comment in `Data/Db.cs` |

## 14. GitHub (brief §17)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R14.1 | Guide: local solution, `git init`, create the GitHub repo, connect, commit, push, clone on another PC, restore and run, recreate the database | ☑ | `docs/college/GITHUB-GUIDE.md` |
| R14.2 | Repo holds source, SQL scripts, seed data, setup steps and docs, and no passwords, keys, real data, secrets or production connection strings | ✎ | `Database/AIWealthSimulatorDB.bak` is committed on purpose; see "Decisions" |
| R14.3 | Never ask for the GitHub password or token; never claim a push that wasn't verified | ☑ | Way-of-working rule; the last push was checked with `git ls-remote origin college-brief` |

## 15. Project quality (brief §18)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R15.1 | Clear home page, separate logins, professional responsive Bootstrap dashboards | ☑ | `Views/Home/Index.cshtml`, `Views/Admin/Index.cshtml`, `Views/Client/Dashboard.cshtml`; `WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| R15.2 | Validation messages, error handling, loading indicators, search and filters, progress indicators | ☑ | ViewModel attributes, `/Home/Error`, busy buttons in `site.js`, onboarding stepper; `WebAppTests.An_assisted_edit_without_a_reason_is_refused` |
| R15.3 | Demo data and useful charts | ☑ | `03_SeedDemoData.sql`, `Data/DemoSeeder.cs`; Chart.js funnel, client types, AUM, NAV and calculator charts |
| R15.4 | Meaningful comments | ☑ | XML summaries on every class; "why" comments in `Data/`, `Services/` and the SQL scripts |
| R15.5 | README, setup steps, project report outline, database relationship diagram, workflow diagram, test cases, viva questions and answers | ☑ | `README.md`, `docs/college/REPORT-OUTLINE.md`, ER diagram in `docs/DATABASE.md`, `docs/DESIGN.md` §5 and §7, `docs/college/TEST-CASES.md`, `docs/college/VIVA.md` |
| R15.6 | No needless enterprise architecture, microservices or paid infrastructure | ☑ | One web project, one NuGet package, SQL Server Express, a free local AI (`docs/DESIGN.md` §1) |

## 16. Central workflow (final requirement)

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R16.1 | End to end: client registers, completes onboarding, admin searches and reviews, admin assists where needed, admin verifies, system checks readiness, admin activates investing, client uses the simulated fund portal and AI assistant. Proven by an automated test and a scripted demo | ☑ | `WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` and the demo in `README.md`. The test registers, onboards, has the admin search and review, request a correction, make an assisted edit the client confirms, verify and mark ready, then buys a fund and asks the AI assistant, which answers from `get_portfolio` |

## 17. Beyond the brief

Features added after the brief was complete (version 1.2, 30 Sep 2026, and version 1.3, 6 Oct 2026). The brief didn't
ask for them, so they are tracked here to keep every feature traceable. They follow the brief's rules: synthetic data
only, investing only once investment-ready, and the AI explains but never decides (R12.1).

| ID | Requirement | Status | Evidence |
|---|---|---|---|
| R17.1 | **Synthetic stocks.** 15 fictional listed companies ("(Demo)" names, codes `AIW-ST-*`, riskometer Very High) in the same catalogue as the funds, told apart by `MutualFundSchemes.InstrumentType` (`'MutualFund'` or `'Stock'`, CHECK and default). They share the synthetic price formula, holdings, the ledger, P&L, stress tests, NAV top-up and SQL/demo seed parity. Traded in whole shares (amount = shares × today's price); selling more than is held is refused; no SIPs; the fund list shows funds only; own page `/Investment/Stocks` | ☑ | `SQL Scripts/02_CreateTables.sql`, `03_SeedDemoData.sql`, `Data/DemoSeeder.cs`, `Models/Constants.cs` (`InstrumentTypes`), `PortfolioService.TradeAsync`, `Views/Investment/Stocks.cshtml`; `SqlWorkflowTests.Stocks_are_bought_and_sold_in_whole_shares_at_the_days_price` and `SqlWorkflowTests.Stocks_are_listed_apart_from_funds_and_cannot_have_a_SIP` (both also run as `InMemoryWorkflowTests`), `WebAppTests.Stocks_have_their_own_page_are_bought_by_quantity_and_the_AI_suggestions_page_explains_itself`, `SqlSeedTests.Every_seeded_NAV_matches_the_CSharp_generator_exactly` (all 27 instruments) |
| R17.2 | **AI suggestions.** Fixed, explainable rules (`Services/SuggestionEngine.cs`), never the model: a fund for each asset class of the risk profile's model mix (best 3-year, else 1-year, return after costs among funds the riskometer allows; no lock-in fund; flagged when nothing fits); rebalancing buys and sells in rupees for classes 5 or more points off the mix; the SIP each goal needs for an 80% chance; stocks only for Growth (10%) and Aggressive (20%) profiles. Page `/Investment/Suggestions`, AI tool `get_suggestions` (12 tools in all), mock-mode answers. Labelled "educational, not investment advice"; a suggested order is checked like any other | ☑ | `Services/SuggestionEngine.cs`, `PortfolioService.GetSuggestionsAsync`, `AdvisorToolbox.GetSuggestions`, `RulesAssistant.Suggest`, `Views/Investment/Suggestions.cshtml`; `SuggestionEngineTests.A_conservative_client_gets_no_direct_shares_and_only_funds_their_riskometer_allows`, `SuggestionEngineTests.When_no_fund_in_a_class_fits_the_profile_the_pick_says_so`, `SuggestionEngineTests.A_lock_in_fund_is_never_the_everyday_pick_and_the_note_gives_the_net_money`, `SuggestionEngineTests.A_portfolio_far_from_its_model_mix_gets_buy_and_sell_moves_in_rupees`, `SuggestionEngineTests.An_underfunded_goal_gets_the_SIP_it_needs_for_an_80_percent_chance`, `SuggestionEngineTests.An_aggressive_client_gets_up_to_three_stocks_from_new_sectors_within_the_budget`, `MockModeTests.A_what_should_I_do_question_is_answered_from_the_rule_based_suggestions`, `MockModeTests.Every_suggestion_button_is_answered_by_the_right_tool`, `AdvisorToolboxTests.Every_tool_has_a_valid_object_schema` (the 12 tools), `WebAppTests.Stocks_have_their_own_page_are_bought_by_quantity_and_the_AI_suggestions_page_explains_itself` |
| R17.3 | **UI/UX redesign (version 1.3)**, from the owner's brief `Road map to built for the AiWealthSimulator.docx`. A token-based design system with dark mode, self-hosted Inter and Bootstrap Icons, a style guide at `/Home/Design`; a grouped sidebar and top bar with Ctrl+K search, hide amounts and an Ask AI drawer; a new landing page, split-screen sign-in, forgot password with an admin reset, and profile and settings; a dashboard with XIRR and a value chart, an AI insights page with a five-check health score, an explorer with filters, compare, a fund AI perspective, a live SIP calculator with a target mode, goal cards and transaction paging; an admin activity log, dashboard charts, a readiness pill and section jump bar, and "Was: …" highlighting on assisted edits. Same stack, no database change, and every new figure is worked out on the server | ☑ | `wwwroot/css/site.css`, `wwwroot/js/theme.js`, `wwwroot/js/site.js`, `Views/Shared/_Layout.cshtml`, `_Sidebar.cshtml`, `_AuthLayout.cshtml`, `ViewComponents/AiDrawerViewComponent.cs`, `Services/PortfolioAnalytics.cs`, `PortfolioHealth.cs`, `FundPerspective.cs`, `GoalCards.cs`, `SearchService.cs`, `ScenarioCalculator.RequiredSip`, `IAdminRepository.GetActivityFeedAsync`; [ADR-011](../decisions/ADR-011-design-system-and-sidebar-layout.md), [DESIGN.md §15](../DESIGN.md#15-design-system-13); `PortfolioAnalyticsTests.*`, `PortfolioHealthTests.*`, `FundPerspectiveTests.*`, `GoalCardTests.*`, `ScenarioTargetTests.*`, `WorkflowContractTests.The_activity_log_merges_workflow_events_and_admin_actions_newest_first_and_filters_them`, and the 13 new `WebAppTests` (TC-143 to TC-163); TC-164 to TC-172 are manual |

### The redesign brief, section by section

Where each section of `Road map to built for the AiWealthSimulator.docx` is met. Sections 38 and 40 set the way of
working and were followed through the design in `docs/superpowers/specs/2026-10-06-ui-redesign-design.md`, approved
before any page changed, and one commit per step.

| Roadmap § | Asks for | Where it is met |
|---|---|---|
| 1, 35, 37 | Don't break the app, keep the stack, don't over-engineer | Same MVC, Razor, ADO.NET, SQL Server and Bootstrap; no schema change; no SPA, no new service; every earlier test still passes |
| 2–4, 34 | An original fintech look; colour used semantically; a brand of its own | Tokens in `site.css`: sapphire accent, green and red only for gains and losses; name kept, new rising-bars mark (`_BrandMark`, `favicon.svg`); DESIGN §15.1 |
| 5, 36 | A reusable design system, central stylesheet, partials, little inline code | `site.css` components, `_EmptyState`, `_Stepper`, `_ValueChart`; no inline script (CSP); the style guide `/Home/Design`; DESIGN §15.3 |
| 6 | Navigation that matches real features | `_Sidebar.cshtml`, grouped per role, with Profile and settings in the user menu |
| 7 | Client dashboard | `Views/Client/Dashboard.cshtml`: greeting, value / invested / returns / XIRR, value chart with only the ranges the data covers (1M, 6M, 1Y, 3Y, Max), allocation, AI insight card, recent transactions |
| 8 | Portfolio page | `Views/Investment/Holdings.cshtml`: XIRR, today's change, value chart, average cost, actions menu |
| 9 | Fund explorer | `Views/Investment/_Explorer.cshtml`: search, asset class, risk, fund house, sort by return and cost, cards. No ratings (no data) |
| 10 | Fund detail with an AI explanation | `Views/Investment/Scheme.cshtml` and `FundPerspective`: performance, risk, category, cost and limitations, labelled not advice. No AUM or fund age (no data) |
| 11 | A native AI layer, suggestion chips, explainable answers | The Ask AI drawer (`AiDrawerViewComponent`), suggestion buttons, answers framed as What I found / Data behind this / Important limitation ("Why it matters" is on the health cards) |
| 12 | AI insights page | `/Investment/Insights`, `PortfolioHealth`: health, diversification, risk, concentration, contributors and detractors; no AI-made numbers |
| 13 | Interactive SIP simulator with a target | `Views/Investment/Calculator.cshtml`, `/Investment/CalculatorData`, `ScenarioCalculator.RequiredSip`, principal and growth chart, labelled hypothetical |
| 14 | Goal cards | `Views/Investment/Goals.cshtml`, `GoalCards`, presets for the six goal types |
| 15 | Admin dashboard | `Views/Admin/Index.cshtml`: counts, funnel, verification status (each part opens its clients, 1.3.1), registrations, recent activity, portfolio statistics |
| 16 | Admin client management | Search, filters, sorting, paging, status badges and next-decision actions as in 1.0–1.2. From 1.3.1: a registration-date filter, quick-filter pills, a "waiting N days" chip on submitted applications, and the number awaiting review in the sidebar |
| 17 | Admin client detail | `Views/Admin/Client.cshtml`: a "why" panel for a rejected or returned application (1.3.1), readiness pill, section tabs with ✓ / ⚠ / ○ icons (one section at a time, or all; 1.3.1), the existing tabs, Reset password |
| 18 | Onboarding stepper with states | `_Stepper.cshtml`: done, current, pending, changes required |
| 19 | Obvious admin assistance, old and new values | The existing banner and audit log, plus "Was: …" on each changed field and a list of changes (`site.js`) |
| 20 | Presentation-ready reports | `Views/Reports/Client.cshtml`: summary cards and an allocation chart; CSV and print as before |
| 21–22 | Split sign-in, landing page | `_AuthLayout.cshtml`, `Views/Account/Login.cshtml` (remember me, forgot password), `Views/Home/Index.cshtml` |
| 23 | Responsive | Offcanvas sidebar below 992px, responsive grids and scrolling tables; TC-170, checked in Edge by `tools/check_ui.py` |
| 24, 30 | Subtle motion, toasts, skeletons | 120–200 ms transitions (off under reduced motion), toasts, skeletons while AI answers load |
| 25 | One icon system | Bootstrap Icons only, self-hosted; no emoji |
| 26–27, 31 | Tables, charts and number conventions | Right-aligned tabular numbers, signed and coloured gains and losses, pagination; Chart.js on the tokens (ADR-009) |
| 28–29 | Empty and error states | `_EmptyState`; `/Home/Status/{code}` and `/Home/Error` with no technical detail |
| 32 | Accessibility | Contrast, focus ring, skip link, labels, reduced motion, colour never alone; DESIGN §15.5 |
| 33 | Security UX | "Simulation" badge, demo-data banner, AI labels and disclaimers |
| 39, 41 | Review the result as a product designer | Screenshots in `docs/screenshots/` (24 onwards for the new pages; the earlier ones retaken in the new design); browser checks TC-164 to TC-172 and TC-175 (`tools/check_ui.py`) |

## 18. AI engineering upgrade (the professor's brief, 13 Oct 2026)

From the "FINAL MASTER PROMPT" in `Road map to built for the AiWealthSimulator.docx` (page 29 on). Audit:
[01-STAGE1-AUDIT.md](../ai-platform/01-STAGE1-AUDIT.md); design: [02-STAGE2-DESIGN.md](../ai-platform/02-STAGE2-DESIGN.md).

| # | Requirement | Status | Evidence |
|---|---|---|---|
| R18.1 | **Advanced RAG with citation grounding**: ingestion (validation, extraction, chunking with overlap, metadata, versions, duplicates, re-indexing, removal, run reports), local embeddings, hybrid retrieval with thresholds, deduplication and traces, structured citations validated against the retrieved chunks, abstention, a RAG evaluation | ☑ | `Services/Rag/*`, `Data/KnowledgeRepository.cs` (VECTOR(768), VECTOR_DISTANCE), `SQL Scripts/06_AiPlatform.sql`, `KnowledgeBase/`, [ADR-012](../decisions/ADR-012-rag-in-sql-server-with-citation-validation.md); `RagTests.cs` (extraction, chunking, BM25, guards, citations, the knowledge contract on both stores), `Tests/AIWealthSimulator.Eval --rag` with `rag-cases.v1.json`; reports `docs/ai-eval/rag-retrieval.md` and `rag-answers-*.md` |
| R18.2 | **AI middleware and hooks**: pre-processing guardrails (validation, authorisation, injection, sensitive data, routing, budget), tool-calling hooks (allowlist, argument validation, ownership), post-generation validation (schema, citations, figures, sensitive output, policy), fallback, stored execution traces shown to admins | ☑ | `Services/Pipeline/*`, `Data/AiTraceRepository.cs`, `AIService` (every feature runs through `IAiPipeline`), [ADR-013](../decisions/ADR-013-ai-middleware-hook-pipeline.md); `AiPipelineTests.cs` (22 tests: every blocked path, the order, the trace on both stores), `WebAppTests.The_learning_assistant_answers_with_checked_citations_refuses_injection_and_each_request_leaves_a_trace` |
| R18.3 | **LoRA/QLoRA fine-tuning and local serving**: versioned six-task dataset, QLoRA on a compatible open model, real training and validation loss, adapters and checkpoints, held-out base-versus-fine-tuned evaluation, GGUF conversion and an Ollama model | ◐ | In progress, built by a second Claude session on the `finetune` branch (design §4, ADR-014): QLoRA on Qwen2.5-3B-Instruct on a free cloud T4, served locally as `aiwealth-tutor:3b-ft` and compared with `qwen2.5:3b`. Done here: the hardware audit and CPU pilot (the reason for the GPU), the tutor's prompts and checks in the app (`Services/Tutor`), which the dataset and the evaluation use, the serving hook (`LocalAi:TutorModel`), and the lab pages that import its runs, exports and evaluations |
| R18.4 | **AI Laboratory**: knowledge base, retrieval tester, traces, evaluations, training runs with real losses, model versions, serving status, predictions; every number from a real execution | ☑ | `Controllers/AiLabController.cs`, `Views/AiLab/*`, `Services/AiLab/ArtifactSync.cs`, `Data/AiLabRepository.cs`; `WebAppTests.The_AI_laboratory_*`, `The_lab_shows_training_runs_*`, `AiLabTests.cs` |
| R18.5 | **MLP risk classifier** (extra, kept separate from the language model) | ☑ | `LocalAI/ml/train_risk_mlp.py`, `Services/AiLab/RiskMlp.cs` (forward pass in C#), `/AiLab/Predict`; first run: test accuracy 95.1% against the questionnaire rule's 87.2% on synthetic investors; `RiskMlpTests` |
| R18.6 | **Client learning assistant** with cited answers (quizzes and Socratic tutoring come with the fine-tuned tutor) | ◐ | `/Learn`, `POST /AI/Learn`, `AIService.LearnAsync`; cited answers are done; quiz and tutoring modes wait for the tutor model (R18.3) |
| R18.7 | WealthNest visual reference applied selectively; operations modules (tickets, mandates, bank approval, RM master, family accounts) | ☐ | Deferred by the owner's priorities (13 Oct 2026): after the three mandatory requirements |

## Decisions

Changes to the brief, with reasons. The owner asked for these calls to be made without waiting.

| Date | Decision | Why |
|---|---|---|
| 2026-09-26 | Evolve the existing `AIWealthSimulator` project instead of starting a new one | Chosen by the owner. The brief assumed there was no project yet |
| 2026-09-26 | Install SQL Server Express, sqlcmd, SSMS, GitHub CLI and Visual Studio 2026 Community on this PC | Chosen by the owner. None were installed, and the database code can't be checked without SQL Server |
| 2026-09-28 | R3.2: the system allots the demo UCC (`AIW` and 6 digits) at registration and shows it at step 2. The client doesn't type it in | As a broker would. It avoids clashes and made-up codes |
| 2026-09-28 | R13.1: the brief's separate order table is merged into `Transactions` | A simulated order executes at once, so an order table would copy every transaction row |
| 2026-09-28 | R13.1: KYC fields (PAN, date of birth) live on `ClientHolders`, not in a `ClientKYCDetails` table. `DemoClients` is called `Clients` | KYC belongs to a person, and a joint or minor account has several people. One row per person avoids repeated KYC columns. Everything is demo data, so the prefix added nothing |
| 2026-09-28 | R1.6: the AI is AIWealth Advisor, a private local Ollama model on this PC (7B by default, 3B for slow PCs), not a paid cloud API. When it isn't running, a rule-based mock mode answers | Free, no key to manage, and no client data leaves the PC. The app still works without the model |
| 2026-09-28 | R13.9: `appsettings.json` is committed with its connection string | It uses Windows authentication to `.\SQLEXPRESS`, so there is no user name or password in it. Anything secret goes in user secrets or `ConnectionStrings__WealthDb` |
| 2026-09-28 | R14.2: the database backup `Database/AIWealthSimulatorDB.bak` is committed | The owner asked for it. The repo is private (the GitHub API returns 404 without sign-in), and the backup holds synthetic data only: every email in it ends `@aiwealth.local` |
| 2026-09-28 | R7.10: there is no exception or override path at all. Verify and Mark Investment Ready always run the full readiness check | Nothing can skip a check, so there is nothing to record. The only allowances are rules every client gets: nominee opt-out, the optional bank proof, and an optional PAN for a minor |
| 2026-09-30 | R17.1: stocks are a second `InstrumentType` in `MutualFundSchemes`, not a new table | A stock needs everything a fund already has (daily synthetic prices, holdings, the ledger, P&L, stress tests, NAV top-up, seed parity). One table reuses all of it, and the ER diagram gains only one column. The table keeps its name, so every foreign key to it stays as it was |
| 2026-09-30 | R17.2: suggestions are fixed rules in `SuggestionEngine`, labelled "educational, not investment advice", and the model only explains them | So R12.1 still holds: the AI never does the calculations and never approves. The same inputs always give the same suggestions, each with its reason, and a suggested order goes through the same server checks (readiness, minimums, holdings, the risk tick) as any other |
| 2026-10-06 | R17.3: the redesign changes no table, column or constraint. The admin password reset is logged as an `AdminActivityLog` "Note"; theme and hide-amounts choices are kept in the browser | A schema change would force every existing database to be rebuilt. The CHECK constraint on `AdminActivityLog.Action` stays as it is |
| 2026-10-06 | R17.3: no date filter on the admin client list; the new activity log has date filters instead | The filter needs a change to `usp_SearchClients`, which existing databases would only get from a rebuild. **Reversed 2026-10-07 (1.3.1)**, see below |
| 2026-10-07 | R17.3: the admin client list gets its date filter after all; the app updates an existing database's stored procedures at start-up | Script 04 is all `CREATE OR ALTER` and holds no data, so rerunning it is safe. The app reruns it only when `usp_SearchClients` lacks `@CreatedFrom`, and logs that no data changed. No table changes |
| 2026-10-06 | R17.3: AUM, fund launch date, ratings and benchmark indices are not shown | The data doesn't exist, and the redesign brief says to show only data that does |
| 2026-10-06 | R17.3: the CSP stays `script-src 'self'`; the early theme script is a file (`theme.js`), and fonts and icons are self-hosted | No CSP exceptions, and the app still works offline (ADR-011) |
| 2026-10-13 | R18.1: vectors live in SQL Server 2025 (`VECTOR(768)`, `VECTOR_DISTANCE`), BM25 in C#; embeddings from `nomic-embed-text` on the project Ollama | One database through ADO.NET; full-text search isn't installed on Express; nomic was best on a measured comparison (ADR-012) |
| 2026-10-13 | R18.1: the evidence floor is 0.65 cosine similarity | Chosen on the RAG dev split; the first guess, 0.55, let every unanswerable test question through |
| 2026-10-13 | R18.2: the copilot keeps its tool-calling route; the learning assistant is the RAG route | The 84-question tool evaluation keeps measuring what it measured; both routes run the same pipeline (ADR-013) |
| 2026-10-13 | R18.2: the copilot is refused by the server for a client who can't invest yet | It was only hidden by the UI before; DESIGN.md already said it never answers for such an account |
| 2026-10-13 | R18.3: LoRA in full precision on the CPU, Qwen2.5-0.5B-Instruct; fine-tuning is built by a second session | The GT 710 can't run current PyTorch CUDA builds, so QLoRA (4-bit, CUDA) isn't possible; the pilot puts one epoch of ~1,500 examples at 3–4 hours |
| 2026-10-13 | R18.3 revised by the owner: QLoRA on Qwen2.5-3B-Instruct on a free cloud T4 (Kaggle); the model is served locally by the project Ollama | The brief names QLoRA, which needs a GPU; a 3B tutor matches the copilot's size; the PC stays free. Serving and every evaluation stay on this PC |
| 2026-10-06 | R17.3: success messages are toasts; errors stay as an inline `alert alert-danger` | An error shouldn't disappear before it is read |
