/*
    02_CreateTables.sql
    Drops and recreates every table. Development only: this deletes all data.
*/
USE AIWealthSimulator;
GO

DROP TABLE IF EXISTS dbo.Goals;
DROP TABLE IF EXISTS dbo.Transactions;
DROP TABLE IF EXISTS dbo.PortfolioHoldings;
DROP TABLE IF EXISTS dbo.MutualFunds;
DROP TABLE IF EXISTS dbo.Onboarding;
DROP TABLE IF EXISTS dbo.Nominees;
DROP TABLE IF EXISTS dbo.BankDetails;
DROP TABLE IF EXISTS dbo.ClientKYC;
DROP TABLE IF EXISTS dbo.ClientPersonalDetails;
DROP TABLE IF EXISTS dbo.Clients;
DROP TABLE IF EXISTS dbo.Users;
GO

CREATE TABLE dbo.Users
(
    UserId        INT IDENTITY(1,1) CONSTRAINT PK_Users PRIMARY KEY,
    Email         NVARCHAR(256) NOT NULL CONSTRAINT UQ_Users_Email UNIQUE,
    PasswordHash  NVARCHAR(512) NOT NULL,
    FullName      NVARCHAR(150) NOT NULL,
    Mobile        NVARCHAR(15)  NULL,
    Role          NVARCHAR(20)  NOT NULL CONSTRAINT CK_Users_Role CHECK (Role IN (N'Client', N'Admin')),
    IsActive      BIT           NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT (1),
    CreatedAt     DATETIME2(0)  NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT (SYSUTCDATETIME()),
    LastLoginAt   DATETIME2(0)  NULL
);

CREATE TABLE dbo.Clients
(
    ClientId     INT IDENTITY(1,1) CONSTRAINT PK_Clients PRIMARY KEY,
    UserId       INT NOT NULL CONSTRAINT UQ_Clients_UserId UNIQUE
                 CONSTRAINT FK_Clients_Users REFERENCES dbo.Users(UserId),
    ClientCode   NVARCHAR(20) NOT NULL CONSTRAINT UQ_Clients_ClientCode UNIQUE,
    RiskProfile  NVARCHAR(20) NULL CONSTRAINT CK_Clients_RiskProfile
                 CHECK (RiskProfile IN (N'Conservative', N'Moderate', N'Balanced', N'Growth', N'Aggressive')),
    RiskScore    INT NULL CONSTRAINT CK_Clients_RiskScore CHECK (RiskScore BETWEEN 5 AND 20),
    CreatedAt    DATETIME2(0) NOT NULL CONSTRAINT DF_Clients_CreatedAt DEFAULT (SYSUTCDATETIME())
);

CREATE TABLE dbo.ClientPersonalDetails
(
    ClientId          INT NOT NULL CONSTRAINT PK_ClientPersonalDetails PRIMARY KEY
                      CONSTRAINT FK_ClientPersonalDetails_Clients REFERENCES dbo.Clients(ClientId),
    FirstName         NVARCHAR(75)  NOT NULL,
    LastName          NVARCHAR(75)  NOT NULL,
    DateOfBirth       DATE          NOT NULL,
    Gender            NVARCHAR(10)  NOT NULL CONSTRAINT CK_ClientPersonalDetails_Gender CHECK (Gender IN (N'Male', N'Female', N'Other')),
    AddressLine       NVARCHAR(250) NOT NULL,
    City              NVARCHAR(80)  NOT NULL,
    State             NVARCHAR(80)  NOT NULL,
    Pincode           CHAR(6)       NOT NULL CONSTRAINT CK_ClientPersonalDetails_Pincode CHECK (Pincode LIKE '[1-9][0-9][0-9][0-9][0-9][0-9]'),
    Occupation        NVARCHAR(50)  NOT NULL,
    AnnualIncomeBand  NVARCHAR(30)  NOT NULL,
    UpdatedAt         DATETIME2(0)  NOT NULL CONSTRAINT DF_ClientPersonalDetails_UpdatedAt DEFAULT (SYSUTCDATETIME())
);

