# AIWealth Simulator: test cases

This is the formal list of test cases for the college submission. Each case says what was tried, what should happen and which automated test proves it. Cases with no automated test are marked **Manual** and give the steps to follow by hand.

## How to read this table

- **Automated test** names are real `class.method` names from `Tests/AIWealthSimulator.Tests`. You can find each one in the code or in the test results file.
- **`WorkflowContract.X`** is written once and runs twice: as `InMemoryWorkflowTests.X` (the built-in demo store) and as `SqlWorkflowTests.X` (SQL Server through the ADO.NET repositories). Both must pass.
- A value in square brackets, such as `[Joint]`, is one row of a data-driven test (an xUnit theory).
- **Actual** is "Pass" when the named tests passed in the run on 28 Sep 2026: 305 passed, 0 failed, 0 skipped, with SQL Server Express available. For a Manual case, write the result and the date in the Actual column when you run it by hand. No manual result is recorded here yet.
- Demo logins for manual cases: client `demo@aiwealth.local` / `Demo@1234` (other demo clients use the same password), admin `admin@aiwealth.local` / `Admin@123`.

## 1. Registration

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-01 | Registration | Valid registration | Open `/Account/Register`. Enter name, a new email, mobile `9765432109`, password `Demo@1234` twice. Submit. | Account created and signed in, sent to `/Onboarding/Kyc`. UCC is `AIW` plus 6 digits. Status is Not started. 9 section rows exist, 3 of them Not applicable. The stored password is a hash, not the typed text. | Pass | `WorkflowContract.Registration_creates_the_login_account_onboarding_and_section_rows`<br>`WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| TC-02 | Registration | Email already registered | Register once, then register again with the same email. | Second attempt refused: "already exists". No second account. | Pass | `WorkflowContract.The_same_email_cannot_register_twice` |
| TC-03 | Registration | Weak password | On `/Account/Register` try `password` (no digit), then `abc1` (under 8 characters). | Form shown again with "Use at least one letter and one number." or the minimum-length error. No account created. | *Manual* | Manual |
| TC-04 | Registration | Other bad input | Try a confirm password that differs, and mobile `1234567890`. | "Passwords do not match." and "Enter a 10-digit Indian mobile number." No account created. | *Manual* | Manual |

## 2. Sign-in and access control

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-05 | Login | Client signs in | Open `/Account/ClientLogin`, sign in as `demo@aiwealth.local`. | Signed in. Client dashboard shows "Investment ready". | Pass | `WorkflowContract.Each_login_page_accepts_only_its_own_role_with_the_same_message_as_a_wrong_password`<br>`WebAppTests.Every_client_page_renders_for_an_investment_ready_client` |
| TC-06 | Login | Admin signs in | Open `/Account/AdminLogin`, sign in as `admin@aiwealth.local`. | Signed in and sent to the admin dashboard. Works on the SQL seed too. | Pass | `WebAppTests.Every_admin_page_renders_for_every_demo_client`<br>`SqlSeedTests.The_seeded_demo_logins_work_through_the_ADO_NET_repositories` |
| TC-07 | Login | Right password, wrong role page | Enter client details on the admin page, then admin details on the client page. | Both refused with "Email or password is incorrect.", the same message as a wrong password, so the page gives nothing away. | Pass | `WebAppTests.A_client_password_does_not_open_the_admin_login_and_an_admin_password_does_not_open_the_client_login`<br>`WorkflowContract.Each_login_page_accepts_only_its_own_role_with_the_same_message_as_a_wrong_password` |
| TC-08 | Login | Lockout | Enter a wrong password 5 times, then the right one. | Account locked for 15 minutes. Even the right password is refused: "Too many wrong passwords". | Pass | `WorkflowContract.Five_wrong_passwords_lock_the_account_even_against_the_right_one` |
| TC-09 | Access | Signed-out visitor opens a protected page | Without signing in, open `/Client/Dashboard`, `/Onboarding/Kyc`, `/Admin`, `/Admin/Clients`, `/Reports/Admin`. | Redirected to the client sign-in page for client pages and the admin sign-in page for admin pages. | Pass | `WebAppTests.Signed_out_visitors_are_sent_to_the_right_sign_in_page` (5 rows) |
| TC-10 | Access | Client opens admin pages | Signed in as a client, open `/Admin`, `/Admin/Clients`, `/Admin/Client/1`, `/Admin/Assist/1/Kyc`, `/Reports/Admin`. | Redirected to `/Account/AccessDenied` each time. | Pass | `WebAppTests.A_client_cannot_open_admin_pages` (5 rows) |
| TC-11 | Security | Form posted without its antiforgery token | Signed in, post to `/Onboarding/Submit` without the hidden token. | 400 Bad Request. Nothing changes. | Pass | `WebAppTests.A_form_posted_without_its_antiforgery_token_is_refused` |
| TC-12 | Security | Headers and landing page | Open `/`. | Response has `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` and a Content-Security-Policy. Page links to both sign-in pages. | Pass | `WebAppTests.Every_response_carries_the_security_headers`<br>`WebAppTests.The_landing_page_offers_separate_admin_and_client_sign_in` |
| TC-13 | Login | Sign out | Signed in, click Sign out. Then press Back and reload. | "You have signed out." shown. Protected pages send you to the sign-in page again. | *Manual* | Manual |

## 3. Onboarding by client type (steps 2 to 7)

Steps: 2 KYC, 3 personal and address (plus the type's own section), 4 nominees, 5 bank, 6 documents, 7 review and submit.

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-14 | Onboarding: Individual | Complete every step and submit | 2: type Individual, PAN, date of birth (18+). 3: father or spouse, occupation, income, Pune address, tax residency India. 4: one nominee at 100%. 5: savings account. 6: the 3 required documents. 7: submit. | Every section complete. Status Submitted for verification, with a submitted date and step 7. | Pass | `WorkflowContract.Every_client_type_can_complete_onboarding_and_submit` [Individual]<br>`RequirementsMatrixTests.Each_client_type_has_its_own_mandatory_documents` [Individual, 3] |
| TC-15 | Onboarding: Individual | Age rule | At step 2 choose Individual with a date of birth in 2012. | Refused: must be "18 or older". An 18th birthday today counts; tomorrow does not; a leap-day birthday is handled. | Pass | `RequirementsMatrixTests.A_minor_must_be_under_18_and_an_individual_18_or_over`<br>`RequirementsMatrixTests.Age_counts_whole_years_on_the_day` (3 rows) |
| TC-16 | Onboarding: Joint | Complete every step and submit | 2: type Joint, holding mode Jointly. 3: personal details plus a second holder (name, date of birth, PAN, relationship Spouse). 4: nominee. 5: savings account. 6: the 4 required documents. 7: submit. | Joint holders section complete. Status Submitted for verification. | Pass | `WorkflowContract.Every_client_type_can_complete_onboarding_and_submit` [Joint]<br>`RequirementsMatrixTests.Each_client_type_has_its_own_mandatory_documents` [Joint, 4] |
| TC-17 | Onboarding: Joint | Change type from Joint to Individual | Complete a Joint application, then save step 2 again as Individual. | The second holder is removed. Joint holders section becomes Not applicable. | Pass | `WorkflowContract.Changing_the_client_type_removes_details_that_no_longer_apply` |
| TC-18 | Onboarding: all | A PAN can be primary on one account only | Save a PAN at step 2 for one client, then the same PAN for another. | Second save refused: "already registered". | Pass | `WorkflowContract.A_PAN_can_be_the_primary_holder_of_only_one_account` |
| TC-19 | Onboarding: NRE/NRO | Complete every step and submit | 2: type NRI. 3: tax residency Abroad, plus NRI details (NRE, United Arab Emirates, Dubai address, passport). 4: nominee. 5: NRE account. 6: the 5 required documents. 7: submit. | NRI section complete. Status Submitted for verification. | Pass | `WorkflowContract.Every_client_type_can_complete_onboarding_and_submit` [NRI]<br>`RequirementsMatrixTests.Each_client_type_has_its_own_mandatory_documents` [NRI, 5] |
| TC-20 | Onboarding: NRE/NRO | Bank account must match NRI details | NRI details say NRE. At step 5 try Savings, then NRO, then NRE. | Savings refused ("NRE or NRO"). NRO refused ("must be NRE"). NRE accepted. | Pass | `RequirementsMatrixTests.An_NRI_account_needs_an_NRE_or_NRO_bank_account_matching_its_details` |
| TC-21 | Onboarding: Minor | Complete every step and submit | 2: type Minor, date of birth 2014, no PAN. 3: personal details plus a guardian (Mother) with a PAN. 4: not shown for a minor. 5: savings account. 6: the 5 required documents. 7: submit. | Guardian section complete, Nominees Not applicable. Status Submitted for verification. | Pass | `WorkflowContract.Every_client_type_can_complete_onboarding_and_submit` [Minor]<br>`RequirementsMatrixTests.Each_client_type_has_its_own_mandatory_documents` [Minor, 5] |
| TC-22 | Onboarding: Minor | Age rule and section rules | At step 2 choose Minor with a date of birth in 2000. | Refused: must be "under 18". Rules: no PAN for the minor, PAN needed for the guardian, no nominees, joint and NRI sections don't apply. | Pass | `RequirementsMatrixTests.A_minor_must_be_under_18_and_an_individual_18_or_over`<br>`RequirementsMatrixTests.Type_specific_sections_apply_only_to_their_type_and_minors_have_no_nominees` |

## 4. Nominees

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-23 | Nominees | Add nominees up to 100% | Add a nominee at 60%, then a second at 40%. | Both saved. Nominees section complete. | Pass | `RequirementsMatrixTests.Nominee_shares_can_never_exceed_100_percent` |
| TC-24 | Nominees | Shares over 100% | With 60% already given, add a nominee at 50%. | Refused: "at most 40%". | Pass | `RequirementsMatrixTests.Nominee_shares_can_never_exceed_100_percent` |
| TC-25 | Nominees | Edit a nominee | Sign in as `anita@aiwealth.local`. On `/Onboarding/Nominees` click Edit on a nominee, change the share, save. | Same nominee updated, no duplicate added. Share rule still applies. | *Manual* | Manual |
| TC-26 | Nominees | Remove a nominee | On `/Onboarding/Nominees` click Remove on a nominee. | "Nominee removed." The section is incomplete again if shares no longer reach 100%. | *Manual* | Manual |
| TC-27 | Nominees | Opt out of nomination | On `/Onboarding/Nominees` choose not to add a nominee. | "Your choice not to add a nominee is recorded." Any nominees are removed. The section counts as complete and you move to Bank. | *Manual* | Manual |
| TC-28 | Nominees | More than 3 nominees | Add three nominees whose shares total 100% or less, then try a fourth. | Refused: "You can add up to 3 nominees." | *Manual* | Manual |

## 5. Documents

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-29 | Documents | Upload a valid PDF | Upload each required document as a real PDF. | Accepted. The file type is taken from the file's content, not its name. | Pass | `DocumentValidatorTests.A_real_PDF_passes_and_its_type_comes_from_the_content`<br>`WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| TC-30 | Documents | Wrong file type | Upload an `.exe` renamed to `.pdf`, a PDF renamed to `.png`, and an empty file. | All three refused with an error. Nothing stored. | Pass | `DocumentValidatorTests.Files_whose_contents_are_not_what_they_claim_are_refused` (3 rows) |
| TC-31 | Documents | File too big | Upload a PDF over 2 MB. | Refused: "2 MB". The upload page also stops reading at 2 MB ("The file is larger than 2 MB."). | Pass | `DocumentValidatorTests.Files_over_2_MB_are_refused` (the upload page's own check is manual) |
| TC-32 | Documents | Unsafe file name | Upload a file named `..\..\C:\secret\pass<>port.pdf`. | Stored as `passport.pdf`: folders and unsafe characters removed. | Pass | `DocumentValidatorTests.File_names_lose_folders_and_unsafe_characters` |
| TC-33 | Documents | Replace a document | Upload a new identity proof over the old one. | The new file replaces the old one. The owner can download it; another client can't. | Pass | `WorkflowContract.A_new_document_replaces_the_old_one_and_only_its_owner_can_download_it` |

## 6. Review and submit

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-34 | Submit | Submit a complete application | Finish steps 2 to 6, open `/Onboarding/Review`, click Submit. | No section marked Incomplete. Status Submitted for verification. | Pass | `WorkflowContract.Every_client_type_can_complete_onboarding_and_submit` (4 rows)<br>`WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| TC-35 | Submit | Submit with details missing | Sign in as `anita@aiwealth.local` (In progress). Open Review and submit. | Refused: "Some details are still missing:" followed by each incomplete section and what it needs. | *Manual* | Manual |
| TC-36 | Submit | Edit after submitting | Submit, then try to change the bank details. | Refused: the application is "with operations". | Pass | `WorkflowContract.A_client_cannot_change_details_while_operations_is_reviewing_them` |
| TC-37 | Submit | Each client sees their own status | Sign in as each demo client and open the dashboard and the onboarding pages. | Each dashboard shows that client's status (Not started, In progress, Submitted, Verification in progress, Changes requested, Verified, Rejected). Every page opens. | Pass | `WebAppTests.Every_client_sees_their_own_status_and_the_onboarding_pages` (7 rows) |

## 7. Status transitions

The allowed moves are the table in `OnboardingStatusMachine`. Any other move is refused, whoever asks.

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-38 | Status | Not started to In progress | Save the first onboarding step (client or assisted admin). | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [NotStarted, InProgress]<br>`WorkflowContract.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin` |
| TC-39 | Status | In progress to Submitted for verification | Client submits a complete application. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [InProgress, SubmittedForVerification] |
| TC-40 | Status | Submitted to Verification in progress | Admin starts the review. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [SubmittedForVerification, VerificationInProgress] |
| TC-41 | Status | Verification in progress to Changes requested | Admin flags a section and requests changes. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [VerificationInProgress, ChangesRequested] |
| TC-42 | Status | Changes requested to Submitted | Client fixes the section and resubmits. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [ChangesRequested, SubmittedForVerification] |
| TC-43 | Status | Verification in progress to Verified | Admin verifies every section, then Verify Client. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [VerificationInProgress, Verified] |
| TC-44 | Status | Verified to Investment ready | Admin clicks Mark Investment Ready with notes. | Allowed. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [Verified, InvestmentReady] |
| TC-45 | Status | Investment ready back to Verification in progress | Admin corrects a ready client's details. | Allowed. Investing is paused. | Pass | `StatusMachineTests.The_documented_moves_are_allowed` [InvestmentReady, VerificationInProgress]<br>`WorkflowContract.Correcting_a_verified_client_sends_them_back_to_review_and_pauses_investing` |
| TC-46 | Status | Reject an application | Admin rejects a submitted application, first with a 5-letter reason, then with a full reason. | Short reason refused. Then Rejected. Rejection is final: client and admin edits are both refused. | Pass | `WorkflowContract.A_rejected_application_is_final` |
| TC-47 | Status | Forbidden: skip the review | Try In progress to Verified. | Refused with a business-rule error. | Pass | `StatusMachineTests.Shortcuts_are_refused` [InProgress, Verified] |
| TC-48 | Status | Forbidden: straight to Investment ready | Try Submitted to Investment ready, and Verification in progress to Investment ready. | Both refused. Verify and Mark Investment Ready are separate steps. | Pass | `StatusMachineTests.Shortcuts_are_refused` [SubmittedForVerification, InvestmentReady] and [VerificationInProgress, InvestmentReady] |
| TC-49 | Status | Forbidden: undo a rejection, or reject a ready client | Try Rejected to In progress, and Investment ready to Rejected. | Both refused. | Pass | `StatusMachineTests.Shortcuts_are_refused` [Rejected, InProgress] and [InvestmentReady, Rejected] |
| TC-50 | Status | Move based on an old status | Start the review, then send a second move that still claims the status is Submitted. | Refused with a concurrency error. Two admins can't overwrite each other. | Pass | `WorkflowContract.A_status_move_based_on_an_old_status_is_refused` |
| TC-51 | Status | The table is complete | Check the table itself. | Every status has a row, and every target is a real status. | Pass | `StatusMachineTests.Every_status_is_in_the_table_and_every_target_is_a_real_status` |

## 8. Admin: dashboard and client search

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-52 | Admin | Dashboard counts | Register one client and submit another, then open `/Admin`. | Total clients up by 2. Incomplete onboarding up by 1. Awaiting verification up by 1. | Pass | `WorkflowContract.The_dashboard_counts_clients_in_each_state`<br>`WebAppTests.Admin_search_matches_a_PAN_and_the_dashboard_counts_all_clients` |
| TC-53 | Admin | Search by UCC, PAN or name | On `/Admin/Clients` search a UCC, a PAN in lower case (`dnkpn4410j`), and a surname. | The UCC finds one client. The lower-case PAN finds Arjun Nair. The surname finds every match. | Pass | `WorkflowContract.Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time`<br>`WebAppTests.Admin_search_matches_a_PAN_and_the_dashboard_counts_all_clients` |
| TC-54 | Admin | Filter by client type and status | Filter the list by type Joint, then by status Not started, then Changes requested. | Only matching clients are listed. | Pass | `WorkflowContract.Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time`<br>`WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| TC-55 | Admin | Sort by name and page | Search a surname shared by 4 clients, sort by name A to Z, 2 per page. | Total 4, first page shows 2, starting with "Asha". | Pass | `WorkflowContract.Admin_search_finds_clients_by_UCC_PAN_name_type_and_status_one_page_at_a_time` |
| TC-56 | Admin | Other sort columns and page 2 | On `/Admin/Clients` click the UCC, Type and Registered headings twice each. Then go to page 2. | Order follows the column, the arrow shows the direction, and the filters stay when paging. | *Manual* | Manual |
| TC-57 | Admin | Every client record opens | For each of the 9 demo clients open every tab (overview, onboarding, history, assistance, activity, portfolio, AI), the client's reports and each assisted-edit step. | Every page opens. Farhan (rejected) has no assisted-edit pages. | Pass | `WebAppTests.Every_admin_page_renders_for_every_demo_client` |

## 9. Admin: section review and requesting changes

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-58 | Review | Accept documents and verify sections | Open a submitted client's onboarding tab. Accept each document and verify each section. | Each document Accepted and each section Verified. | Pass | `WebAppTests.Register_onboard_review_correct_verify_activate_and_invest`<br>`WorkflowContract.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| TC-59 | Review | Reject a document | Reject a document without a reason, then with "The scan is blurred." | No reason: refused ("why"). With a reason: document Rejected, Documents section Changes required, status Verification in progress. | Pass | `WorkflowContract.A_rejected_document_sends_the_documents_section_back` |
| TC-60 | Review | Verify an incomplete or unrelated section | Remove a Joint client's second holder, then try to verify Joint holders. Try the same section on an Individual. | Refused: "can't be verified yet" and "doesn't apply". | Pass | `WorkflowContract.An_admin_cannot_verify_a_section_that_is_incomplete` |
| TC-61 | Request changes | Send corrections to the client | Try Request Changes with nothing flagged. Then flag Bank ("The IFSC doesn't match the bank.") and request changes. | First refused ("at least one section"). Then status Changes requested. The client sees the remark, fixes the bank details and resubmits. Submitting before fixing is refused. | Pass | `WorkflowContract.Requested_corrections_go_back_to_the_client_who_fixes_them_and_resubmits`<br>`WebAppTests.Arjun_sees_the_corrections_operations_asked_for` |

## 10. Admin-assisted onboarding

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-62 | Assisted edit | Admin fills in details for a client | As admin, enter a new client's KYC and bank details with a reason for each. | Saved and marked as entered by an admin. The log has field, old value, new value, reason and admin name. The account number shows only as `XXXXXX3456`. A history event is added. Onboarding moves to In progress. | Pass | `WorkflowContract.An_assisted_edit_records_old_and_new_values_the_reason_and_the_admin` |
| TC-63 | Assisted edit | No reason, or nothing changed | Save an assisted edit with an empty reason, then save unchanged data. | Refused: "reason", then "Nothing was changed". On the page: "Give a reason". | Pass | `WorkflowContract.An_assisted_edit_needs_a_reason_and_must_change_something`<br>`WebAppTests.An_assisted_edit_without_a_reason_is_refused` |
| TC-64 | Assisted edit | Assisted edit through the pages, confirmation needed | As admin open `/Admin/Assist/{Anita}/Bank`, enter bank details, a reason, and tick "needs client confirmation". Then sign in as Anita. | "updated on the client" shown. Assistance tab shows `XXXXXX8888`, never the full number, and the reason. Anita's dashboard says "Operations updated your bank account. Please confirm." | Pass | `WebAppTests.An_admin_fills_in_a_stuck_clients_bank_details_and_the_change_is_logged` |
| TC-65 | Assisted edit | Client confirms | Correct a joint holder's date of birth with confirmation needed. Try to verify the section. Client confirms. Verify again. | First verify refused ("hasn't confirmed"). After confirming, verify works and the log says Confirmed. | Pass | `WorkflowContract.A_change_waiting_for_the_clients_confirmation_cannot_be_verified_until_confirmed` |
| TC-66 | Assisted edit | Client disputes | Change a client's city with confirmation needed. Client disputes with "I still live in Pune." | Personal section becomes Changes required and shows the client's comment. | Pass | `WorkflowContract.A_disputed_change_sends_the_section_back_with_the_clients_comment` |
| TC-67 | Assisted edit | Correct an investment-ready client | Change a ready client's address as admin. | Status back to Verification in progress. Investment-ready date cleared. Section Pending review. | Pass | `WorkflowContract.Correcting_a_verified_client_sends_them_back_to_review_and_pauses_investing` |

## 11. Verification and investment readiness

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-68 | Verify | Verify before everything is checked | Start the review of a submitted client, then click Verify Client at once. | Refused: "Not ready to verify". | Pass | `WorkflowContract.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| TC-69 | Verify | Verify a fully checked client | Accept every document and verify every section, then Verify Client. | Status Verified. The client still can't invest. | Pass | `WorkflowContract.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| TC-70 | Readiness | Mark investment ready when not ready | On a submitted, unverified client click Mark Investment Ready. | Refused: "Not ready". | Pass | `WorkflowContract.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server` |
| TC-71 | Readiness | Mark a verified client investment ready | Mark Investment Ready with notes. | Status Investment ready. The admin's name and the notes are recorded. The demo's ready clients all pass the readiness check, and the verified minor can be made ready. | Pass | `WorkflowContract.Verify_and_Mark_Investment_Ready_are_separate_and_each_is_checked_on_the_server`<br>`DemoSeederTests.Every_ready_client_passes_readiness_and_the_verified_minor_can_be_made_ready` |

## 12. Investing

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-72 | Investing | Buy before investment ready | As a Verified (not ready) client, try to buy ₹5,000 of a scheme. | Refused: "investment-ready". | Pass | `WorkflowContract.Investing_is_blocked_until_the_client_is_investment_ready` |
| TC-73 | Investing | Risk questionnaire | Answer the 5 questions on `/Investment/RiskProfile`. | A profile from Conservative to Aggressive, from the score bands. Impossible scores are rejected. | Pass | `RiskProfilerTests.FromScore_maps_each_band_boundary_to_its_profile` (10 rows)<br>`RiskProfilerTests.FromScore_rejects_scores_the_questionnaire_cannot_produce` (2 rows) |
| TC-74 | Investing | Buy a scheme | As a Conservative client, buy a Very High risk scheme (minimum ₹1,000): ₹500 with the risk box ticked, ₹5,000 without it, ₹5,000 with it. | ₹500 refused ("minimum"). No tick refused ("Tick the box"). The third purchase goes through and shows in Holdings. | Pass | `WorkflowContract.A_scheme_riskier_than_the_profile_needs_an_acknowledgement_and_the_minimum_applies`<br>`RiskProfilerTests.IsSuitable_allows_funds_up_to_the_profile_ceiling` (8 rows)<br>`WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| TC-75 | Investing | Redeem more than is held | Buy ₹10,000 at NAV 100, then redeem ₹10,001. | Refused: "redeem up to". Still 100 units and one transaction. | Pass | `WorkflowContract.Redeeming_more_than_is_held_is_refused_and_changes_nothing` |
| TC-76 | Investing | Redeem part, then all | Buy two lots at different NAVs, redeem half the value, then Redeem all. | Half the units carry half the cost (average cost). The realised gain is booked. After Redeem all the holding is closed and the whole ₹20,000 cost is booked. | Pass | `WorkflowContract.Buying_and_redeeming_use_average_cost_and_book_the_realised_gain` |
| TC-77 | SIP | Due SIP instalments | Create a ₹2,000 SIP on the 5th from 5 June 2026. Run due instalments twice (date is 25 Sep 2026). | First run pays 4 instalments (June to September). Second run pays none. Next date 5 Oct 2026, total ₹8,000. | Pass | `WorkflowContract.Due_SIP_instalments_are_paid_once_each_at_that_days_NAV` |
| TC-78 | SIP | Set up a SIP on the page | On `/Investment/Sip` try an amount below the minimum, day 30, a start date in the past, and one over a year away. Then a valid SIP. | "The minimum SIP in this scheme is …", "Choose a day from 1 to 28.", "The first instalment can't be in the past.", "Start the SIP within the next 12 months." The valid SIP is listed as Active. | *Manual* | Manual |
| TC-79 | SIP | Pause and cancel a SIP | Pause an active SIP, resume it, then cancel it. | Status changes each time. A paused or cancelled SIP pays no instalments. | *Manual* | Manual |
| TC-80 | P&L | Profit and loss figures | Sign in as Priya. Open the dashboard and Holdings. | 5 holdings, 2 SIPs, a realised gain on one redemption, 2 goals. Dashboard shows "Realised gain". The allocation groups by asset class and adds to exactly 100%. | Pass | `DemoSeederTests.Priya_has_a_portfolio_SIPs_a_realised_gain_and_two_goals`<br>`WebAppTests.Every_client_page_renders_for_an_investment_ready_client`<br>`PortfolioAllocationTests.Rounded_percentages_still_add_up_to_exactly_100` |
| TC-81 | Transactions | Filter by date and type | Buy in January and March, redeem in March. Filter March, then filter Redemption. | March shows 2 transactions. Redemption shows 1. | Pass | `WorkflowContract.Transactions_can_be_filtered_by_date_and_type` |

## 13. Reports and CSV export

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-82 | Reports | Client and admin reports open | As Priya open `/Reports` and each report (onboarding, verification, investments, holdings, transactions, SIP). As admin open `/Reports/Admin` and each client's reports. | Every report page opens. | Pass | `WebAppTests.Every_client_page_renders_for_an_investment_ready_client`<br>`WebAppTests.Every_admin_page_renders_for_every_demo_client` |
| TC-83 | Reports | Export transactions as CSV | Click Export on the transactions report. Include a scheme whose name starts with `=HYPERLINK(`. | A `text/csv` file with an "Amount (Rs)" column and the amounts. A cell that looks like a formula starts with a quote mark, so a spreadsheet won't run it. | Pass | `WorkflowContract.Transactions_export_as_CSV`<br>`WebAppTests.Every_client_page_renders_for_an_investment_ready_client` |
| TC-84 | Reports | CSV opens correctly in Excel | Export each report and open it in Excel. | Columns line up, ₹ amounts and dates read correctly, and Indian names aren't garbled. | *Manual* | Manual |

## 14. One client can't see another's data

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-85 | Isolation | Another client's document by URL | Find the id of one of Arjun's documents. Sign in as Priya and open `/Onboarding/Document/{id}`. | 404 Not Found. The admin can open it. | Pass | `WebAppTests.A_client_cannot_download_another_clients_document`<br>`WorkflowContract.A_new_document_replaces_the_old_one_and_only_its_owner_can_download_it` |
| TC-86 | Isolation | Admin record by URL | Signed in as a client, open `/Admin/Client/1`. | Access denied. | Pass | `WebAppTests.A_client_cannot_open_admin_pages` [/Admin/Client/1] |
| TC-87 | Isolation | Another client's goal, SIP or nominee by id | As Priya, open `/Investment/Planner/{a goal id that isn't Priya's}`. Post the SIP status form and the remove-nominee form with another client's ids. | Planner shows 404. The SIP and nominee posts change nothing for the other client, because every query also filters by the signed-in client's id. | *Manual* | Manual |

## 15. Planning tools

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-88 | Scenario calculator | Flat SIP | On `/Investment/Calculator` enter ₹10,000 a month, 10 years, 12%. | Invested ₹12,00,000. Final value equals the future value of an annuity due. 10 yearly rows. | Pass | `ScenarioCalculatorTests.A_flat_SIP_matches_the_future_value_of_an_annuity_due` |
| TC-89 | Scenario calculator | Zero return, lump sum and step-up | ₹5,000 a month, 3 years, 0%, lump sum ₹10,000. Then 2 years with a 10% step-up. | First: final value ₹1,90,000, gain 0. Second: year 2 SIP ₹5,500, invested ₹1,26,000. | Pass | `ScenarioCalculatorTests.A_zero_return_gives_back_exactly_what_was_invested_and_a_step_up_raises_each_year` |
| TC-90 | Goal planner | Monte Carlo projection | Open a goal's planner, then add an extra SIP. | With no volatility the result equals the closed-form value. The target is inflated to the goal year. Bands are ordered. A bigger SIP never lowers the chance. The required SIP is the smallest ₹500 step that reaches 80%. | Pass | `SimulationServiceTests.With_zero_volatility_every_percentile_equals_the_closed_form_future_value`<br>`SimulationServiceTests.Target_is_inflated_to_the_goal_year`<br>`SimulationServiceTests.A_bigger_SIP_never_lowers_the_chance_of_success`<br>`SimulationServiceTests.Required_SIP_is_the_smallest_500_rupee_step_that_reaches_the_confidence` |
| TC-91 | Stress test | Market shock | Open `/Investment/StressTest`. | Equity crash applies each asset class's shock to today's value. An unknown scenario is rejected. | Pass | `SimulationServiceTests.Equity_crash_applies_each_asset_class_shock_to_current_value`<br>`SimulationServiceTests.Unknown_stress_scenarios_are_rejected` |

## 16. AI advisor

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-92 | AI grounding | The model states a figure no tool produced | Scripted model calls `get_portfolio`, then answers "You will have ₹9.99 Cr by 2046." | The reply flags ₹9.99 Cr as unverified. ₹7.2 L, 12% and ₹4,00,000 are flagged the same way when no tool gave them. | Pass | `LocalAIServiceTests.Figures_no_tool_produced_are_flagged`<br>`GroundingCheckTests.Figures_that_match_nothing_are_reported` (3 rows) |
| TC-93 | AI grounding | Figures that do come from a tool | Answers quoting ₹5.08 L, ₹5,08,227, 58%, ₹2.54 Cr, 2.54 crore, or a figure from the question. | Not flagged: rounding and lakh/crore forms are recognised. Years and plain counts aren't checked. | Pass | `GroundingCheckTests.Figures_that_match_a_tool_result_pass` (6 rows)<br>`GroundingCheckTests.Figures_from_the_question_count_as_supported`<br>`GroundingCheckTests.Years_and_plain_counts_are_not_checked` |
| TC-94 | AI tools | The tools give the simulator's own numbers | Call `project_goal`, `simulate_sip` and `stress_test` directly. | Results equal what the simulation service computes. Bad input comes back to the model as an error, not a crash. | Pass | `AdvisorToolboxTests.project_goal_returns_exactly_what_the_simulator_computes`<br>`NewAdvisorToolTests.simulate_sip_matches_the_simulator_for_the_same_plan`<br>`AdvisorToolboxTests.Bad_input_is_returned_to_the_model_as_an_error_rather_than_thrown` |
| TC-95 | AI fallback | Local model is down | Make the model throw "connection refused" and ask a question. | Answer from the rules engine: "AIWealth Advisor isn't running", with the client's goal named. | Pass | `LocalAIServiceTests.When_the_model_is_down_the_rules_engine_answers`<br>`OllamaChatModelTests.A_connection_failure_is_reported_as_unavailable` |
| TC-96 | AI fallback | Local AI switched off | Set `LocalAi:Enabled` to false. Ask a question and request insights. | Both answered by rules, saying the AI is "switched off". The model is never called. | Pass | `AIServiceTests.With_the_local_AI_switched_off_the_service_answers_from_rules` |
| TC-97 | AI fallback | Admin AI summary with no model | As admin, request the AI summary for Anita. | JSON with `"source":"rules"` and Anita's name. Her status is unchanged. | Pass | `WebAppTests.The_admin_AI_summary_answers_in_mock_mode_without_changing_anything` |
| TC-98 | AI safety | Cut-off, looping or empty replies | Scripted model: a reply cut off mid-tool-call; a model that calls tools forever; a blank answer. | A cut-off reply never runs its tools. The loop stops at the round limit. A blank answer says "empty answer". | Pass | `LocalAIServiceTests.A_cut_off_reply_never_runs_its_tools`<br>`LocalAIServiceTests.The_loop_stops_after_the_maximum_number_of_tool_rounds`<br>`LocalAIServiceTests.An_empty_answer_says_so` |
| TC-99 | AI log | Every AI request is logged | Ask "How am I doing?" with the AI off. | One log entry with the question and mode Mock. | Pass | `WorkflowContract.AI_requests_are_logged_with_their_mode` |
| TC-100 | AI evaluation | 80 questions on the demo household | Start the local AI (`LocalAI\start-ai.ps1`), then run `LocalAI\run-eval.ps1`. | Report in `docs/ai-eval/`. A question passes only with the right tools, correct figures, required wording, no unverified figures and nothing unsafe. | 26 Sep 2026: 3b passed 49 of 80, 7b passed 58 of 80 | Not part of `dotnet test`: `Tests/AIWealthSimulator.Eval` |

## 17. Whole workflow and data

| ID | Area | Scenario | Steps | Expected result | Actual | Automated test |
|---|---|---|---|---|---|---|
| TC-101 | End to end | Register, onboard, review, correct, verify, activate and invest, through the real pages | Register Neha Joshi. Fill steps 2 to 6, upload documents, submit. Admin accepts documents, verifies 5 sections, flags Bank and requests changes. Neha sees the remark, fixes the IFSC, resubmits. Admin verifies Bank, Verify Client, Mark Investment Ready. Neha answers the risk questions and buys ₹25,000 of scheme 8. | Each step shows its success message. Status ends at Investment ready. "Purchase of" shown, and the Corporate Bond fund is in Holdings. | Pass | `WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` |
| TC-102 | Data | SQL seed equals the demo world | Build a database from all four SQL scripts and compare it with the built-in demo data. | The same 9 clients, UCCs, types and statuses. Every NAV equal to the C# generator. The demo logins work over ADO.NET. | Pass | `SqlSeedTests.The_SQL_seed_and_the_in_memory_demo_world_have_the_same_clients_and_statuses`<br>`SqlSeedTests.Every_seeded_NAV_matches_the_CSharp_generator_exactly`<br>`SqlSeedTests.The_seeded_demo_logins_work_through_the_ADO_NET_repositories`<br>`DemoSeederTests.The_demo_world_matches_the_SQL_seed_script` (9 rows) |

## Summary

| | Cases |
|---|---|
| Automated, passed on 28 Sep 2026 | 88 |
| Manual, still to be run and recorded | 13 |
| AI evaluation (measured, not pass or fail) | 1 |
| **Total** | **102** |

The manual cases are TC-03, TC-04, TC-13, TC-25, TC-26, TC-27, TC-28, TC-35, TC-56, TC-78, TC-79, TC-84 and TC-87. TC-31 is automated for the validator, but the upload page's own 2 MB cut-off is checked only by hand. Before submission, run each manual case and write the result and date in the Actual column.

The 88 automated cases use 305 test runs in all. Many tests run several times (theories run once per data row, and every `WorkflowContract` test runs on both stores), and some tests, such as the unit tests for INR formatting or the launcher, sit below the level of a test case. [TESTING.md](../TESTING.md) lists every test layer.
