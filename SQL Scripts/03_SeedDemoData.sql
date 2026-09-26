/*
    03_SeedDemoData.sql
    Demo data for the simulator. Every fund, person, PAN and account below is fictional.

    Logins (password hashes are ASP.NET Core PasswordHasher V3 format):
        admin@aiwealth.local  / Admin@123   (Admin)
        demo@aiwealth.local   / Demo@1234   (Client, fully onboarded, has a portfolio)
        rahul@aiwealth.local  / Demo@1234   (Client, submitted, waiting for admin review)
        anita@aiwealth.local  / Demo@1234   (Client, onboarding in progress)
*/
USE AIWealthSimulator;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @AdminHash NVARCHAR(512) = N'AQAAAAEAACcQAAAAENvLyWsWneFRzA3+kkR9i8Inqm2+4X/Kb4CqLLTAsORxE6t06vfcEQS0CFVXIX6vKQ==';
DECLARE @DemoHash  NVARCHAR(512) = N'AQAAAAEAACcQAAAAEJ6BS3xTPeB7KeCdGQxgyLTf7BPx2fKwjvHHmzqh6J6+JB96uDqHAPLMSHRluRdMsw==';

BEGIN TRANSACTION;

/* ---------- Mutual fund catalogue (NAVs as of 25 Sep 2026) ---------- */
INSERT dbo.MutualFunds (SchemeCode, SchemeName, FundHouse, Category, AssetClass, RiskLevel, Nav, NavDate, ExpenseRatio, MinInvestment)
VALUES
 (N'AIW-EQ-LC01', N'Bluechip Index Fund - Direct Growth',          N'Demo Mutual Fund', N'Large Cap',          N'Equity', N'Very High',       268.4500, '2026-09-25', 0.20,  500),
 (N'AIW-EQ-FC01', N'Flexi Cap Fund - Direct Growth',               N'Demo Mutual Fund', N'Flexi Cap',          N'Equity', N'Very High',        92.1800, '2026-09-25', 0.65,  500),
 (N'AIW-EQ-MC01', N'Midcap 150 Index Fund - Direct Growth',        N'Demo Mutual Fund', N'Mid Cap',            N'Equity', N'Very High',        27.1000, '2026-09-25', 0.30,  500),
 (N'AIW-EQ-SC01', N'Small Cap Fund - Direct Growth',               N'Demo Mutual Fund', N'Small Cap',          N'Equity', N'Very High',       161.2000, '2026-09-25', 0.70, 1000),
 (N'AIW-EQ-ELSS', N'Tax Saver (ELSS) Fund - Direct Growth',        N'Demo Mutual Fund', N'ELSS',               N'Equity', N'Very High',       118.7500, '2026-09-25', 0.75,  500),
 (N'AIW-HY-BA01', N'Balanced Advantage Fund - Direct Growth',      N'Demo Mutual Fund', N'Balanced Advantage', N'Hybrid', N'High',             45.3200, '2026-09-25', 0.55,  500),
 (N'AIW-DT-CB01', N'Corporate Bond Fund - Direct Growth',          N'Demo Mutual Fund', N'Corporate Bond',     N'Debt',   N'Moderate',         34.1200, '2026-09-25', 0.35,  500),
 (N'AIW-DT-GL01', N'Gilt Fund - Direct Growth',                    N'Demo Mutual Fund', N'Gilt',               N'Debt',   N'Moderate',        101.4000, '2026-09-25', 0.45,  500),
 (N'AIW-GD-FOF1', N'Gold ETF Fund of Fund - Direct Growth',        N'Demo Mutual Fund', N'Gold FoF',           N'Gold',   N'High',             31.8500, '2026-09-25', 0.15,  500),
 (N'AIW-LQ-0001', N'Liquid Fund - Direct Growth',                  N'Demo Mutual Fund', N'Liquid',             N'Liquid', N'Low to Moderate', 4020.5500, '2026-09-25', 0.15,  500);

/* ---------- Admin ---------- */
INSERT dbo.Users (Email, PasswordHash, FullName, Mobile, Role)
VALUES (N'admin@aiwealth.local', @AdminHash, N'Operations Admin', N'9800000001', N'Admin');
DECLARE @AdminId INT = SCOPE_IDENTITY();