CREATE TABLE dbo.ClientKYC
(
    ClientId          INT NOT NULL CONSTRAINT PK_ClientKYC PRIMARY KEY
                      CONSTRAINT FK_ClientKYC_Clients REFERENCES dbo.Clients(ClientId),
    PAN               CHAR(10) NOT NULL CONSTRAINT UQ_ClientKYC_PAN UNIQUE
                      CONSTRAINT CK_ClientKYC_PAN CHECK (PAN LIKE '[A-Z][A-Z][A-Z][A-Z][A-Z][0-9][0-9][0-9][0-9][A-Z]'),
    AadhaarLast4      CHAR(4)  NOT NULL CONSTRAINT CK_ClientKYC_Aadhaar CHECK (AadhaarLast4 LIKE '[0-9][0-9][0-9][0-9]'),
    KycStatus         NVARCHAR(20) NOT NULL CONSTRAINT DF_ClientKYC_Status DEFAULT (N'Submitted')
                      CONSTRAINT CK_ClientKYC_Status CHECK (KycStatus IN (N'Pending', N'Submitted', N'Verified', N'Rejected')),
    SubmittedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_ClientKYC_SubmittedAt DEFAULT (SYSUTCDATETIME()),
    VerifiedAt        DATETIME2(0) NULL,
    VerifiedByUserId  INT NULL CONSTRAINT FK_ClientKYC_VerifiedBy REFERENCES dbo.Users(UserId),
    Remarks           NVARCHAR(500) NULL
);

