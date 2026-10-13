/*
    02_CreateTables.sql
    Drops and recreates every table in AIWealthSimulatorDB. DEVELOPMENT ONLY: this deletes all data.

    21 tables in five groups:
      Security             Roles, Users
      Client profile       Clients, ClientHolders, ClientPersonalDetails, ClientNriDetails, ClientNominees,
                           ClientBankDetails, ClientDocuments
      Onboarding workflow  ClientOnboarding, OnboardingSectionStatus, ClientVerificationHistory,
                           AdminAssistanceLog, AdminActivityLog
      Investments          MutualFundSchemes, NAVHistory, PortfolioHoldings, Transactions, SIPPlans, Goals
      AI                   AIAnalysisLogs

    The text values in the CHECK constraints must match Models/Constants.cs.
    Everything here is synthetic demo data for an educational simulator.
*/
USE AIWealthSimulatorDB;
GO

/* ---------- Drop in reverse dependency order ---------- */
-- Script 06's AI traces point at users and clients, so they go first. The rest of 06 (knowledge base, training runs,
-- model versions) doesn't reference these tables and is kept: rebuilding the demo data doesn't undo an ingestion.
DROP TABLE IF EXISTS dbo.AiTraceStages;
DROP TABLE IF EXISTS dbo.AiTraces;
DROP VIEW  IF EXISTS dbo.vw_LatestNav;
DROP TABLE IF EXISTS dbo.AIAnalysisLogs;
DROP TABLE IF EXISTS dbo.Goals;
DROP TABLE IF EXISTS dbo.Transactions;
DROP TABLE IF EXISTS dbo.SIPPlans;
DROP TABLE IF EXISTS dbo.PortfolioHoldings;
DROP TABLE IF EXISTS dbo.NAVHistory;
DROP TABLE IF EXISTS dbo.MutualFundSchemes;
DROP TABLE IF EXISTS dbo.AdminActivityLog;
DROP TABLE IF EXISTS dbo.AdminAssistanceLog;
DROP TABLE IF EXISTS dbo.ClientVerificationHistory;
DROP TABLE IF EXISTS dbo.OnboardingSectionStatus;
DROP TABLE IF EXISTS dbo.ClientOnboarding;
DROP TABLE IF EXISTS dbo.ClientDocuments;
DROP TABLE IF EXISTS dbo.ClientBankDetails;
DROP TABLE IF EXISTS dbo.ClientNominees;
DROP TABLE IF EXISTS dbo.ClientNriDetails;
DROP TABLE IF EXISTS dbo.ClientPersonalDetails;
DROP TABLE IF EXISTS dbo.ClientHolders;
DROP TABLE IF EXISTS dbo.Clients;
DROP TABLE IF EXISTS dbo.Users;
DROP TABLE IF EXISTS dbo.Roles;
DROP SEQUENCE IF EXISTS dbo.UccSequence;
GO

/* ======================================================================
   Security
   ====================================================================== */

CREATE TABLE dbo.Roles
(
    RoleId    TINYINT      NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
    RoleName  NVARCHAR(20) NOT NULL CONSTRAINT UQ_Roles_RoleName UNIQUE
);

