# Database: AIWealthSimulatorDB

This page describes the SQL Server database behind AI Wealth Simulator. It is written for students and for the viva.
The scripts in [`SQL Scripts`](../SQL%20Scripts) are the one true definition. If this page and a script ever disagree,
the script is right.

To set the database up on a new PC, follow [college/SETUP-SSMS.md](college/SETUP-SSMS.md).

## 1. Overview

The app uses one SQL Server database, `AIWealthSimulatorDB`. It has **21 tables** in five groups: **security** (who
can sign in), **client profile** (the people, addresses, nominees, bank account and documents on each account),
**onboarding workflow and audit** (status, section reviews, the client's timeline and the admin audit logs),
**investments** (fund schemes and stocks, daily NAVs and prices, holdings, the transaction ledger, SIPs and goals) and the **AI log**. There is
also one view, one sequence and seven stored procedures. Every person, PAN, UCC, bank account, document and NAV in
the database is **synthetic demo data** made up for an educational simulator. None of it is real.

| Script | What it does |
|---|---|
| `01_CreateDatabase.sql` | Creates the database if it is missing, and turns on `READ_COMMITTED_SNAPSHOT`, so a report reads the last committed version of a row instead of waiting for someone who is saving |
| `02_CreateTables.sql` | **Drops** the view, all 21 tables and the sequence, then creates them again. All data is lost |
| `03_SeedDemoData.sql` | Inserts the demo people, schemes, stocks, NAV history, SIPs, transactions and goals, in one transaction |
| `04_StoredProcedures.sql` | Creates the seven stored procedures with `CREATE OR ALTER`, so it is safe to run again |
| `05_SampleQueries.sql` | Optional, read-only queries for exploring the data (for example in the viva) |

The scripts say they are written for SQL Server 2019 or later (Express, Developer or LocalDB).

They need `QUOTED_IDENTIFIER` on, because two tables have filtered unique indexes (`UX_ClientHolders_PrimaryPan` and
`UX_ClientDocuments_Current`). SSMS and the app turn it on for you. `sqlcmd` does not, so give it `-I` as well as `-C`:

```powershell
sqlcmd -S .\SQLEXPRESS -E -C -I -i "SQL Scripts\01_CreateDatabase.sql"
foreach ($f in "02_CreateTables", "03_SeedDemoData", "04_StoredProcedures") {
    sqlcmd -S .\SQLEXPRESS -E -C -I -d AIWealthSimulatorDB -i "SQL Scripts\$f.sql"
}
```

## 2. Entity-relationship diagram

The diagram shows every table with its primary key (PK), foreign keys (FK), unique keys (UK) and a few important
columns. Full column lists are in `02_CreateTables.sql` and in section 3.

How to read the lines: `||` means "exactly one", `|o` means "zero or one", `o{` means "zero or more". For example,
`Users ||--o| Clients` means each client has exactly one login, and a login has zero or one client account (admins
have none). A line starting `|o` comes from a foreign key that allows NULL.

```mermaid
erDiagram
    Roles ||--o{ Users : "role of"
    Users ||--o| Clients : "logs in as"

    Clients ||--o{ ClientHolders : "has people"
    Clients ||--o| ClientPersonalDetails : has
    Clients ||--o| ClientNriDetails : "has, NRI only"
    Clients ||--o{ ClientNominees : names
    Clients ||--o| ClientBankDetails : "links one"
    Clients ||--o{ ClientDocuments : uploads

    Clients ||--o| ClientOnboarding : "goes through"
    Clients ||--o{ OnboardingSectionStatus : "reviewed per section"
    Clients ||--o{ ClientVerificationHistory : "has timeline"
    Clients ||--o{ AdminAssistanceLog : "assisted in"
    Clients |o--o{ AdminActivityLog : about

    Clients ||--o{ PortfolioHoldings : holds
    Clients ||--o{ SIPPlans : sets
    Clients ||--o{ Transactions : makes
    Clients ||--o{ Goals : plans
    Clients |o--o{ AIAnalysisLogs : about

    MutualFundSchemes ||--o{ NAVHistory : "priced daily"
    MutualFundSchemes ||--o{ PortfolioHoldings : "held in"
    MutualFundSchemes ||--o{ SIPPlans : "invested by"
    MutualFundSchemes ||--o{ Transactions : "traded in"
    SIPPlans |o--o{ Transactions : "pays instalments"

    Users ||--o{ ClientHolders : "last updated"
    Users ||--o{ ClientPersonalDetails : "last updated"
    Users ||--o{ ClientNriDetails : "last updated"
    Users ||--o{ ClientNominees : "last updated"
    Users ||--o{ ClientBankDetails : "last updated"
    Users ||--o{ ClientDocuments : uploaded
    Users |o--o{ ClientDocuments : reviewed
    Users |o--o{ ClientOnboarding : verified
    Users |o--o{ ClientOnboarding : "marked ready"
    Users |o--o{ ClientOnboarding : rejected
    Users |o--o{ OnboardingSectionStatus : reviewed
    Users |o--o{ OnboardingSectionStatus : "last edited"
    Users ||--o{ ClientVerificationHistory : acted
    Users ||--o{ AdminAssistanceLog : "admin made"
    Users ||--o{ AdminActivityLog : "admin did"
    Users ||--o{ AIAnalysisLogs : asked

    Roles {
        tinyint RoleId PK
        nvarchar RoleName UK "Admin or Client"
    }
    Users {
        int UserId PK
        tinyint RoleId FK
        nvarchar Email UK
        nvarchar PasswordHash "salted PBKDF2 hash"
        int FailedLoginCount
        datetime2 LockoutEndsAt
    }
    Clients {
        int ClientId PK
        int UserId FK, UK
        varchar DemoUcc UK "AIW plus UccSequence"
        varchar ClientType "Individual Joint NRI Minor"
        varchar RiskProfile
    }
    ClientHolders {
        int HolderId PK
        int ClientId FK "unique with HolderRole"
        varchar HolderRole "Primary Second Third Guardian"
        char PanDemo "unique for Primary"
        int UpdatedByUserId FK
    }
    ClientPersonalDetails {
        int ClientId PK, FK
        varchar TaxResidency "India or Abroad"
        int UpdatedByUserId FK
    }
    ClientNriDetails {
        int ClientId PK, FK
        char NriAccountType "NRE or NRO"
        int UpdatedByUserId FK
    }
    ClientNominees {
        int NomineeId PK
        int ClientId FK
        decimal SharePercent
        int UpdatedByUserId FK
    }
    ClientBankDetails {
        int BankDetailsId PK
        int ClientId FK, UK "one account per client"
        char AccountNumberLast4
        int UpdatedByUserId FK
    }
    ClientDocuments {
        int DocumentId PK
        int ClientId FK
        varchar DocumentType
        bit IsCurrent "one current file per type"
        varchar ReviewStatus
        int ReviewedByUserId FK
        int UploadedByUserId FK
    }
    ClientOnboarding {
        int ClientId PK, FK
        varchar Status "eight statuses"
        tinyint CurrentStep "1 to 7"
        int VerifiedByUserId FK
        int InvestmentReadyByUserId FK
        int RejectedByUserId FK
    }
    OnboardingSectionStatus {
        int ClientId PK, FK
        varchar SectionCode PK "nine sections"
        varchar ReviewStatus
        int ReviewedByUserId FK
        int LastEditedByUserId FK
    }
    ClientVerificationHistory {
        bigint HistoryId PK
        int ClientId FK
        varchar EventType
        int ActorUserId FK
    }
    AdminAssistanceLog {
        bigint AssistanceId PK
        uniqueidentifier BatchId "rows saved together"
        int ClientId FK
        int AdminUserId FK
    }
    AdminActivityLog {
        bigint ActivityId PK
        int AdminUserId FK
        int ClientId FK "may be NULL"
        varchar Action
    }
    MutualFundSchemes {
        int SchemeId PK
        varchar SchemeCode UK
        varchar InstrumentType "MutualFund or Stock"
        varchar AssetClass
    }
    NAVHistory {
        int SchemeId PK, FK
        date NavDate PK
        decimal Nav
    }
    PortfolioHoldings {
        int ClientId PK, FK
        int SchemeId PK, FK
        decimal Units
        decimal InvestedAmount
    }
    SIPPlans {
        int SipPlanId PK
        int ClientId FK
        int SchemeId FK
        varchar Status
    }
    Transactions {
        bigint TransactionId PK
        int ClientId FK
        int SchemeId FK
        int SipPlanId FK "SIP rows only"
        varchar TransactionType
    }
    Goals {
        int GoalId PK
        int ClientId FK
    }
    AIAnalysisLogs {
        bigint AiLogId PK
        int UserId FK
        int ClientId FK "may be NULL"
        varchar Feature
    }
```

Two notes on the diagram:

- `Clients` to `ClientOnboarding` is drawn as "zero or one" because that is what the foreign key allows. In practice
  the app always creates the onboarding row in the same transaction as the client (see `RegisterClientAsync` in
  section 6.3), so every client has one.
- No foreign key uses `ON DELETE CASCADE`. To delete a client you would have to delete its child rows first. The app
  never deletes clients.

## 3. Table reference

**Naming.** Constraint names show what they are: `PK_` primary key, `FK_` foreign key, `UQ_` unique constraint,
`UX_` unique index, `IX_` ordinary index, `CK_` check constraint, `DF_` default.

**Common patterns.**

- Every timestamp is `DATETIME2(0)` (to the second). Most have a default of `SYSUTCDATETIME()`.
- Every client-profile table has `EnteredByRole` (`'Client'` or `'Admin'`), `UpdatedByUserId` (FK to `Users`) and
  `UpdatedAt`, so you can always see who last changed the data.
- Text values in the CHECK constraints must match the constants in `Models/Constants.cs` (the script says so at the top).

### 3.1 Security

#### Roles

The two roles.

- **Key:** `RoleId TINYINT` PK (not an identity: the seed inserts 1 = Admin, 2 = Client).
- **Constraints:** `RoleName` is unique (`UQ_Roles_RoleName`).

#### Users

One row per login, for admins and clients.

- **Key:** `UserId INT IDENTITY` PK. `RoleId` FK to `Roles`.
- **Columns:** `FullName`, `Email`, `Mobile`, `PasswordHash`, `IsActive`, `FailedLoginCount`, `LockoutEndsAt`,
  `CreatedAt`, `LastLoginAt`.
- **Constraints:**
  - `Email` is unique (`UQ_Users_Email`). The app stores emails in lower case.
  - `Mobile` must be 10 digits starting 6 to 9 (`CK_Users_Mobile`).
  - `PasswordHash` holds an ASP.NET Core `PasswordHasher` hash (PBKDF2, salted), never the password.
  - Defaults: `IsActive = 1`, `FailedLoginCount = 0`, `CreatedAt = SYSUTCDATETIME()`.
  - `LockoutEndsAt` is set after 5 wrong passwords in a row (column comment).

### 3.2 Client profile

#### Clients

One row per client account. Linked one-to-one with a login.

- **Key:** `ClientId INT IDENTITY` PK. `UserId` FK to `Users`, and unique (`UQ_Clients_UserId`), which makes it one-to-one.
- **Columns:** `DemoUcc`, `ClientType`, `HoldingMode`, `RiskProfile`, `RiskScore`, `RiskProfiledAt`, `CreatedAt`.
- **Constraints:**
  - `DemoUcc` is unique and has the default `CONCAT('AIW', NEXT VALUE FOR dbo.UccSequence)`, so the database hands
    out AIW100001, AIW100002 and so on. The app never makes up a UCC.
  - `ClientType` is NULL until chosen, then `'Individual'`, `'Joint'`, `'NRI'` or `'Minor'`.
  - `HoldingMode`: `'Single'`, `'Jointly'` or `'AnyoneOrSurvivor'`.
  - `RiskProfile`: `'Conservative'`, `'Moderate'`, `'Balanced'`, `'Growth'` or `'Aggressive'`. `RiskScore` 5 to 20.
- **Index:** `IX_Clients_Type (ClientType)`.

#### ClientHolders

Every person on an account: the primary holder, joint holders (second and third) and a minor's guardian. KYC facts
(date of birth, demo PAN) belong to a person, so they are stored here rather than in a separate KYC table.

- **Key:** `HolderId INT IDENTITY` PK. `ClientId` FK to `Clients`. `UpdatedByUserId` FK to `Users`.
- **Columns:** `HolderRole`, `FullName`, `DateOfBirth`, `Gender`, `PanDemo`, `RelationshipToPrimary`, `Mobile`, `Email`.
- **Constraints:**
  - `HolderRole`: `'Primary'`, `'Second'`, `'Third'` or `'Guardian'`. `(ClientId, HolderRole)` is unique, so each role
    appears at most once per account.
  - `PanDemo` must look like a PAN: 5 letters, 4 digits, 1 letter (`CK_ClientHolders_Pan`). It may be NULL (a minor has none).
  - `Gender`: `'Male'`, `'Female'` or `'Other'`.
- **Indexes:**
  - `UX_ClientHolders_PrimaryPan`: a **filtered unique index** on `PanDemo WHERE HolderRole = 'Primary' AND PanDemo IS NOT NULL`.
    A PAN can be the primary holder of only one account, but the same person may still be a joint holder elsewhere.
  - `IX_ClientHolders_Pan (PanDemo) INCLUDE (ClientId)`, for the admin search by PAN.

#### ClientPersonalDetails

Address, occupation, income band and tax residency. Zero or one row per client.

- **Key:** `ClientId` is both the PK and the FK to `Clients` (this is how a one-to-one table is made).
- **Columns:** `FatherOrSpouseName`, `Occupation`, `AnnualIncomeBand`, `AddressLine1`, `AddressLine2`, `City`, `State`,
  `Pincode`, `TaxResidency`.
- **Constraints:** `Pincode` is 6 digits not starting with 0. `TaxResidency`: `'India'` or `'Abroad'`. The Indian
  address columns may be NULL (optional for NRIs).

#### ClientNriDetails

Extra details for NRI clients. Zero or one row per client.

- **Key:** `ClientId` PK and FK to `Clients`.
- **Columns:** `NriAccountType`, `CountryOfResidence`, `OverseasAddress`, `OverseasCity`, `PassportNumberDemo`.
- **Constraints:** `NriAccountType`: `'NRE'` or `'NRO'`. `CountryOfResidence` must not be India. `PassportNumberDemo`
  is 1 letter and 7 digits.

#### ClientNominees

The people who would receive the investments.

- **Key:** `NomineeId INT IDENTITY` PK. `ClientId` FK to `Clients`.
- **Columns:** `FullName`, `Relationship`, `DateOfBirth`, `SharePercent`, `GuardianName` (needed when the nominee is a minor).
- **Constraints:** `SharePercent` is more than 0 and at most 100. The database does not check how many nominees there
  are or that the shares add up to 100; `Services/OnboardingService.cs` and `Services/OnboardingRequirements.cs` do.
- **Index:** `IX_ClientNominees_ClientId`.

#### ClientBankDetails

The linked bank account. Only the last 4 digits of the account number are kept.

- **Key:** `BankDetailsId INT IDENTITY` PK. `ClientId` FK to `Clients` and **unique** (`UQ_ClientBankDetails_ClientId`):
  one linked account per client in the demo.
- **Columns:** `AccountHolderName`, `BankName`, `AccountNumberLast4`, `IFSC`, `AccountType`.
- **Constraints:** `AccountNumberLast4` is 4 digits. `IFSC` is 4 letters, a zero, then 6 letters or digits.
  `AccountType`: `'Savings'`, `'Current'`, `'NRE'` or `'NRO'`.

#### ClientDocuments

Uploaded demo documents. The file itself is stored in the table (at most 2 MB), so a backup holds everything.

- **Key:** `DocumentId INT IDENTITY` PK. `ClientId` FK to `Clients`. `UploadedByUserId` FK to `Users`.
  `ReviewedByUserId` FK to `Users` (NULL until reviewed).
- **Columns:** `DocumentType`, `OriginalFileName`, `ContentType`, `SizeBytes`, `Sha256 BINARY(32)`, `Content VARBINARY(MAX)`,
  `IsCurrent`, `ReviewStatus`, `ReviewRemarks`, `ReviewedAt`, `UploadedByRole`, `UploadedAt`.
- **Constraints:**
  - `DocumentType`: `'IdentityProof'`, `'AddressProof'`, `'Photograph'`, `'BankProof'`, `'JointHolderIdentityProof'`,
    `'PassportCopy'`, `'OverseasAddressProof'`, `'MinorAgeProof'` or `'GuardianIdentityProof'`.
  - `ContentType`: `'application/pdf'`, `'image/jpeg'` or `'image/png'`. `SizeBytes` 1 to 2,097,152 (2 MB).
  - `ReviewStatus`: `'Pending'` (default), `'Accepted'` or `'Rejected'`. `IsCurrent` defaults to 1.
- **Index:** `UX_ClientDocuments_Current`: a **filtered unique index** on `(ClientId, DocumentType) WHERE IsCurrent = 1`.
  A client has only one current document of each type. When a new file is uploaded, the old row is set to
  `IsCurrent = 0` and kept for history.

### 3.3 Onboarding workflow and audit

#### ClientOnboarding

Where each client is in onboarding. Zero or one row per client (the app always creates it).

- **Key:** `ClientId` PK and FK to `Clients`. `VerifiedByUserId`, `InvestmentReadyByUserId` and `RejectedByUserId` are
  FKs to `Users` (NULL until used).
- **Columns:** `Status`, `CurrentStep`, `NomineeDecision`, `StartedAt`, `SubmittedAt`, `VerifiedAt`,
  `InvestmentReadyAt`, `InvestmentReadyNotes`, `RejectedAt`, `RejectionReason`, `UpdatedAt`.
- **Constraints:**
  - `Status` defaults to `'NotStarted'`. Allowed: `'NotStarted'`, `'InProgress'`, `'SubmittedForVerification'`,
    `'VerificationInProgress'`, `'ChangesRequested'`, `'Verified'`, `'InvestmentReady'`, `'Rejected'`.
  - `CurrentStep` is 1 to 7 and defaults to 2 (registration is step 1).
  - `NomineeDecision`: `'Nominate'` or `'OptOut'` (NULL until chosen).
- **Index:** `IX_ClientOnboarding_Status`, for the dashboard counts and the search filter.

#### OnboardingSectionStatus

The admin's review of each onboarding section: nine rows per client. Whether a section is *complete* is not stored;
the app works it out from the data (`Services/OnboardingRequirements.cs`), so it can never go out of date.

- **Key:** composite PK `(ClientId, SectionCode)`. `ClientId` FK to `Clients`. `ReviewedByUserId` and
  `LastEditedByUserId` FKs to `Users`.
- **Columns:** `ReviewStatus`, `ReviewRemarks`, `ReviewedAt`, `LastEditedByRole`, `LastEditedAt`, `AwaitingClientConfirmation`.
- **Constraints:**
  - `SectionCode`: `'Registration'`, `'Kyc'`, `'Personal'`, `'JointHolders'`, `'Nri'`, `'Guardian'`, `'Nominees'`,
    `'Bank'`, `'Documents'`.
  - `ReviewStatus` defaults to `'PendingReview'`. Allowed: `'PendingReview'`, `'Verified'`, `'ChangesRequired'`,
    `'NotApplicable'` (for example, `JointHolders` for an Individual client).
  - `AwaitingClientConfirmation` defaults to 0. It is set when an admin edits a section and asks the client to confirm.

#### ClientVerificationHistory

The client's timeline: every status change, section review, document review and assisted edit. The client can see these.

- **Key:** `HistoryId BIGINT IDENTITY` PK. `ClientId` FK to `Clients`. `ActorUserId` FK to `Users` (who did it).
- **Columns:** `EventType`, `SectionCode`, `FromStatus`, `ToStatus`, `Remarks`, `ActorRole`, `CreatedAt`.
- **Constraints:** `EventType`: `'StatusChanged'`, `'SectionReviewed'`, `'DocumentReviewed'`, `'AssistedEdit'`,
  `'ClientConfirmed'`, `'ClientDisputed'`. `ActorRole`: `'Client'` or `'Admin'`.
- **Index:** `IX_ClientVerificationHistory_Client (ClientId, CreatedAt DESC)`, newest first for the timeline.

#### AdminAssistanceLog

One row for each field an admin changed on a client's behalf, with the old and new value. Rows saved together share
a `BatchId`.

- **Key:** `AssistanceId BIGINT IDENTITY` PK. `ClientId` FK to `Clients`. `AdminUserId` FK to `Users`.
- **Columns:** `BatchId UNIQUEIDENTIFIER`, `SectionCode`, `FieldName`, `OldValue`, `NewValue`, `Reason`,
  `RequiresClientConfirmation`, `ClientResponse`, `ClientComment`, `ClientRespondedAt`, `CreatedAt`.
- **Constraints:** `Reason` must be at least 5 characters (`CK_AdminAssistanceLog_Reason`). `ClientResponse`:
  `'Confirmed'` or `'Disputed'` (NULL until the client answers).
- **Indexes:** `IX_AdminAssistanceLog_Client (ClientId, CreatedAt DESC)` and `IX_AdminAssistanceLog_Batch (BatchId)`.

#### AdminActivityLog

The internal admin audit trail: notes, record views, exports and AI summaries. Clients never see it.

- **Key:** `ActivityId BIGINT IDENTITY` PK. `AdminUserId` FK to `Users`. `ClientId` FK to `Clients`, **nullable**
  (an export is not about one client).
- **Columns:** `Action`, `Details`, `CreatedAt`.
- **Constraints:** `Action`: `'Note'`, `'ViewedClient'`, `'ExportedReport'`, `'AiSummary'`, `'ViewedDocument'`.
- **Index:** `IX_AdminActivityLog_Client (ClientId, CreatedAt DESC)`.

### 3.4 Investments

#### MutualFundSchemes

The catalogue: the 12 fictional mutual fund schemes and the 15 fictional stocks, and the settings used to generate
their synthetic NAVs and share prices.

- **Key:** `SchemeId INT IDENTITY` PK. `SchemeCode` unique (`UQ_MutualFundSchemes_Code`).
- **Columns:** `SchemeName`, `InstrumentType`, `FundHouse`, `Category`, `AssetClass`, `RiskLevel`, `ExpenseRatio`,
  `MinInvestment`, `MinSipAmount`, `ExitLoad`, `Description`, `StartNav`, `SimulatedReturnPercent`,
  `SimulatedVolatilityPercent`, `IsActive`.
- **Constraints:** `InstrumentType`: `'MutualFund'` or `'Stock'` (`CK_MutualFundSchemes_Type`, default `'MutualFund'`
  from `DF_MutualFundSchemes_Type`). `AssetClass`: `'Equity'`, `'Debt'`, `'Hybrid'`, `'Gold'`, `'Liquid'`.
  `RiskLevel`: `'Low'`, `'Low to Moderate'`, `'Moderate'`, `'Moderately High'`, `'High'`, `'Very High'`. Defaults:
  `MinInvestment = 500`, `MinSipAmount = 500`, `IsActive = 1`.
- **Stocks** (`InstrumentType = 'Stock'`) use the same columns: `Category` is the sector, `AssetClass` is `'Equity'`,
  `RiskLevel` is `'Very High'`, `ExpenseRatio` is 0, `MinInvestment` is 1, `MinSipAmount` is 0 and `ExitLoad` is
  `'None'`. They are bought in whole shares, so a holding's `Units` for a stock is its number of shares. Keeping them
  in this table means `NAVHistory`, `PortfolioHoldings`, `Transactions` and `vw_LatestNav` work for them unchanged;
  `SIPPlans` refers to funds only (the service refuses a SIP for a stock). This column is the only change to the ER
  diagram in version 1.2.

#### NAVHistory

The daily NAV of each scheme, or the daily price of each stock, business days only. Synthetic: made by a formula, never
real market prices (section 5.2).

- **Key:** composite PK `(SchemeId, NavDate)`. `SchemeId` FK to `MutualFundSchemes`.
- **Constraints:** `Nav DECIMAL(18,4)` must be more than 0.
- The PK makes "the latest NAV of a scheme" a fast index seek, which the view `vw_LatestNav` uses.

#### PortfolioHoldings

The running total per client and scheme: how many units they hold and what those units cost.

- **Key:** composite PK `(ClientId, SchemeId)`, both FKs.
- **Columns:** `Units DECIMAL(18,4)`, `InvestedAmount DECIMAL(18,2)` (cost of the units still held), `UpdatedAt`.
- **Constraints:** `Units >= 0` and `InvestedAmount >= 0`, so the database itself refuses a holding that goes negative.
- Updated in the same `SqlTransaction` as the ledger row (section 6).

#### SIPPlans

Monthly SIP (systematic investment plan) instructions.

- **Key:** `SipPlanId INT IDENTITY` PK. `ClientId` FK to `Clients`. `SchemeId` FK to `MutualFundSchemes`.
- **Columns:** `MonthlyAmount`, `DayOfMonth`, `StartDate`, `NextInstalmentDate`, `Status`, `CreatedAt`, `UpdatedAt`.
- **Constraints:** `MonthlyAmount > 0`. `DayOfMonth` 1 to 28 (every month has those days). `Status`: `'Active'`
  (default), `'Paused'`, `'Cancelled'`.
- **Index:** `IX_SIPPlans_Client`.

#### Transactions

The ledger. A simulated order is carried out at once, so the order and its result are one row.

- **Key:** `TransactionId BIGINT IDENTITY` PK. `ClientId`, `SchemeId` FKs. `SipPlanId` FK to `SIPPlans` (nullable).
- **Columns:** `TransactionType`, `Amount`, `Units`, `Nav`, `NavDate`, `CostOfUnitsSold`, `RealizedGain`, `TransactionDate`.
- **Constraints:**
  - `TransactionType`: `'Purchase'`, `'Redemption'` or `'SIP'`. `Amount > 0` and `Units > 0`.
  - `CK_Transactions_Redemption`: a redemption **must** have `CostOfUnitsSold` and `RealizedGain`; other types must
    have both NULL.
  - `CK_Transactions_Sip`: a SIP row **must** point to a SIP plan; other types must not.
- **Indexes:** `IX_Transactions_Client_Date (ClientId, TransactionDate DESC)` and `IX_Transactions_Scheme (SchemeId)`.

#### Goals

Targets for the goal planner.

- **Key:** `GoalId INT IDENTITY` PK. `ClientId` FK to `Clients`.
- **Columns:** `Name`, `TargetAmountToday`, `TargetYear`, `InflationPercent`, `MonthlySip`, `StepUpPercent`,
  `EarmarkPercent`, `CreatedAt`.
- **Constraints:** `TargetAmountToday > 0`, `TargetYear` 2000 to 2100, `InflationPercent` 0 to 20, `MonthlySip >= 0`,
  `StepUpPercent` 0 to 50, `EarmarkPercent` 0 to 100.
- **Index:** `IX_Goals_ClientId`.

### 3.5 AI

#### AIAnalysisLogs

Every AI request, for audit.

- **Key:** `AiLogId BIGINT IDENTITY` PK. `UserId` FK to `Users` (who asked). `ClientId` FK to `Clients` (nullable).
- **Columns:** `Feature`, `Mode`, `ModelName`, `Question`, `Answer NVARCHAR(MAX)`, `ToolsUsed`, `UnverifiedFigures`,
  `DurationMs`, `CreatedAt`.
- **Constraints:** `Feature`: `'ClientAssistant'`, `'Insights'`, `'AdminSummary'`. `Mode`: `'LocalModel'` or `'Mock'`.
  `UnverifiedFigures` defaults to 0.
- **Index:** `IX_AIAnalysisLogs_Client (ClientId, CreatedAt DESC)`.

## 4. View, sequence and stored procedures

### 4.1 View: `dbo.vw_LatestNav`

Returns the latest NAV of each scheme: `SchemeId`, `Nav`, `NavDate`. It uses `CROSS APPLY (SELECT TOP (1) ... ORDER BY
NavDate DESC)`, which is one index seek on the `NAVHistory` primary key per scheme. A scheme with no NAV rows does
not appear, so `InvestmentRepository` joins the view with `LEFT JOIN` and falls back to `StartNav`.

### 4.2 Sequence: `dbo.UccSequence`

`CREATE SEQUENCE dbo.UccSequence AS INT START WITH 100001 INCREMENT BY 1`. The default on `Clients.DemoUcc` takes the
next value and puts `AIW` in front. Because the seed creates the nine clients in a fixed order, the UCCs are always
AIW100001 to AIW100009. A sequence number is not given back if a transaction fails, so a failed registration can leave
a gap in the UCCs. That is normal.

### 4.3 Stored procedures (`04_StoredProcedures.sql`)

Stored procedures are used for the read-heavy queries. Writes that must all succeed or all fail (registration,
buy and redeem, reviews, admin assistance) are done in C# with `SqlTransaction`, so the whole rule is in one place in
the code.

| Procedure | Parameters | Returns | Used by |
|---|---|---|---|
| `usp_SearchClients` | see below | one page of matching clients, plus `@TotalCount` | `AdminRepository.SearchClientsAsync` |
| `usp_GetAdminDashboardCounts` | none | one row: `TotalClients`, `AwaitingVerification` (Submitted plus VerificationInProgress), `IncompleteOnboarding` (NotStarted plus InProgress), `ChangesRequested`, `Verified`, `InvestmentReady`, `Rejected` | `AdminRepository.GetDashboardCountsAsync` |
| `usp_GetClientPortfolio` | `@ClientId INT` | one row per holding with `Units > 0`: `ClientId`, `SchemeId`, `Units`, `InvestedAmount`, `UpdatedAt`, `SchemeName`, `InstrumentType`, `Category`, `AssetClass`, `RiskLevel`, latest `Nav` and `NavDate`, and `RealizedGain` (sum of that scheme's redemptions). Largest value first | `InvestmentRepository.GetHoldingsAsync` |
| `usp_Report_AumByAssetClass` | none | per asset class: `AssetClass`, `Aum` (units times latest NAV), `Invested`, `Investors`, largest first. It adds up every holding with `Units > 0` | `ReportRepository.GetAumByAssetClassAsync` |
| `usp_Report_OnboardingFunnel` | none | five rows `StageOrder`, `Stage`, `Clients`: Registered, Started onboarding, Submitted, Verified, Investment ready. Each stage counts everyone who reached it (from the `StartedAt`, `SubmittedAt` and `VerifiedAt` stamps) | `ReportRepository.GetOnboardingFunnelAsync` |
| `usp_Report_ClientsByTypeAndStatus` | none | `ClientType` (`'NotChosen'` when NULL), `Status`, `Clients` | `ReportRepository.GetClientsByTypeAndStatusAsync` |
| `usp_Report_TopSchemes` | `@Top INT = 5` | `SchemeId`, `SchemeName`, `Category`, `AssetClass`, `Aum`, `Investors` for the `@Top` schemes by AUM | `ReportRepository.GetTopSchemesAsync` |

#### `usp_SearchClients` in detail

This is the admin client search. Filtering, sorting and paging all run on the server, so only one page of rows is
sent to the app.

| Parameter | Type and default | Meaning |
|---|---|---|
| `@SearchText` | `NVARCHAR(100) = NULL` | Matches name, email, mobile or UCC (`LIKE '%text%'`), any holder's name, or any holder's PAN exactly (upper-cased). Blank means no filter |
| `@ClientType` | `VARCHAR(12) = NULL` | Exact client type, or NULL for all |
| `@Status` | `VARCHAR(30) = NULL` | Exact onboarding status, or NULL for all |
| `@SortColumn` | `VARCHAR(20) = 'registered'` | One of `name`, `ucc`, `type`, `registered`, `status`. Anything else becomes `registered` |
| `@SortDescending` | `BIT = 1` | 1 = descending (newest first, Z to A) |
| `@PageNumber` | `INT = 1` | Below 1 becomes 1 |
| `@PageSize` | `INT = 20` | Outside 1 to 100 becomes 20 |
| `@TotalCount` | `INT OUTPUT` | How many clients matched in total, for the pager |

How it works:

1. The matching `ClientId`s go into a temporary table `#Matches`, and `@TotalCount = @@ROWCOUNT`.
2. The page is read from `#Matches` with the display columns: `ClientId`, `DemoUcc`, `FullName`, `Email`, `Mobile`,
   `ClientType`, `CreatedAt`, `Status`, `CurrentStep`, `PrimaryPan`, `SectionsVerified`, `SectionsApplicable`,
   `SectionsNeedingChanges` and `IsInvestmentReady`.
3. **Whitelisted sort.** The sort column is never pasted into the SQL. The `ORDER BY` has one
   `CASE WHEN @SortColumn = '...'` line per column and direction, so only the five known columns can ever be used.
   `ClientId DESC` breaks ties.
4. **Paging.** `OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY`.

In C#, `@TotalCount` is added with `ParameterDirection.Output`. Its value is only filled in after the data reader is
closed, which is why `AdminRepository.SearchClientsAsync` reads it after the `await using` block for the reader.

## 5. Demo data (`03_SeedDemoData.sql`)

The whole seed runs in one transaction (`BEGIN TRANSACTION` ... `COMMIT`, with `SET XACT_ABORT ON`), so it either
loads completely or not at all. It needs empty tables, so run `02` again before running `03` again.

### 5.1 People and logins

All admins use the password **`Admin@123`**. All clients use **`Demo@1234`**. The hashes in the script are ASP.NET
Core `PasswordHasher` (V3) hashes of these documented demo passwords.

| Login (email) | Role | Account | UCC | Type | Status |
|---|---|---|---|---|---|
| `admin@aiwealth.local` | Admin | Operations Admin | | | |
| `verifier@aiwealth.local` | Admin | KYC Verifier | | | |
| `demo@aiwealth.local` | Client | Priya Sharma | AIW100001 | Individual | InvestmentReady: 5 holdings, 2 SIPs, 2 goals, one redemption |
| `rahul@aiwealth.local` | Client | Rahul Kulkarni | AIW100002 | Individual | SubmittedForVerification (documents waiting for review) |
| `anita@aiwealth.local` | Client | Anita Desai | AIW100003 | Individual | InProgress, stopped at step 5 (no bank details or documents yet) |
| `vikram@aiwealth.local` | Client | Vikram and Kavita Mehta | AIW100004 | Joint (anyone or survivor) | VerificationInProgress. An admin corrected Kavita's date of birth (1948 to 1984) and Vikram confirmed it |
| `arjun@aiwealth.local` | Client | Arjun Nair | AIW100005 | NRI (NRE account, UAE) | ChangesRequested: NRI address and a blurred passport copy |
| `lakshmi@aiwealth.local` | Client | Aarav Iyer (minor), guardian Lakshmi Iyer | AIW100006 | Minor | Verified, not yet InvestmentReady |
| `sneha@aiwealth.local` | Client | Sneha Patil | AIW100007 | not chosen | NotStarted |
| `farhan@aiwealth.local` | Client | Farhan Qureshi | AIW100008 | Individual | Rejected (identity document belongs to someone else) |
| `rohan@aiwealth.local` | Client | Rohan and Meera Kapoor | AIW100009 | Joint (jointly) | InvestmentReady: 3 holdings, 1 SIP, 1 goal |

Together they cover all four client types and all eight onboarding statuses. Other seed data:

- 11 holders, 8 personal-details rows, 1 NRI row, 7 nominees and 7 bank accounts.
- 27 documents. Each is a tiny generated PDF that says "SAMPLE DOCUMENT - SYNTHETIC DEMO DATA".
- 81 section-review rows (9 per client), 32 timeline events, 1 assisted edit and 2 admin notes.
- 12 schemes, all from the fictional "Demo Mutual Fund", 3 SIP plans and 3 goals.
- 15 stocks (`InstrumentType = 'Stock'`, codes `AIW-ST-*`), fictional listed companies whose names all end in
  "(Demo)", one per sector: Metals, Power, IT Services, Banking, FMCG, Pharma, Automobiles, Cement, Telecom,
  Chemicals, Renewables, Retail, Infrastructure, Insurance and Logistics. Their fund house is "Synthetic exchange
  (demo)". Start prices run from ₹58 (Sunfield Renewables) to ₹2,350 (Dailyfresh Consumer), with volatility from 16% to
  38%. No demo client holds a stock at the start.
- 54 transactions (6 purchases, 1 redemption and 47 monthly SIP instalments up to 25 September 2026), giving 8
  holdings. The script applies them in date order with a cursor, at the latest NAV on or before each date, so the
  holdings and the ledger agree. The redemption uses average cost to work out the realised gain.

At the end, `03` prints one row: `Users` 11, `Clients` 9, `NavRows`, and `Transactions` 54.

### 5.2 How the synthetic NAV history is made

`NAVHistory` is filled by a formula, not with market data.

- **Dates:** business days (Monday to Friday) from **2 January 2023** to the day the script is run. The SQL finds
  weekdays with `DATEDIFF(DAY, '19000101', date) % 7 < 5`, because 1 January 1900 was a Monday. So the number of
  rows is 27 (12 funds and 15 stocks) times the number of weekdays so far: 26,406 on 30 September 2026, growing by 27
  each weekday. Stocks are priced by exactly the same formula as the funds, each with its own start price, drift and
  volatility.
- **Random-looking numbers without randomness:** for each scheme and date, two numbers between 0 and 1 are made from
  **SHA-256** hashes of text like `AIW-EQ-FC01:20230102:a` and `AIW-EQ-FC01:20230102:b`:
  `(ABS(CAST(HASHBYTES('SHA2_256', text) AS BIGINT) % 1000000007) + 1) / 1000000008.0`.
- **Normal distribution:** the **Box-Muller** method turns the two numbers U1 and U2 into a standard normal number
  `z = SQRT(-2 * LOG(U1)) * COS(2 * PI() * U2)`.
- **Daily return:** `r = (mu - sigma^2/2)/252 + sigma/SQRT(252) * z`, where `mu` is `SimulatedReturnPercent / 100`
  and `sigma` is `SimulatedVolatilityPercent / 100` from the scheme row.
- **NAV:** `StartNav * EXP(running sum of r)`, rounded to 4 decimal places.

Because nothing is random, the same scheme and date always give the same NAV on every PC.

`Models/NavGenerator.cs` does the same calculation in C#. It copies two SQL Server details on purpose: the
`CAST(... AS BIGINT)` keeps the last 8 bytes of the hash, read big-endian, and SQL Server keeps only 12 decimal places
of the division (it cuts off, it does not round). The C# code is used in three places:

- The **in-memory demo store** (`Data/DemoDataStore.cs`, filled by `Data/DemoSeeder.cs`) builds its NAVs with it, so
  demo mode shows exactly the same prices as SQL Server.
- `Services/NavTopUpService.cs` runs at start-up and adds the NAVs for any weekdays since the database was seeded, so
  prices never go stale. It inserts them with `SqlBulkCopy`.
- The tests. `Tests/AIWealthSimulator.Tests/SqlSeedTests.cs` builds a real database from the scripts and checks it:
  `Every_seeded_NAV_matches_the_CSharp_generator_exactly` compares every seeded NAV row with the C# series, and
  `The_SQL_seed_and_the_in_memory_demo_world_have_the_same_clients_and_statuses` checks the nine clients' emails,
  UCCs, types and statuses.

`DemoSeeder` builds the demo world by calling the store's own repository methods with the script's dates, so the demo
data follows the same rules as real use.

## 6. How the app talks to the database

The app uses **plain ADO.NET** from the `Microsoft.Data.SqlClient` package. There is no Entity Framework and no other
data library. All SQL code is in the `Data` folder, one repository class per area:

| Class | Tables it works with |
|---|---|
| `UserRepository` | `Users`, and registration (`Clients`, `ClientOnboarding`, `OnboardingSectionStatus`) |
| `ClientRepository` | the client-profile tables |
| `OnboardingRepository` | `ClientOnboarding`, `OnboardingSectionStatus`, document reviews, history, assistance replies |
| `AdminRepository` | search, dashboard counts, `AdminActivityLog` |
| `InvestmentRepository` | schemes, NAVs, holdings, transactions, SIPs, goals |
| `ReportRepository` | the report procedures and the CSV export |
| `AiLogRepository` | `AIAnalysisLogs` |
| `WorkflowSql` (internal) | the bookkeeping every section save and review needs, run inside the caller's transaction |

### 6.1 The pattern

Every method follows the same steps:

1. **Open a `SqlConnection`** with `db.OpenAsync(ct)` (`Data/Db.cs`). Opening one per operation is cheap because
   closed connections go back to ADO.NET's connection pool.
2. **Create a `SqlCommand`** whose SQL text uses `@parameters`.
3. **Add typed parameters** with `AddParam` (type, size and value; `null` is sent as SQL NULL). User input is never
   pasted into SQL text.
4. **Run it:** `ExecuteReaderAsync` and a **`SqlDataReader`** for rows, `ExecuteScalarAsync` for one value (for
   example a new id from `OUTPUT INSERTED.UserId`), `ExecuteNonQueryAsync` for updates.
5. **`await using`** on the connection, command, reader and transaction, so each is closed even if an error is thrown.

Everything is `async`, so a web request does not hold a thread while SQL Server works.

Here is a real example, copied from `Data/UserRepository.cs`. `GetByEmailAsync` calls it with
`SelectUser + " WHERE u.Email = @Email"` and adds the `@Email` parameter:

```csharp
private async Task<User?> GetOneAsync(string sql, Action<SqlCommand> addParameters, CancellationToken ct)
{
    await using var connection = await db.OpenAsync(ct);
    await using var command = connection.Command(sql);
    addParameters(command);
    await using var reader = await command.ExecuteReaderAsync(ct);
    if (!await reader.ReadAsync(ct)) return null;
    return new User
    {
        UserId = reader.Int("UserId"),
        RoleName = reader.Str("RoleName"),
        FullName = reader.Str("FullName"),
        Email = reader.Str("Email"),
        Mobile = reader.StrOrNull("Mobile"),
        PasswordHash = reader.Str("PasswordHash"),
        IsActive = reader.Bool("IsActive"),
        FailedLoginCount = reader.Int("FailedLoginCount"),
        LockoutEndsAt = reader.DateOrNull("LockoutEndsAt"),
        CreatedAt = reader.Date("CreatedAt"),
        LastLoginAt = reader.DateOrNull("LastLoginAt"),
    };
}
```

The other ADO.NET classes appear where they fit:

| Class or feature | Where | Why |
|---|---|---|
| `SqlTransaction` | `RegisterClientAsync`, every `Save...Async` in `ClientRepository`, the `OnboardingRepository` writes, `ExecuteTradeAsync` | several statements that must all happen or none. Disposing the transaction without `CommitAsync` rolls it back |
| `SqlDataAdapter` | `ReportRepository.GetTransactionsTableAsync` | `Fill` copies all rows into a `DataTable`, which is what the CSV export needs |
| `SqlBulkCopy` | `InvestmentRepository.AddNavPointsAsync` | fast insert of many NAV rows at once |
| `SqlParameter` with `ParameterDirection.Output` | `AdminRepository.SearchClientsAsync` | reads `@TotalCount` from `usp_SearchClients` |
| `CommandType.StoredProcedure` | `AdminRepository`, `ReportRepository`, `InvestmentRepository.GetHoldingsAsync` | calls the procedures in section 4.3 |
| `NextResultAsync` | `ClientRepository.GetProfileAsync` | one command with nine `SELECT`s loads a whole profile in one round trip |

SQL errors are turned into friendly messages in the repository (`SqlErrors` in `Data/Db.cs`). A unique-key error
(numbers 2627 and 2601) becomes "An account with this email already exists. Sign in instead." when registering, and
"This PAN is already registered to another account." when saving a section.

### 6.2 Optimistic status changes (`WHERE Status = @From`)

Two admins might open the same client at the same time and both click a button. The app does not lock the row while
people are looking at the page. Instead, every status change says which status it expects to replace.
`WorkflowSql.ApplyStatusChangeAsync` runs an `UPDATE dbo.ClientOnboarding SET Status = @To, ...` that ends with:

```sql
WHERE ClientId = @ClientId AND Status = @From;
```

`@From` is the status the admin saw. If someone else has already changed it, no row matches, `ExecuteNonQueryAsync`
returns 0 and the method throws a `ConcurrencyException`: "This application changed while you were looking at it.
Reload the page and try again." The same `UPDATE` stamps who did what (`VerifiedAt`, `InvestmentReadyByUserId`,
`RejectionReason` and so on), and a `ClientVerificationHistory` row records the change in the same transaction.

The same idea protects SIP instalments: the `UPDATE dbo.SIPPlans` in `ExecuteTradeAsync` only moves the plan on if
`NextInstalmentDate = @Date`, so one instalment cannot be paid twice. For buying and redeeming, `ExecuteTradeAsync`
reads the holding `WITH (UPDLOCK, HOLDLOCK)`, so a second order for the same holding waits until the first one commits.

### 6.3 The brief's ADO.NET operations (R13.6)

| Operation | Repository method(s) | What happens |
|---|---|---|
| Register | `UserRepository.RegisterClientAsync` | One transaction: insert `Users`, insert `Clients` (UCC from the sequence), insert `ClientOnboarding` (NotStarted, step 2) and the nine `OnboardingSectionStatus` rows |
| Authenticate | `UserRepository.GetByEmailAsync`, then `RecordSuccessfulLoginAsync` or `RecordFailedLoginAsync` (and `UpdatePasswordHashAsync` when the hash needs upgrading) | The password is checked in C# with `PasswordHasher` (`Services/AuthenticationService.cs`). The database only stores the hash and the lockout count |
| Search clients | `AdminRepository.SearchClientsAsync` | Calls `usp_SearchClients` |
| Load profile | `ClientRepository.GetProfileAsync` | Nine result sets in one round trip; document file bytes are not loaded |
| Save onboarding section | `ClientRepository.SaveKycAsync`, `SavePersonalAsync`, `SaveHolderAsync`, `RemoveHolderAsync`, `SaveNriAsync`, `SaveNomineeAsync`, `RemoveNomineeAsync`, `SetNomineeDecisionAsync`, `SaveBankAsync`, `AddDocumentAsync` | Each runs in one transaction with `WorkflowSql.ApplyEditAsync`, which marks the section for re-review, records who edited it and moves `CurrentStep` on |
| Update details | The same `Save...Async` methods, and `ClientRepository.SaveRegistrationAsync` for name and mobile | When an admin edits, the `SectionEdit` carries an assistance batch, and `ApplyEditAsync` writes one `AdminAssistanceLog` row per changed field plus an `AssistedEdit` history row. The client's answer is saved by `OnboardingRepository.RespondToAssistanceAsync` |
| Record verification | `OnboardingRepository.ReviewSectionAsync`, `OnboardingRepository.ReviewDocumentAsync` | Updates the review columns and adds a history row in one transaction |
| Update status | `OnboardingRepository.ChangeStatusAsync` | Calls `WorkflowSql.ApplyStatusChangeAsync` (section 6.2) |
| Mark investment-ready | `OnboardingRepository.ChangeStatusAsync`, called by `VerificationService.MarkInvestmentReadyAsync` | Status becomes `InvestmentReady`; stamps `InvestmentReadyAt`, `InvestmentReadyByUserId` and `InvestmentReadyNotes` |
| Load reports | `ReportRepository.GetAumByAssetClassAsync`, `GetOnboardingFunnelAsync`, `GetClientsByTypeAndStatusAsync`, `GetTopSchemesAsync`, `GetTransactionsTableAsync`; `AdminRepository.GetDashboardCountsAsync` | The report procedures; the CSV export uses `SqlDataAdapter` |
| Create simulated order | `InvestmentRepository.ExecuteTradeAsync` | One transaction: find the NAV for the date, lock and read the holding, work out units and cost, insert the `Transactions` row |
| Update portfolio | `InvestmentRepository.ExecuteTradeAsync` (same transaction); read back with `InvestmentRepository.GetHoldingsAsync` | The `PortfolioHoldings` row is inserted or updated together with the ledger row, or neither is saved. For a SIP, the plan moves to next month in the same transaction |
| Load AI context | `ClientRepository.GetProfileAsync`, `InvestmentRepository.GetHoldingsAsync`, `GetTransactionsAsync`, `GetSipPlansAsync`, `GetGoalsAsync`, `GetSchemesAsync`, `GetNavHistoryAsync`; `OnboardingRepository.GetHistoryAsync` for the admin summary; `AiLogRepository.AddAsync` logs the request | `Services/AIService.cs` loads the portfolio through `PortfolioService.GetPortfolioAsync` and builds the tool data in `AIService.BuildContextAsync` |

## 7. Connection string and data mode

### 7.1 The connection string

The app reads the connection string named **`WealthDb`** (`Data/Db.cs` and `Program.cs`). In `appsettings.json` it is:

```text
Server=.\SQLEXPRESS;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True
```

- `.\SQLEXPRESS` means "the instance called SQLEXPRESS on this PC".
- `Trusted_Connection=True` means **Windows authentication**: the app signs in as the Windows user running it. There
  is no user name or password in the file, so nothing secret is committed.
- `Encrypt=True` and `TrustServerCertificate=True` encrypt the connection and accept SQL Server Express's own
  self-signed certificate.

If your server is different, override the string **without editing `appsettings.json`**:

- **User secrets** (read when the app runs in the Development environment, which `dotnet run` uses). From the project
  folder:

  ```powershell
  dotnet user-secrets set "ConnectionStrings:WealthDb" "Server=MYPC\SQL2022;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
  ```

  The project already has a `UserSecretsId` in `AIWealthSimulator.csproj`.
- **Environment variable** (works in any environment). The colon becomes a double underscore:

  ```powershell
  $env:ConnectionStrings__WealthDb = "Server=.\SQLEXPRESS01;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
  dotnet run
  ```

### 7.2 Data mode: Auto, Sql or Demo

The setting `Data:Mode` (in `appsettings.json` it is `Auto`) decides where the data comes from. It is decided once,
at start-up (`Data/DataMode.cs`, `Program.cs`).

| Value | What happens |
|---|---|
| `Auto` (or empty) | The app tries to open the `WealthDb` connection, waiting up to 3 seconds. If it opens, the SQL Server repositories are used. If not, the app uses the built-in demo data |
| `Sql` | Always SQL Server. There is no test at start-up, so if the server is down, pages that need data show an error |
| `Demo` | Always the built-in demo data (`DemoDataStore`, filled by `DemoSeeder`). Changes last only until the app stops |
| anything else | The app stops at start-up with "Data:Mode must be Auto, Sql or Demo" |

You can set it the same way as the connection string, for example `$env:Data__Mode = "Sql"`.

How to tell which mode is in use:

- In demo mode, every page shows a banner: **"Demo data. SQL Server isn't connected, so the built-in demo data is in
  use. Changes last until the server stops."** (`Views/Shared/_Layout.cshtml`). On SQL Server there is no banner.
- `/health/details` returns JSON with `"dataMode": "sql"` or `"dataMode": "demo"`.
- The console log at start-up says `Data: SQL Server` or `Data: built-in demo data (changes last until the server stops)`.

The start-up test opens the database named in the connection string, so `Auto` also falls back when SQL Server is
running but `AIWealthSimulatorDB` does not exist yet. A demo banner usually means the scripts have not been run, or
the instance name is different.

## 8. Backup and restore

`Database/AIWealthSimulatorDB.bak` is a full backup of the demo database (synthetic data only), taken on
28 September 2026. It is another way to get the database, instead of running the scripts.

> **Version:** the backup was made on **SQL Server 2025** (version 17, Express edition). SQL Server can restore a
> backup only on the same version or a newer one, so this file will not restore on SQL Server 2019 or 2022. Use the
> scripts there instead.

> **Older than version 1.2:** the backup was taken before the stocks were added, so it has no `InstrumentType` column
> and no stocks, and the current app can't read its catalogue. Until the backup is remade, build the database from the
> scripts (01 to 04) instead.

The backup holds two files. You can check this yourself with a read-only command:

```sql
RESTORE FILELISTONLY FROM DISK = N'C:\Temp\AIWealthSimulatorDB.bak';
```

| Logical name | Type | Path on the PC that made the backup |
|---|---|---|
| `AIWealthSimulatorDB` | D (data) | `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\DATA\AIWealthSimulatorDB.mdf` |
| `AIWealthSimulatorDB_log` | L (log) | `C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\DATA\AIWealthSimulatorDB_log.ldf` |

### 8.1 Restore in SSMS

1. Stop the app if it is running.
2. Copy `Database\AIWealthSimulatorDB.bak` to a simple folder such as `C:\Temp`. The SQL Server service must be able to
   read the file, and it often cannot read files inside your user folders.
3. In Object Explorer, right-click **Databases** and choose **Restore Database...**.
4. Under **Source**, choose **Device**, click **...**, click **Add**, and pick the `.bak` file.
5. Check that **Destination > Database** says `AIWealthSimulatorDB`.
6. If a database of that name already exists, open the **Options** page and tick **Overwrite the existing database
   (WITH REPLACE)** and **Close existing connections to destination database**.
7. Click **OK**. SSMS should say that the database was restored successfully.

### 8.2 Restore with T-SQL

Run this with **master** selected. `WITH MOVE` tells SQL Server where to put the two files on *your* PC. Change the
paths to your instance's DATA folder if it is different (see the troubleshooting in
[college/SETUP-SSMS.md](college/SETUP-SSMS.md)).

```sql
USE master;
RESTORE DATABASE AIWealthSimulatorDB
FROM DISK = N'C:\Temp\AIWealthSimulatorDB.bak'
WITH MOVE N'AIWealthSimulatorDB'     TO N'C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\DATA\AIWealthSimulatorDB.mdf',
     MOVE N'AIWealthSimulatorDB_log' TO N'C:\Program Files\Microsoft SQL Server\MSSQL17.SQLEXPRESS\MSSQL\DATA\AIWealthSimulatorDB_log.ldf',
     REPLACE, RECOVERY, STATS = 10;
```

`REPLACE` overwrites an existing `AIWealthSimulatorDB`. Leave it out if you would rather SQL Server stopped you.

After a restore, the NAV history ends on the day of the backup. When the app starts, `NavTopUpService` adds the
missing weekdays, so prices are up to date again.