CREATE TABLE dbo.BankDetails
(
    BankDetailsId       INT IDENTITY(1,1) CONSTRAINT PK_BankDetails PRIMARY KEY,
    ClientId            INT NOT NULL CONSTRAINT FK_BankDetails_Clients REFERENCES dbo.Clients(ClientId),
    AccountHolderName   NVARCHAR(150) NOT NULL,
    BankName            NVARCHAR(100) NOT NULL,
    AccountNumberLast4  CHAR(4)  NOT NULL,   -- the simulator never stores full account numbers
    IFSC                CHAR(11) NOT NULL CONSTRAINT CK_BankDetails_IFSC CHECK (IFSC LIKE '[A-Z][A-Z][A-Z][A-Z]0[A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9][A-Z0-9]'),
    AccountType         NVARCHAR(20) NOT NULL CONSTRAINT CK_BankDetails_Type CHECK (AccountType IN (N'Savings', N'Current')),
    IsPrimary           BIT NOT NULL CONSTRAINT DF_BankDetails_IsPrimary DEFAULT (1),
    CreatedAt           DATETIME2(0) NOT NULL CONSTRAINT DF_BankDetails_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_BankDetails_ClientId ON dbo.BankDetails(ClientId);

CREATE TABLE dbo.Nominees
(
    NomineeId     INT IDENTITY(1,1) CONSTRAINT PK_Nominees PRIMARY KEY,
    ClientId      INT NOT NULL CONSTRAINT FK_Nominees_Clients REFERENCES dbo.Clients(ClientId),
    FullName      NVARCHAR(150) NOT NULL,
    Relationship  NVARCHAR(30)  NOT NULL,
    DateOfBirth   DATE          NOT NULL,
    SharePercent  DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Nominees_Share CHECK (SharePercent > 0 AND SharePercent <= 100)
);
CREATE INDEX IX_Nominees_ClientId ON dbo.Nominees(ClientId);

CREATE TABLE dbo.Onboarding
(
    OnboardingId  INT IDENTITY(1,1) CONSTRAINT PK_Onboarding PRIMARY KEY,
    ClientId      INT NOT NULL CONSTRAINT UQ_Onboarding_ClientId UNIQUE
                  CONSTRAINT FK_Onboarding_Clients REFERENCES dbo.Clients(ClientId),
    CurrentStep   INT NOT NULL CONSTRAINT DF_Onboarding_Step DEFAULT (1) CONSTRAINT CK_Onboarding_Step CHECK (CurrentStep BETWEEN 1 AND 6),
    Status        NVARCHAR(20) NOT NULL CONSTRAINT DF_Onboarding_Status DEFAULT (N'InProgress')
                  CONSTRAINT CK_Onboarding_Status CHECK (Status IN (N'InProgress', N'Submitted', N'Approved', N'Rejected')),
    StartedAt     DATETIME2(0) NOT NULL CONSTRAINT DF_Onboarding_StartedAt DEFAULT (SYSUTCDATETIME()),
    SubmittedAt   DATETIME2(0) NULL,
    CompletedAt   DATETIME2(0) NULL,
    ReviewRemarks NVARCHAR(500) NULL
);

CREATE TABLE dbo.MutualFunds
(
    FundId         INT IDENTITY(1,1) CONSTRAINT PK_MutualFunds PRIMARY KEY,
    SchemeCode     NVARCHAR(20)  NOT NULL CONSTRAINT UQ_MutualFunds_SchemeCode UNIQUE,
    SchemeName     NVARCHAR(200) NOT NULL,
    FundHouse      NVARCHAR(100) NOT NULL,
    Category       NVARCHAR(50)  NOT NULL,
    AssetClass     NVARCHAR(20)  NOT NULL CONSTRAINT CK_MutualFunds_AssetClass CHECK (AssetClass IN (N'Equity', N'Debt', N'Hybrid', N'Gold', N'Liquid')),
    RiskLevel      NVARCHAR(20)  NOT NULL CONSTRAINT CK_MutualFunds_RiskLevel
                   CHECK (RiskLevel IN (N'Low', N'Low to Moderate', N'Moderate', N'Moderately High', N'High', N'Very High')),
    Nav            DECIMAL(18,4) NOT NULL CONSTRAINT CK_MutualFunds_Nav CHECK (Nav > 0),
    NavDate        DATE          NOT NULL,
    ExpenseRatio   DECIMAL(5,2)  NOT NULL,
    MinInvestment  DECIMAL(18,2) NOT NULL CONSTRAINT DF_MutualFunds_MinInvestment DEFAULT (500),
    IsActive       BIT NOT NULL CONSTRAINT DF_MutualFunds_IsActive DEFAULT (1)
);

CREATE TABLE dbo.PortfolioHoldings
(
    HoldingId       INT IDENTITY(1,1) CONSTRAINT PK_PortfolioHoldings PRIMARY KEY,
    ClientId        INT NOT NULL CONSTRAINT FK_PortfolioHoldings_Clients REFERENCES dbo.Clients(ClientId),
    FundId          INT NOT NULL CONSTRAINT FK_PortfolioHoldings_Funds REFERENCES dbo.MutualFunds(FundId),
    Units           DECIMAL(18,4) NOT NULL CONSTRAINT CK_PortfolioHoldings_Units CHECK (Units >= 0),
    InvestedAmount  DECIMAL(18,2) NOT NULL,
    UpdatedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_PortfolioHoldings_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_PortfolioHoldings_ClientFund UNIQUE (ClientId, FundId)
);

CREATE TABLE dbo.Transactions
(
    TransactionId    BIGINT IDENTITY(1,1) CONSTRAINT PK_Transactions PRIMARY KEY,
    ClientId         INT NOT NULL CONSTRAINT FK_Transactions_Clients REFERENCES dbo.Clients(ClientId),
    FundId           INT NOT NULL CONSTRAINT FK_Transactions_Funds REFERENCES dbo.MutualFunds(FundId),
    TransactionType  NVARCHAR(20)  NOT NULL CONSTRAINT CK_Transactions_Type CHECK (TransactionType IN (N'Purchase', N'Redemption', N'SIP')),
    Amount           DECIMAL(18,2) NOT NULL CONSTRAINT CK_Transactions_Amount CHECK (Amount > 0),
    Units            DECIMAL(18,4) NOT NULL,
    Nav              DECIMAL(18,4) NOT NULL,
    TransactionDate  DATETIME2(0)  NOT NULL CONSTRAINT DF_Transactions_Date DEFAULT (SYSUTCDATETIME()),
    Status           NVARCHAR(20)  NOT NULL CONSTRAINT DF_Transactions_Status DEFAULT (N'Completed')
);
CREATE INDEX IX_Transactions_Client_Date ON dbo.Transactions(ClientId, TransactionDate DESC);

CREATE TABLE dbo.Goals
(
    GoalId             INT IDENTITY(1,1) CONSTRAINT PK_Goals PRIMARY KEY,
    ClientId           INT NOT NULL CONSTRAINT FK_Goals_Clients REFERENCES dbo.Clients(ClientId),
    Name               NVARCHAR(100) NOT NULL,
    TargetAmountToday  DECIMAL(18,2) NOT NULL CONSTRAINT CK_Goals_Target CHECK (TargetAmountToday > 0),
    TargetYear         INT NOT NULL CONSTRAINT CK_Goals_Year CHECK (TargetYear BETWEEN 2000 AND 2100),
    InflationPercent   DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_Inflation CHECK (InflationPercent BETWEEN 0 AND 20),
    MonthlySip         DECIMAL(18,2) NOT NULL CONSTRAINT CK_Goals_Sip CHECK (MonthlySip >= 0),
    StepUpPercent      DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_StepUp CHECK (StepUpPercent BETWEEN 0 AND 50),
    EarmarkPercent     DECIMAL(5,2)  NOT NULL CONSTRAINT CK_Goals_Earmark CHECK (EarmarkPercent BETWEEN 0 AND 100),
    CreatedAt          DATETIME2(0)  NOT NULL CONSTRAINT DF_Goals_CreatedAt DEFAULT (SYSUTCDATETIME())
);
CREATE INDEX IX_Goals_ClientId ON dbo.Goals(ClientId);
GO