/* ---------- Client 1: Priya, approved, invested ---------- */
INSERT dbo.Users (Email, PasswordHash, FullName, Mobile, Role, LastLoginAt)
VALUES (N'demo@aiwealth.local', @DemoHash, N'Priya Sharma', N'9876543210', N'Client', '2026-09-20T10:15:00');
DECLARE @PriyaUser INT = SCOPE_IDENTITY();
INSERT dbo.Clients (UserId, ClientCode, RiskProfile, RiskScore, CreatedAt) VALUES (@PriyaUser, N'AIW000001', N'Balanced', 12, '2025-11-04T09:00:00');
DECLARE @Priya INT = SCOPE_IDENTITY();

INSERT dbo.ClientPersonalDetails (ClientId, FirstName, LastName, DateOfBirth, Gender, AddressLine, City, State, Pincode, Occupation, AnnualIncomeBand)
VALUES (@Priya, N'Priya', N'Sharma', '1989-03-14', N'Female', N'12, Lake View Apartments, Baner', N'Pune', N'Maharashtra', '411045', N'Salaried', N'15-25 Lakh');
INSERT dbo.ClientKYC (ClientId, PAN, AadhaarLast4, KycStatus, SubmittedAt, VerifiedAt, VerifiedByUserId, Remarks)
VALUES (@Priya, 'AKPPS4821L', '4821', N'Verified', '2025-11-04T09:20:00', '2025-11-05T11:00:00', @AdminId, N'Documents match.');
INSERT dbo.BankDetails (ClientId, AccountHolderName, BankName, AccountNumberLast4, IFSC, AccountType)
VALUES (@Priya, N'Priya Sharma', N'Demo Bank', '6604', 'DEMO0001234', N'Savings');
INSERT dbo.Nominees (ClientId, FullName, Relationship, DateOfBirth, SharePercent)
VALUES (@Priya, N'Meera Sharma', N'Mother', '1962-07-02', 100);
INSERT dbo.Onboarding (ClientId, CurrentStep, Status, StartedAt, SubmittedAt, CompletedAt, ReviewRemarks)
VALUES (@Priya, 6, N'Approved', '2025-11-04T09:00:00', '2025-11-04T09:40:00', '2025-11-05T11:00:00', N'Approved.');

INSERT dbo.PortfolioHoldings (ClientId, FundId, Units, InvestedAmount)
SELECT @Priya, f.FundId, v.Units, v.Invested
FROM (VALUES (N'AIW-EQ-FC01', 1520.3000, 110000.00),
             (N'AIW-EQ-LC01',  400.0000,  85000.00),
             (N'AIW-DT-CB01', 5200.0000, 165000.00),
             (N'AIW-GD-FOF1', 1100.0000,  28000.00),
             (N'AIW-LQ-0001',   12.0000,  47000.00)) AS v(SchemeCode, Units, Invested)
JOIN dbo.MutualFunds f ON f.SchemeCode = v.SchemeCode;

INSERT dbo.Transactions (ClientId, FundId, TransactionType, Amount, Units, Nav, TransactionDate)
SELECT @Priya, f.FundId, v.TxnType, v.Amount, v.Units, ROUND(v.Amount / v.Units, 4), v.TxnDate
FROM (VALUES (N'AIW-EQ-FC01', N'Purchase',  60000.00,  880.3000, '2025-11-06T10:00:00'),
             (N'AIW-EQ-FC01', N'SIP',       50000.00,  640.0000, '2026-04-06T10:00:00'),
             (N'AIW-EQ-LC01', N'Purchase',  85000.00,  400.0000, '2025-11-06T10:05:00'),
             (N'AIW-DT-CB01', N'Purchase', 165000.00, 5200.0000, '2025-11-06T10:10:00'),
             (N'AIW-GD-FOF1', N'Purchase',  28000.00, 1100.0000, '2026-01-12T12:00:00'),
             (N'AIW-LQ-0001', N'Purchase',  47000.00,   12.0000, '2026-06-30T16:00:00')) AS v(SchemeCode, TxnType, Amount, Units, TxnDate)