CREATE TABLE dbo.Users
(
    UserId            INT IDENTITY(1,1) CONSTRAINT PK_Users PRIMARY KEY,
    RoleId            TINYINT       NOT NULL CONSTRAINT FK_Users_Roles REFERENCES dbo.Roles(RoleId),
    FullName          NVARCHAR(150) NOT NULL,
    Email             NVARCHAR(256) NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
    Mobile            VARCHAR(10)   NULL CONSTRAINT CK_Users_Mobile CHECK (Mobile LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
    PasswordHash      NVARCHAR(512) NOT NULL,          -- ASP.NET Core PasswordHasher (PBKDF2, salted); never the password
    IsActive          BIT           NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
    FailedLoginCount  INT           NOT NULL CONSTRAINT DF_Users_Failed DEFAULT (0),
    LockoutEndsAt     DATETIME2(0)  NULL,              -- set after 5 wrong passwords in a row
    CreatedAt         DATETIME2(0)  NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
    LastLoginAt       DATETIME2(0)  NULL
);

/* ======================================================================
   Client profile
   ====================================================================== */

-- Demo UCCs (unique client codes) are allotted by the system: AIW100001, AIW100002, ...
CREATE SEQUENCE dbo.UccSequence AS INT START WITH 100001 INCREMENT BY 1;

CREATE TABLE dbo.Clients
(
    ClientId        INT IDENTITY(1,1) CONSTRAINT PK_Clients PRIMARY KEY,
    UserId          INT          NOT NULL CONSTRAINT UQ_Clients_UserId UNIQUE
                                 CONSTRAINT FK_Clients_Users REFERENCES dbo.Users(UserId),
    DemoUcc         VARCHAR(12)  NOT NULL CONSTRAINT UQ_Clients_DemoUcc UNIQUE
                                 CONSTRAINT DF_Clients_DemoUcc DEFAULT (CONCAT('AIW', NEXT VALUE FOR dbo.UccSequence)),
    ClientType      VARCHAR(12)  NULL CONSTRAINT CK_Clients_Type CHECK (ClientType IN ('Individual', 'Joint', 'NRI', 'Minor')),
    HoldingMode     VARCHAR(20)  NULL CONSTRAINT CK_Clients_HoldingMode CHECK (HoldingMode IN ('Single', 'Jointly', 'AnyoneOrSurvivor')),
    RiskProfile     VARCHAR(20)  NULL CONSTRAINT CK_Clients_RiskProfile
                                 CHECK (RiskProfile IN ('Conservative', 'Moderate', 'Balanced', 'Growth', 'Aggressive')),
    RiskScore       TINYINT      NULL CONSTRAINT CK_Clients_RiskScore CHECK (RiskScore BETWEEN 5 AND 20),
    RiskProfiledAt  DATETIME2(0) NULL,
    CreatedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_Clients_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_Clients_Type ON dbo.Clients(ClientType);

-- Every person on an account: the primary holder, joint holders (2nd and 3rd) and a minor's guardian.
-- KYC facts (date of birth, demo PAN) belong to a person, so they live here rather than in a separate KYC table.
CREATE TABLE dbo.ClientHolders
(
    HolderId               INT IDENTITY(1,1) CONSTRAINT PK_ClientHolders PRIMARY KEY,
    ClientId               INT           NOT NULL CONSTRAINT FK_ClientHolders_Clients REFERENCES dbo.Clients(ClientId),
    HolderRole             VARCHAR(12)   NOT NULL CONSTRAINT CK_ClientHolders_Role CHECK (HolderRole IN ('Primary', 'Second', 'Third', 'Guardian')),
    FullName               NVARCHAR(150) NOT NULL,
    DateOfBirth            DATE          NOT NULL,
    Gender                 VARCHAR(10)   NULL CONSTRAINT CK_ClientHolders_Gender CHECK (Gender IN ('Male', 'Female', 'Other')),
    PanDemo                CHAR(10)      NULL CONSTRAINT CK_ClientHolders_Pan CHECK (PanDemo LIKE '[A-Z][A-Z][A-Z][A-Z][A-Z][0-9][0-9][0-9][0-9][A-Z]'),
    RelationshipToPrimary  NVARCHAR(30)  NULL,          -- joint holders and guardians
    Mobile                 VARCHAR(10)   NULL,
    Email                  NVARCHAR(256) NULL,
    EnteredByRole          VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientHolders_EnteredBy CHECK (EnteredByRole IN ('Client', 'Admin')),
    UpdatedByUserId        INT           NOT NULL CONSTRAINT FK_ClientHolders_UpdatedBy REFERENCES dbo.Users(UserId),
    UpdatedAt              DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientHolders_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_ClientHolders_ClientRole UNIQUE (ClientId, HolderRole)
);
-- A demo PAN can be the primary holder of only one account.
CREATE UNIQUE INDEX UX_ClientHolders_PrimaryPan ON dbo.ClientHolders(PanDemo) WHERE HolderRole = 'Primary' AND PanDemo IS NOT NULL;
CREATE INDEX IX_ClientHolders_Pan ON dbo.ClientHolders(PanDemo) INCLUDE (ClientId);

CREATE TABLE dbo.ClientPersonalDetails
(
    ClientId            INT           NOT NULL CONSTRAINT PK_ClientPersonalDetails PRIMARY KEY
                                      CONSTRAINT FK_ClientPersonalDetails_Clients REFERENCES dbo.Clients(ClientId),
    FatherOrSpouseName  NVARCHAR(150) NOT NULL,
    Occupation          VARCHAR(30)   NOT NULL,
    AnnualIncomeBand    VARCHAR(20)   NOT NULL,
    AddressLine1        NVARCHAR(200) NULL,          -- Indian address; optional for NRIs
    AddressLine2        NVARCHAR(200) NULL,
    City                NVARCHAR(80)  NULL,
    State               NVARCHAR(80)  NULL,
    Pincode             CHAR(6)       NULL CONSTRAINT CK_ClientPersonalDetails_Pincode CHECK (Pincode LIKE '[1-9][0-9][0-9][0-9][0-9][0-9]'),
    TaxResidency        VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientPersonalDetails_Tax CHECK (TaxResidency IN ('India', 'Abroad')),
    EnteredByRole       VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientPersonalDetails_EnteredBy CHECK (EnteredByRole IN ('Client', 'Admin')),
    UpdatedByUserId     INT           NOT NULL CONSTRAINT FK_ClientPersonalDetails_UpdatedBy REFERENCES dbo.Users(UserId),
    UpdatedAt           DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientPersonalDetails_UpdatedAt DEFAULT (SYSUTCDATETIME())
);

CREATE TABLE dbo.ClientNriDetails
(
    ClientId            INT           NOT NULL CONSTRAINT PK_ClientNriDetails PRIMARY KEY
                                      CONSTRAINT FK_ClientNriDetails_Clients REFERENCES dbo.Clients(ClientId),
    NriAccountType      CHAR(3)       NOT NULL CONSTRAINT CK_ClientNriDetails_Type CHECK (NriAccountType IN ('NRE', 'NRO')),
    CountryOfResidence  NVARCHAR(60)  NOT NULL CONSTRAINT CK_ClientNriDetails_Country CHECK (CountryOfResidence <> N'India'),
    OverseasAddress     NVARCHAR(250) NOT NULL,
    OverseasCity        NVARCHAR(80)  NOT NULL,
    PassportNumberDemo  CHAR(8)       NOT NULL CONSTRAINT CK_ClientNriDetails_Passport CHECK (PassportNumberDemo LIKE '[A-Z][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'),
    EnteredByRole       VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientNriDetails_EnteredBy CHECK (EnteredByRole IN ('Client', 'Admin')),
    UpdatedByUserId     INT           NOT NULL CONSTRAINT FK_ClientNriDetails_UpdatedBy REFERENCES dbo.Users(UserId),
    UpdatedAt           DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientNriDetails_UpdatedAt DEFAULT (SYSUTCDATETIME())
);

CREATE TABLE dbo.ClientNominees
(
    NomineeId        INT IDENTITY(1,1) CONSTRAINT PK_ClientNominees PRIMARY KEY,
    ClientId         INT           NOT NULL CONSTRAINT FK_ClientNominees_Clients REFERENCES dbo.Clients(ClientId),
    FullName         NVARCHAR(150) NOT NULL,
    Relationship     NVARCHAR(30)  NOT NULL,
    DateOfBirth      DATE          NOT NULL,
    SharePercent     DECIMAL(5,2)  NOT NULL CONSTRAINT CK_ClientNominees_Share CHECK (SharePercent > 0 AND SharePercent <= 100),
    GuardianName     NVARCHAR(150) NULL,               -- required when the nominee is a minor
    EnteredByRole    VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientNominees_EnteredBy CHECK (EnteredByRole IN ('Client', 'Admin')),
    UpdatedByUserId  INT           NOT NULL CONSTRAINT FK_ClientNominees_UpdatedBy REFERENCES dbo.Users(UserId),
    UpdatedAt        DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientNominees_UpdatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_ClientNominees_ClientId ON dbo.ClientNominees(ClientId);

CREATE TABLE dbo.ClientBankDetails
(
    BankDetailsId       INT IDENTITY(1,1) CONSTRAINT PK_ClientBankDetails PRIMARY KEY,
    ClientId            INT           NOT NULL CONSTRAINT UQ_ClientBankDetails_ClientId UNIQUE     -- one linked account in the demo
                                      CONSTRAINT FK_ClientBankDetails_Clients REFERENCES dbo.Clients(ClientId),
    AccountHolderName   NVARCHAR(150) NOT NULL,
    BankName            NVARCHAR(100) NOT NULL,
    AccountNumberLast4  CHAR(4)       NOT NULL CONSTRAINT CK_ClientBankDetails_Last4 CHECK (AccountNumberLast4 LIKE '[0-9][0-9][0-9][0-9]'),
    IFSC                CHAR(11)      NOT NULL CONSTRAINT CK_ClientBankDetails_IFSC
                                      CHECK (IFSC LIKE '[A-Z][A-Z][A-Z][A-Z]0[A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9]'),
    AccountType         VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientBankDetails_Type CHECK (AccountType IN ('Savings', 'Current', 'NRE', 'NRO')),
    EnteredByRole       VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientBankDetails_EnteredBy CHECK (EnteredByRole IN ('Client', 'Admin')),
    UpdatedByUserId     INT           NOT NULL CONSTRAINT FK_ClientBankDetails_UpdatedBy REFERENCES dbo.Users(UserId),
    UpdatedAt           DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientBankDetails_UpdatedAt DEFAULT (SYSUTCDATETIME())
);

-- Demo documents are stored in the database (at most 2 MB each), so a backup or a fresh seed holds everything.
CREATE TABLE dbo.ClientDocuments
(
    DocumentId        INT IDENTITY(1,1) CONSTRAINT PK_ClientDocuments PRIMARY KEY,
    ClientId          INT            NOT NULL CONSTRAINT FK_ClientDocuments_Clients REFERENCES dbo.Clients(ClientId),
    DocumentType      VARCHAR(30)    NOT NULL CONSTRAINT CK_ClientDocuments_Type CHECK (DocumentType IN
                      ('IdentityProof', 'AddressProof', 'Photograph', 'BankProof', 'JointHolderIdentityProof',
                       'PassportCopy', 'OverseasAddressProof', 'MinorAgeProof', 'GuardianIdentityProof')),
    OriginalFileName  NVARCHAR(200)  NOT NULL,
    ContentType       VARCHAR(50)    NOT NULL CONSTRAINT CK_ClientDocuments_ContentType CHECK (ContentType IN ('application/pdf', 'image/jpeg', 'image/png')),
    SizeBytes         INT            NOT NULL CONSTRAINT CK_ClientDocuments_Size CHECK (SizeBytes BETWEEN 1 AND 2097152),
    Sha256            BINARY(32)     NOT NULL,
    Content           VARBINARY(MAX) NOT NULL,
    IsCurrent         BIT            NOT NULL CONSTRAINT DF_ClientDocuments_IsCurrent DEFAULT (1),   -- 0 once replaced; kept for history
    ReviewStatus      VARCHAR(10)    NOT NULL CONSTRAINT DF_ClientDocuments_Review DEFAULT ('Pending')
                                     CONSTRAINT CK_ClientDocuments_Review CHECK (ReviewStatus IN ('Pending', 'Accepted', 'Rejected')),
    ReviewRemarks     NVARCHAR(500)  NULL,
    ReviewedByUserId  INT            NULL CONSTRAINT FK_ClientDocuments_ReviewedBy REFERENCES dbo.Users(UserId),
    ReviewedAt        DATETIME2(0)   NULL,
    UploadedByRole    VARCHAR(10)    NOT NULL CONSTRAINT CK_ClientDocuments_UploadedBy CHECK (UploadedByRole IN ('Client', 'Admin')),
    UploadedByUserId  INT            NOT NULL CONSTRAINT FK_ClientDocuments_UploadedByUser REFERENCES dbo.Users(UserId),
    UploadedAt        DATETIME2(0)   NOT NULL CONSTRAINT DF_ClientDocuments_UploadedAt DEFAULT (SYSUTCDATETIME())
);
-- One current document of each type per client.
CREATE UNIQUE INDEX UX_ClientDocuments_Current ON dbo.ClientDocuments(ClientId, DocumentType) WHERE IsCurrent = 1;

/* ======================================================================
   Onboarding workflow
   ====================================================================== */

CREATE TABLE dbo.ClientOnboarding
(
    ClientId                 INT           NOT NULL CONSTRAINT PK_ClientOnboarding PRIMARY KEY
                                           CONSTRAINT FK_ClientOnboarding_Clients REFERENCES dbo.Clients(ClientId),
    Status                   VARCHAR(30)   NOT NULL CONSTRAINT DF_ClientOnboarding_Status DEFAULT ('NotStarted')
                                           CONSTRAINT CK_ClientOnboarding_Status CHECK (Status IN
                                           ('NotStarted', 'InProgress', 'SubmittedForVerification', 'VerificationInProgress',
                                            'ChangesRequested', 'Verified', 'InvestmentReady', 'Rejected')),
    CurrentStep              TINYINT       NOT NULL CONSTRAINT DF_ClientOnboarding_Step DEFAULT (2)
                                           CONSTRAINT CK_ClientOnboarding_Step CHECK (CurrentStep BETWEEN 1 AND 7),
    NomineeDecision          VARCHAR(10)   NULL CONSTRAINT CK_ClientOnboarding_Nominee CHECK (NomineeDecision IN ('Nominate', 'OptOut')),
    StartedAt                DATETIME2(0)  NULL,
    SubmittedAt              DATETIME2(0)  NULL,
    VerifiedAt               DATETIME2(0)  NULL,
    VerifiedByUserId         INT           NULL CONSTRAINT FK_ClientOnboarding_VerifiedBy REFERENCES dbo.Users(UserId),
    InvestmentReadyAt        DATETIME2(0)  NULL,
    InvestmentReadyByUserId  INT           NULL CONSTRAINT FK_ClientOnboarding_ReadyBy REFERENCES dbo.Users(UserId),
    InvestmentReadyNotes     NVARCHAR(500) NULL,
    RejectedAt               DATETIME2(0)  NULL,
    RejectedByUserId         INT           NULL CONSTRAINT FK_ClientOnboarding_RejectedBy REFERENCES dbo.Users(UserId),
    RejectionReason          NVARCHAR(500) NULL,
    UpdatedAt                DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientOnboarding_UpdatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_ClientOnboarding_Status ON dbo.ClientOnboarding(Status);

-- The admin's review of each onboarding section. Whether a section is *complete* is worked out from the data by
-- the application (Services/OnboardingRequirements.cs), so it can never go stale; only the review is stored.
CREATE TABLE dbo.OnboardingSectionStatus
(
    ClientId                    INT           NOT NULL CONSTRAINT FK_OnboardingSectionStatus_Clients REFERENCES dbo.Clients(ClientId),
    SectionCode                 VARCHAR(20)   NOT NULL CONSTRAINT CK_OnboardingSectionStatus_Section CHECK (SectionCode IN
                                ('Registration', 'Kyc', 'Personal', 'JointHolders', 'Nri', 'Guardian', 'Nominees', 'Bank', 'Documents')),
    ReviewStatus                VARCHAR(20)   NOT NULL CONSTRAINT DF_OnboardingSectionStatus_Review DEFAULT ('PendingReview')
                                CONSTRAINT CK_OnboardingSectionStatus_Review CHECK (ReviewStatus IN ('PendingReview', 'Verified', 'ChangesRequired', 'NotApplicable')),
    ReviewRemarks               NVARCHAR(500) NULL,
    ReviewedByUserId            INT           NULL CONSTRAINT FK_OnboardingSectionStatus_ReviewedBy REFERENCES dbo.Users(UserId),
    ReviewedAt                  DATETIME2(0)  NULL,
    LastEditedByRole            VARCHAR(10)   NULL CONSTRAINT CK_OnboardingSectionStatus_EditedBy CHECK (LastEditedByRole IN ('Client', 'Admin')),
    LastEditedByUserId          INT           NULL CONSTRAINT FK_OnboardingSectionStatus_EditedByUser REFERENCES dbo.Users(UserId),
    LastEditedAt                DATETIME2(0)  NULL,
    AwaitingClientConfirmation  BIT           NOT NULL CONSTRAINT DF_OnboardingSectionStatus_Awaiting DEFAULT (0),
    CONSTRAINT PK_OnboardingSectionStatus PRIMARY KEY (ClientId, SectionCode)
);

-- Everything the client may see about their review: status changes, section reviews, correction requests.
CREATE TABLE dbo.ClientVerificationHistory
(
    HistoryId    BIGINT IDENTITY(1,1) CONSTRAINT PK_ClientVerificationHistory PRIMARY KEY,
    ClientId     INT           NOT NULL CONSTRAINT FK_ClientVerificationHistory_Clients REFERENCES dbo.Clients(ClientId),
    EventType    VARCHAR(30)   NOT NULL CONSTRAINT CK_ClientVerificationHistory_Event CHECK (EventType IN
                 ('StatusChanged', 'SectionReviewed', 'DocumentReviewed', 'AssistedEdit', 'ClientConfirmed', 'ClientDisputed')),
    SectionCode  VARCHAR(20)   NULL,
    FromStatus   VARCHAR(30)   NULL,
    ToStatus     VARCHAR(30)   NULL,
    Remarks      NVARCHAR(500) NULL,
    ActorUserId  INT           NOT NULL CONSTRAINT FK_ClientVerificationHistory_Actor REFERENCES dbo.Users(UserId),
    ActorRole    VARCHAR(10)   NOT NULL CONSTRAINT CK_ClientVerificationHistory_Role CHECK (ActorRole IN ('Client', 'Admin')),
    CreatedAt    DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientVerificationHistory_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_ClientVerificationHistory_Client ON dbo.ClientVerificationHistory(ClientId, CreatedAt DESC);

-- One row per field an admin changed on a client's behalf. Rows saved together share a BatchId.
CREATE TABLE dbo.AdminAssistanceLog
(
    AssistanceId                BIGINT IDENTITY(1,1) CONSTRAINT PK_AdminAssistanceLog PRIMARY KEY,
    BatchId                     UNIQUEIDENTIFIER NOT NULL,
    ClientId                    INT           NOT NULL CONSTRAINT FK_AdminAssistanceLog_Clients REFERENCES dbo.Clients(ClientId),
    AdminUserId                 INT           NOT NULL CONSTRAINT FK_AdminAssistanceLog_Admin REFERENCES dbo.Users(UserId),
    SectionCode                 VARCHAR(20)   NOT NULL,
    FieldName                   NVARCHAR(60)  NOT NULL,
    OldValue                    NVARCHAR(400) NULL,
    NewValue                    NVARCHAR(400) NULL,
    Reason                      NVARCHAR(500) NOT NULL CONSTRAINT CK_AdminAssistanceLog_Reason CHECK (LEN(Reason) >= 5),
    RequiresClientConfirmation  BIT           NOT NULL,
    ClientResponse              VARCHAR(10)   NULL CONSTRAINT CK_AdminAssistanceLog_Response CHECK (ClientResponse IN ('Confirmed', 'Disputed')),
    ClientComment               NVARCHAR(500) NULL,
    ClientRespondedAt           DATETIME2(0)  NULL,
    CreatedAt                   DATETIME2(0)  NOT NULL CONSTRAINT DF_AdminAssistanceLog_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_AdminAssistanceLog_Client ON dbo.AdminAssistanceLog(ClientId, CreatedAt DESC);
CREATE INDEX IX_AdminAssistanceLog_Batch ON dbo.AdminAssistanceLog(BatchId);

-- Internal admin audit trail: notes, record views, exports and AI summaries. Clients never see it.
CREATE TABLE dbo.AdminActivityLog
(
    ActivityId   BIGINT IDENTITY(1,1) CONSTRAINT PK_AdminActivityLog PRIMARY KEY,
    AdminUserId  INT            NOT NULL CONSTRAINT FK_AdminActivityLog_Admin REFERENCES dbo.Users(UserId),
    ClientId     INT            NULL CONSTRAINT FK_AdminActivityLog_Clients REFERENCES dbo.Clients(ClientId),
    Action       VARCHAR(30)    NOT NULL CONSTRAINT CK_AdminActivityLog_Action CHECK (Action IN
                 ('Note', 'ViewedClient', 'ExportedReport', 'AiSummary', 'ViewedDocument')),
    Details      NVARCHAR(1000) NULL,
    CreatedAt    DATETIME2(0)   NOT NULL CONSTRAINT DF_AdminActivityLog_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_AdminActivityLog_Client ON dbo.AdminActivityLog(ClientId, CreatedAt DESC);

/* ======================================================================
   Investments
   ====================================================================== */

CREATE TABLE dbo.MutualFundSchemes
(
    SchemeId                    INT IDENTITY(1,1) CONSTRAINT PK_MutualFundSchemes PRIMARY KEY,
    SchemeCode                  VARCHAR(20)   NOT NULL CONSTRAINT UQ_MutualFundSchemes_Code UNIQUE,
    SchemeName                  NVARCHAR(200) NOT NULL,
    -- A mutual fund (bought by amount) or a listed share (bought by whole quantity). Both are synthetic.
    InstrumentType              VARCHAR(10)   NOT NULL CONSTRAINT DF_MutualFundSchemes_Type DEFAULT ('MutualFund')
                                CONSTRAINT CK_MutualFundSchemes_Type CHECK (InstrumentType IN ('MutualFund', 'Stock')),
    FundHouse                   NVARCHAR(100) NOT NULL,
    Category                    NVARCHAR(50)  NOT NULL,
    AssetClass                  VARCHAR(10)   NOT NULL CONSTRAINT CK_MutualFundSchemes_Asset CHECK (AssetClass IN ('Equity', 'Debt', 'Hybrid', 'Gold', 'Liquid')),
    RiskLevel                   VARCHAR(20)   NOT NULL CONSTRAINT CK_MutualFundSchemes_Risk
                                CHECK (RiskLevel IN ('Low', 'Low to Moderate', 'Moderate', 'Moderately High', 'High', 'Very High')),
    ExpenseRatio                DECIMAL(4,2)  NOT NULL,
    MinInvestment               DECIMAL(18,2) NOT NULL CONSTRAINT DF_MutualFundSchemes_Min DEFAULT (500),
    MinSipAmount                DECIMAL(18,2) NOT NULL CONSTRAINT DF_MutualFundSchemes_MinSip DEFAULT (500),
    ExitLoad                    NVARCHAR(100) NOT NULL,
    Description                 NVARCHAR(400) NOT NULL,
    -- Parameters of the synthetic NAV series (see 03_SeedDemoData.sql). Not a forecast.
    StartNav                    DECIMAL(18,4) NOT NULL,
    SimulatedReturnPercent      DECIMAL(5,2)  NOT NULL,
    SimulatedVolatilityPercent  DECIMAL(5,2)  NOT NULL,
    IsActive                    BIT           NOT NULL CONSTRAINT DF_MutualFundSchemes_Active DEFAULT (1)
);

-- Daily NAV, business days only. Synthetic: generated by formula, never real market prices.
CREATE TABLE dbo.NAVHistory
(
    SchemeId  INT           NOT NULL CONSTRAINT FK_NAVHistory_Schemes REFERENCES dbo.MutualFundSchemes(SchemeId),
    NavDate   DATE          NOT NULL,
    Nav       DECIMAL(18,4) NOT NULL CONSTRAINT CK_NAVHistory_Nav CHECK (Nav > 0),
    CONSTRAINT PK_NAVHistory PRIMARY KEY (SchemeId, NavDate)
);
GO

-- Latest NAV of each scheme (an index seek on the primary key per scheme).
CREATE VIEW dbo.vw_LatestNav
AS
SELECT s.SchemeId, n.Nav, n.NavDate
FROM dbo.MutualFundSchemes s
CROSS APPLY (SELECT TOP (1) h.Nav, h.NavDate FROM dbo.NAVHistory h WHERE h.SchemeId = s.SchemeId ORDER BY h.NavDate DESC) AS n;
GO

-- Running totals per client and scheme, updated in the same SqlTransaction as the ledger row.
CREATE TABLE dbo.PortfolioHoldings
(
    ClientId        INT           NOT NULL CONSTRAINT FK_PortfolioHoldings_Clients REFERENCES dbo.Clients(ClientId),
    SchemeId        INT           NOT NULL CONSTRAINT FK_PortfolioHoldings_Schemes REFERENCES dbo.MutualFundSchemes(SchemeId),
    Units           DECIMAL(18,4) NOT NULL CONSTRAINT CK_PortfolioHoldings_Units CHECK (Units >= 0),
    InvestedAmount  DECIMAL(18,2) NOT NULL CONSTRAINT CK_PortfolioHoldings_Invested CHECK (InvestedAmount >= 0),   -- cost of the units still held
    UpdatedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_PortfolioHoldings_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_PortfolioHoldings PRIMARY KEY (ClientId, SchemeId)
);

CREATE TABLE dbo.SIPPlans
(
    SipPlanId            INT IDENTITY(1,1) CONSTRAINT PK_SIPPlans PRIMARY KEY,
    ClientId             INT           NOT NULL CONSTRAINT FK_SIPPlans_Clients REFERENCES dbo.Clients(ClientId),
    SchemeId             INT           NOT NULL CONSTRAINT FK_SIPPlans_Schemes REFERENCES dbo.MutualFundSchemes(SchemeId),
    MonthlyAmount        DECIMAL(18,2) NOT NULL CONSTRAINT CK_SIPPlans_Amount CHECK (MonthlyAmount > 0),
    DayOfMonth           TINYINT       NOT NULL CONSTRAINT CK_SIPPlans_Day CHECK (DayOfMonth BETWEEN 1 AND 28),
    StartDate            DATE          NOT NULL,
    NextInstalmentDate   DATE          NOT NULL,
    Status               VARCHAR(10)   NOT NULL CONSTRAINT DF_SIPPlans_Status DEFAULT ('Active')
                                       CONSTRAINT CK_SIPPlans_Status CHECK (Status IN ('Active', 'Paused', 'Cancelled')),
    CreatedAt            DATETIME2(0)  NOT NULL CONSTRAINT DF_SIPPlans_CreatedAt DEFAULT (SYSUTCDATETIME()),
    UpdatedAt            DATETIME2(0)  NOT NULL CONSTRAINT DF_SIPPlans_UpdatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_SIPPlans_Client ON dbo.SIPPlans(ClientId);

-- The ledger. Simulated orders execute at once, so the order and its allotment are one row.
CREATE TABLE dbo.Transactions
(
    TransactionId    BIGINT IDENTITY(1,1) CONSTRAINT PK_Transactions PRIMARY KEY,
    ClientId         INT           NOT NULL CONSTRAINT FK_Transactions_Clients REFERENCES dbo.Clients(ClientId),
    SchemeId         INT           NOT NULL CONSTRAINT FK_Transactions_Schemes REFERENCES dbo.MutualFundSchemes(SchemeId),
    TransactionType  VARCHAR(12)   NOT NULL CONSTRAINT CK_Transactions_Type CHECK (TransactionType IN ('Purchase', 'Redemption', 'SIP')),
    Amount           DECIMAL(18,2) NOT NULL CONSTRAINT CK_Transactions_Amount CHECK (Amount > 0),
    Units            DECIMAL(18,4) NOT NULL CONSTRAINT CK_Transactions_Units CHECK (Units > 0),
    Nav              DECIMAL(18,4) NOT NULL,
    NavDate          DATE          NOT NULL,
    CostOfUnitsSold  DECIMAL(18,2) NULL,           -- redemptions: average cost of the units sold
    RealizedGain     DECIMAL(18,2) NULL,           -- redemptions: Amount - CostOfUnitsSold
    SipPlanId        INT           NULL CONSTRAINT FK_Transactions_SipPlans REFERENCES dbo.SIPPlans(SipPlanId),
    TransactionDate  DATETIME2(0)  NOT NULL CONSTRAINT DF_Transactions_Date DEFAULT (SYSUTCDATETIME()),
    -- Only redemptions have a cost and a realised gain; only SIP instalments point to a SIP plan.
    CONSTRAINT CK_Transactions_Redemption CHECK (
        (TransactionType = 'Redemption' AND CostOfUnitsSold IS NOT NULL AND RealizedGain IS NOT NULL)
        OR (TransactionType <> 'Redemption' AND CostOfUnitsSold IS NULL AND RealizedGain IS NULL)),
    CONSTRAINT CK_Transactions_Sip CHECK (
        (TransactionType = 'SIP' AND SipPlanId IS NOT NULL) OR (TransactionType <> 'SIP' AND SipPlanId IS NULL))
);
CREATE INDEX IX_Transactions_Client_Date ON dbo.Transactions(ClientId, TransactionDate DESC);
CREATE INDEX IX_Transactions_Scheme ON dbo.Transactions(SchemeId);

CREATE TABLE dbo.Goals
(
    GoalId             INT IDENTITY(1,1) CONSTRAINT PK_Goals PRIMARY KEY,
    ClientId           INT           NOT NULL CONSTRAINT FK_Goals_Clients REFERENCES dbo.Clients(ClientId),
    Name               NVARCHAR(100) NOT NULL,
    TargetAmountToday  DECIMAL(18,2) NOT NULL CONSTRAINT CK_Goals_Target CHECK (TargetAmountToday > 0),
    TargetYear         INT           NOT NULL CONSTRAINT CK_Goals_Year CHECK (TargetYear BETWEEN 2000 AND 2100),
    InflationPercent   DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_Inflation CHECK (InflationPercent BETWEEN 0 AND 20),
    MonthlySip         DECIMAL(18,2) NOT NULL CONSTRAINT CK_Goals_Sip CHECK (MonthlySip >= 0),
    StepUpPercent      DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_StepUp CHECK (StepUpPercent BETWEEN 0 AND 50),
    EarmarkPercent     DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_Earmark CHECK (EarmarkPercent BETWEEN 0 AND 100),
    CreatedAt          DATETIME2(0)  NOT NULL CONSTRAINT DF_Goals_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_Goals_ClientId ON dbo.Goals(ClientId);

/* ======================================================================
   AI
   ====================================================================== */

CREATE TABLE dbo.AIAnalysisLogs
(
    AiLogId            BIGINT IDENTITY(1,1) CONSTRAINT PK_AIAnalysisLogs PRIMARY KEY,
    UserId             INT            NOT NULL CONSTRAINT FK_AIAnalysisLogs_Users REFERENCES dbo.Users(UserId),
    ClientId           INT            NULL CONSTRAINT FK_AIAnalysisLogs_Clients REFERENCES dbo.Clients(ClientId),
    Feature            VARCHAR(20)    NOT NULL CONSTRAINT CK_AIAnalysisLogs_Feature CHECK (Feature IN ('ClientAssistant', 'Insights', 'AdminSummary')),
    Mode               VARCHAR(12)    NOT NULL CONSTRAINT CK_AIAnalysisLogs_Mode CHECK (Mode IN ('LocalModel', 'Mock')),
    ModelName          VARCHAR(60)    NULL,
    Question           NVARCHAR(1000) NULL,
    Answer             NVARCHAR(MAX)  NOT NULL,
    ToolsUsed          VARCHAR(400)   NULL,
    UnverifiedFigures  INT            NOT NULL CONSTRAINT DF_AIAnalysisLogs_Unverified DEFAULT (0),
    DurationMs         INT            NOT NULL,
    CreatedAt          DATETIME2(0)   NOT NULL CONSTRAINT DF_AIAnalysisLogs_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_AIAnalysisLogs_Client ON dbo.AIAnalysisLogs(ClientId, CreatedAt DESC);
GO