JOIN dbo.MutualFunds f ON f.SchemeCode = v.SchemeCode;

INSERT dbo.Goals (ClientId, Name, TargetAmountToday, TargetYear, InflationPercent, MonthlySip, StepUpPercent, EarmarkPercent)
-- Sized so the demo shows both states: retirement "at risk" (about 58%) and education "on track" (about 98%).
VALUES (@Priya, N'Retire at 55',            15000000.00, 2044, 6.00, 40000.00, 10.00, 70.00),
       (@Priya, N'Daughter''s engineering degree', 2500000.00, 2038, 8.00, 20000.00, 10.00, 30.00);

/* ---------- Client 2: Rahul, submitted, awaiting review ---------- */
INSERT dbo.Users (Email, PasswordHash, FullName, Mobile, Role)
VALUES (N'rahul@aiwealth.local', @DemoHash, N'Rahul Kulkarni', N'9123456780', N'Client');
DECLARE @RahulUser INT = SCOPE_IDENTITY();
INSERT dbo.Clients (UserId, ClientCode, RiskProfile, RiskScore, CreatedAt) VALUES (@RahulUser, N'AIW000002', N'Growth', 15, '2026-09-22T14:00:00');
DECLARE @Rahul INT = SCOPE_IDENTITY();

INSERT dbo.ClientPersonalDetails (ClientId, FirstName, LastName, DateOfBirth, Gender, AddressLine, City, State, Pincode, Occupation, AnnualIncomeBand)
VALUES (@Rahul, N'Rahul', N'Kulkarni', '1995-08-21', N'Male', N'Flat 7B, Indiranagar 2nd Stage', N'Bengaluru', N'Karnataka', '560038', N'Self-employed', N'25-50 Lakh');
INSERT dbo.ClientKYC (ClientId, PAN, AadhaarLast4, KycStatus, SubmittedAt)
VALUES (@Rahul, 'BMRPK7310Q', '7310', N'Submitted', '2026-09-22T14:20:00');
INSERT dbo.BankDetails (ClientId, AccountHolderName, BankName, AccountNumberLast4, IFSC, AccountType)
VALUES (@Rahul, N'Rahul Kulkarni', N'Demo Bank', '0917', 'DEMO0005678', N'Savings');
INSERT dbo.Nominees (ClientId, FullName, Relationship, DateOfBirth, SharePercent)
VALUES (@Rahul, N'Sneha Kulkarni', N'Spouse', '1996-01-30', 100);
INSERT dbo.Onboarding (ClientId, CurrentStep, Status, StartedAt, SubmittedAt)
VALUES (@Rahul, 6, N'Submitted', '2026-09-22T14:00:00', '2026-09-22T14:35:00');

/* ---------- Client 3: Anita, stopped at the bank step ---------- */
INSERT dbo.Users (Email, PasswordHash, FullName, Mobile, Role)
VALUES (N'anita@aiwealth.local', @DemoHash, N'Anita Desai', N'9988776655', N'Client');
DECLARE @AnitaUser INT = SCOPE_IDENTITY();
INSERT dbo.Clients (UserId, ClientCode, CreatedAt) VALUES (@AnitaUser, N'AIW000003', '2026-09-24T18:30:00');
DECLARE @Anita INT = SCOPE_IDENTITY();

INSERT dbo.ClientPersonalDetails (ClientId, FirstName, LastName, DateOfBirth, Gender, AddressLine, City, State, Pincode, Occupation, AnnualIncomeBand)
VALUES (@Anita, N'Anita', N'Desai', '1978-12-05', N'Female', N'3, Sunrise Bungalows, Satellite', N'Ahmedabad', N'Gujarat', '380015', N'Business', N'50 Lakh+');
INSERT dbo.ClientKYC (ClientId, PAN, AadhaarLast4, KycStatus, SubmittedAt)
VALUES (@Anita, 'CQDPD2206M', '2206', N'Submitted', '2026-09-24T18:45:00');
INSERT dbo.Onboarding (ClientId, CurrentStep, Status, StartedAt)
VALUES (@Anita, 3, N'InProgress', '2026-09-24T18:30:00');

COMMIT TRANSACTION;
GO
