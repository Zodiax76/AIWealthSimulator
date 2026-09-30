/*
    03_SeedDemoData.sql
    Synthetic demo data for development and demonstrations. DEVELOPMENT ONLY: never run it on a real system.
    Every person, PAN, UCC, bank account, document and NAV below is invented.

    Demo logins (hashes are ASP.NET Core PasswordHasher V3; the passwords are documented demo passwords):
        admin@aiwealth.local     Admin@123   Admin  (Operations Admin)
        verifier@aiwealth.local  Admin@123   Admin  (KYC Verifier)
        demo@aiwealth.local      Demo@1234   Priya Sharma      Individual  InvestmentReady (portfolio, SIPs, goals)
        rahul@aiwealth.local     Demo@1234   Rahul Kulkarni    Individual  SubmittedForVerification
        anita@aiwealth.local     Demo@1234   Anita Desai       Individual  InProgress, stuck at the bank step
        vikram@aiwealth.local    Demo@1234   Vikram & Kavita Mehta  Joint  VerificationInProgress
        arjun@aiwealth.local     Demo@1234   Arjun Nair        NRE/NRO     ChangesRequested (passport copy rejected)
        lakshmi@aiwealth.local   Demo@1234   Aarav Iyer (minor), guardian Lakshmi Iyer   Verified, not yet InvestmentReady
        sneha@aiwealth.local     Demo@1234   Sneha Patil       (type not chosen)  NotStarted
        farhan@aiwealth.local    Demo@1234   Farhan Qureshi    Individual  Rejected
        rohan@aiwealth.local     Demo@1234   Rohan & Meera Kapoor   Joint  InvestmentReady (portfolio)
*/
USE AIWealthSimulatorDB;
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

DECLARE @AdminHash NVARCHAR(512) = N'AQAAAAEAACcQAAAAENvLyWsWneFRzA3+kkR9i8Inqm2+4X/Kb4CqLLTAsORxE6t06vfcEQS0CFVXIX6vKQ==';
DECLARE @DemoHash  NVARCHAR(512) = N'AQAAAAEAACcQAAAAEJ6BS3xTPeB7KeCdGQxgyLTf7BPx2fKwjvHHmzqh6J6+JB96uDqHAPLMSHRluRdMsw==';

/* ---------- Roles and admins ---------- */
INSERT dbo.Roles (RoleId, RoleName) VALUES (1, N'Admin'), (2, N'Client');

INSERT dbo.Users (RoleId, FullName, Email, Mobile, PasswordHash, CreatedAt)
VALUES (1, N'Operations Admin', N'admin@aiwealth.local', '9800000001', @AdminHash, '2025-01-01T00:00:00');
DECLARE @Admin INT = SCOPE_IDENTITY();
INSERT dbo.Users (RoleId, FullName, Email, Mobile, PasswordHash, CreatedAt)
VALUES (1, N'KYC Verifier', N'verifier@aiwealth.local', '9800000002', @AdminHash, '2025-01-01T00:00:00');
DECLARE @Verifier INT = SCOPE_IDENTITY();

/* ---------- Client logins and accounts (UCCs come from dbo.UccSequence: AIW100001, ...) ---------- */
DECLARE @U TABLE (Tag VARCHAR(10) PRIMARY KEY, UserId INT, ClientId INT);

INSERT dbo.Users (RoleId, FullName, Email, Mobile, PasswordHash, CreatedAt, LastLoginAt)
SELECT 2, v.FullName, v.Email, v.Mobile, @DemoHash, v.CreatedAt, v.LastLogin
FROM (VALUES
    (1, N'Priya Sharma',   N'demo@aiwealth.local',    '9876543210', '2025-02-20T09:00:00', '2026-09-24T10:15:00'),
    (2, N'Rahul Kulkarni', N'rahul@aiwealth.local',   '9123456780', '2026-09-22T14:00:00', '2026-09-22T14:35:00'),
    (3, N'Anita Desai',    N'anita@aiwealth.local',   '9988776655', '2026-09-24T18:30:00', '2026-09-24T19:05:00'),
    (4, N'Vikram Mehta',   N'vikram@aiwealth.local',  '9822012345', '2026-09-18T11:00:00', '2026-09-19T08:40:00'),
    (5, N'Arjun Nair',     N'arjun@aiwealth.local',   '9745011223', '2026-09-15T06:30:00', '2026-09-23T07:10:00'),
    (6, N'Lakshmi Iyer',   N'lakshmi@aiwealth.local', '9840098765', '2026-09-10T12:00:00', '2026-09-21T12:30:00'),
    (7, N'Sneha Patil',    N'sneha@aiwealth.local',   '9765432109', '2026-09-25T16:45:00', NULL),
    (8, N'Farhan Qureshi', N'farhan@aiwealth.local',  '9870011122', '2026-09-05T10:00:00', '2026-09-06T09:00:00'),
    (9, N'Rohan Kapoor',   N'rohan@aiwealth.local',   '9811122233', '2025-09-15T10:00:00', '2026-09-20T18:00:00')
) AS v(Seq, FullName, Email, Mobile, CreatedAt, LastLogin)
ORDER BY v.Seq;

-- Label each new login so the rest of the script can refer to it.
INSERT @U (Tag, UserId)
SELECT t.Tag, u.UserId
FROM (VALUES ('priya', N'demo@aiwealth.local'), ('rahul', N'rahul@aiwealth.local'), ('anita', N'anita@aiwealth.local'),
             ('vikram', N'vikram@aiwealth.local'), ('arjun', N'arjun@aiwealth.local'), ('lakshmi', N'lakshmi@aiwealth.local'),
             ('sneha', N'sneha@aiwealth.local'), ('farhan', N'farhan@aiwealth.local'), ('rohan', N'rohan@aiwealth.local')) AS t(Tag, Email)
JOIN dbo.Users u ON u.Email = t.Email;

-- One client account per login, created in a fixed order so the UCCs are predictable.
DECLARE @Order TABLE (Seq INT, Tag VARCHAR(10), ClientType VARCHAR(12) NULL, HoldingMode VARCHAR(20) NULL,
                      RiskProfile VARCHAR(20) NULL, RiskScore TINYINT NULL, CreatedAt DATETIME2(0));
INSERT @Order VALUES
    (1, 'priya',   'Individual', 'Single',           'Balanced', 12, '2025-02-20T09:00:00'),
    (2, 'rahul',   'Individual', 'Single',           NULL, NULL,     '2026-09-22T14:00:00'),
    (3, 'anita',   'Individual', 'Single',           NULL, NULL,     '2026-09-24T18:30:00'),
    (4, 'vikram',  'Joint',      'AnyoneOrSurvivor', NULL, NULL,     '2026-09-18T11:00:00'),
    (5, 'arjun',   'NRI',        'Single',           NULL, NULL,     '2026-09-15T06:30:00'),
    (6, 'lakshmi', 'Minor',      'Single',           NULL, NULL,     '2026-09-10T12:00:00'),
    (7, 'sneha',   NULL,         NULL,               NULL, NULL,     '2026-09-25T16:45:00'),
    (8, 'farhan',  'Individual', 'Single',           NULL, NULL,     '2026-09-05T10:00:00'),
    (9, 'rohan',   'Joint',      'Jointly',          'Growth', 15,   '2025-09-15T10:00:00');

DECLARE @Seq INT = 1;
WHILE @Seq <= 9
BEGIN
    INSERT dbo.Clients (UserId, ClientType, HoldingMode, RiskProfile, RiskScore, RiskProfiledAt, CreatedAt)
    SELECT u.UserId, o.ClientType, o.HoldingMode, o.RiskProfile, o.RiskScore, CASE WHEN o.RiskProfile IS NULL THEN NULL ELSE o.CreatedAt END, o.CreatedAt
    FROM @Order o JOIN @U u ON u.Tag = o.Tag WHERE o.Seq = @Seq;
    UPDATE u SET ClientId = SCOPE_IDENTITY() FROM @U u JOIN @Order o ON o.Tag = u.Tag WHERE o.Seq = @Seq;
    SET @Seq += 1;
END

DECLARE @Priya INT   = (SELECT ClientId FROM @U WHERE Tag = 'priya'),   @PriyaU INT   = (SELECT UserId FROM @U WHERE Tag = 'priya');
DECLARE @Rahul INT   = (SELECT ClientId FROM @U WHERE Tag = 'rahul'),   @RahulU INT   = (SELECT UserId FROM @U WHERE Tag = 'rahul');
DECLARE @Anita INT   = (SELECT ClientId FROM @U WHERE Tag = 'anita'),   @AnitaU INT   = (SELECT UserId FROM @U WHERE Tag = 'anita');
DECLARE @Vikram INT  = (SELECT ClientId FROM @U WHERE Tag = 'vikram'),  @VikramU INT  = (SELECT UserId FROM @U WHERE Tag = 'vikram');
DECLARE @Arjun INT   = (SELECT ClientId FROM @U WHERE Tag = 'arjun'),   @ArjunU INT   = (SELECT UserId FROM @U WHERE Tag = 'arjun');
DECLARE @Aarav INT   = (SELECT ClientId FROM @U WHERE Tag = 'lakshmi'), @LakshmiU INT = (SELECT UserId FROM @U WHERE Tag = 'lakshmi');
DECLARE @Sneha INT   = (SELECT ClientId FROM @U WHERE Tag = 'sneha');
DECLARE @Farhan INT  = (SELECT ClientId FROM @U WHERE Tag = 'farhan'),  @FarhanU INT  = (SELECT UserId FROM @U WHERE Tag = 'farhan');
DECLARE @Rohan INT   = (SELECT ClientId FROM @U WHERE Tag = 'rohan'),   @RohanU INT   = (SELECT UserId FROM @U WHERE Tag = 'rohan');

/* ---------- People on each account (step 2 and the type-specific part of step 3) ---------- */
INSERT dbo.ClientHolders (ClientId, HolderRole, FullName, DateOfBirth, Gender, PanDemo, RelationshipToPrimary, Mobile, Email, EnteredByRole, UpdatedByUserId, UpdatedAt)
VALUES
 (@Priya,  'Primary',  N'Priya Sharma',   '1989-03-14', 'Female', 'AKPPS4821L', NULL,       NULL, NULL, 'Client', @PriyaU,  '2025-02-20T09:10:00'),
 (@Rahul,  'Primary',  N'Rahul Kulkarni', '1995-08-21', 'Male',   'BMRPK7310Q', NULL,       NULL, NULL, 'Client', @RahulU,  '2026-09-22T14:05:00'),
 (@Anita,  'Primary',  N'Anita Desai',    '1978-12-05', 'Female', 'CQDPD2206M', NULL,       NULL, NULL, 'Client', @AnitaU,  '2026-09-24T18:35:00'),
 (@Vikram, 'Primary',  N'Vikram Mehta',   '1981-04-02', 'Male',   'AGHPM3344K', NULL,       NULL, NULL, 'Client', @VikramU, '2026-09-18T11:05:00'),
 (@Vikram, 'Second',   N'Kavita Mehta',   '1984-11-19', 'Female', 'AGHPM7788L', N'Spouse', '9822054321', N'kavita.mehta@example.com', 'Admin', @Admin, '2026-09-19T10:00:00'),
 (@Arjun,  'Primary',  N'Arjun Nair',     '1990-01-27', 'Male',   'DNKPN4410J', NULL,       NULL, NULL, 'Client', @ArjunU,  '2026-09-15T06:35:00'),
 (@Aarav,  'Primary',  N'Aarav Iyer',     '2014-06-10', 'Male',   NULL,         NULL,       NULL, NULL, 'Client', @LakshmiU, '2026-09-10T12:05:00'),
 (@Aarav,  'Guardian', N'Lakshmi Iyer',   '1984-08-30', 'Female', 'BLKPI5530R', N'Mother',  '9840098765', N'lakshmi@aiwealth.local', 'Client', @LakshmiU, '2026-09-10T12:10:00'),
 (@Farhan, 'Primary',  N'Farhan Qureshi', '1992-05-15', 'Male',   'EQRPQ9021A', NULL,       NULL, NULL, 'Client', @FarhanU, '2026-09-05T10:05:00'),
 (@Rohan,  'Primary',  N'Rohan Kapoor',   '1986-02-11', 'Male',   'AKLPK6612H', NULL,       NULL, NULL, 'Client', @RohanU,  '2025-09-15T10:05:00'),
 (@Rohan,  'Second',   N'Meera Kapoor',   '1988-09-23', 'Female', 'AKLPK6613J', N'Spouse', '9811199988', NULL, 'Client', @RohanU, '2025-09-15T10:10:00');

INSERT dbo.ClientPersonalDetails (ClientId, FatherOrSpouseName, Occupation, AnnualIncomeBand, AddressLine1, AddressLine2, City, State, Pincode, TaxResidency, EnteredByRole, UpdatedByUserId, UpdatedAt)
VALUES
 (@Priya,  N'Rakesh Sharma',   'Salaried',     '15-25 Lakh', N'12, Lake View Apartments', N'Baner',         N'Pune',      N'Maharashtra', '411045', 'India',  'Client', @PriyaU,   '2025-02-20T09:15:00'),
 (@Rahul,  N'Suresh Kulkarni', 'SelfEmployed', '25-50 Lakh', N'Flat 7B, Lotus Residency', N'Indiranagar',   N'Bengaluru', N'Karnataka',   '560038', 'India',  'Client', @RahulU,   '2026-09-22T14:10:00'),
 (@Anita,  N'Mahesh Desai',    'Business',     'Above 50 Lakh', N'3, Sunrise Bungalows', N'Satellite',    N'Ahmedabad', N'Gujarat',     '380015', 'India',  'Client', @AnitaU,   '2026-09-24T18:45:00'),
 (@Vikram, N'Anil Mehta',      'Salaried',     '25-50 Lakh', N'B-404, Palm Grove',        N'Andheri West',  N'Mumbai',    N'Maharashtra', '400053', 'India',  'Client', @VikramU,  '2026-09-18T11:15:00'),
 (@Arjun,  N'Gopinath Nair',   'Salaried',     'Above 50 Lakh', NULL, NULL, NULL, NULL, NULL,                                                    'Abroad', 'Client', @ArjunU,   '2026-09-15T06:45:00'),
 (@Aarav,  N'Ravi Iyer',       'Student',      'Below 5 Lakh', N'22, Temple Street',      N'Mylapore',      N'Chennai',   N'Tamil Nadu',  '600004', 'India',  'Client', @LakshmiU, '2026-09-10T12:15:00'),
 (@Farhan, N'Imran Qureshi',   'Salaried',     '5-15 Lakh',  N'9, Rose Villa',            N'Banjara Hills', N'Hyderabad', N'Telangana',   '500034', 'India',  'Client', @FarhanU,  '2026-09-05T10:15:00'),
 (@Rohan,  N'Vinod Kapoor',    'Professional', 'Above 50 Lakh', N'C-12, Green Park',      N'Hauz Khas',     N'New Delhi', N'Delhi',       '110016', 'India',  'Client', @RohanU,   '2025-09-15T10:15:00');

INSERT dbo.ClientNriDetails (ClientId, NriAccountType, CountryOfResidence, OverseasAddress, OverseasCity, PassportNumberDemo, EnteredByRole, UpdatedByUserId, UpdatedAt)
VALUES (@Arjun, 'NRE', N'United Arab Emirates', N'Marina Heights, Dubai Marina', N'Dubai', 'Z1234567', 'Client', @ArjunU, '2026-09-15T06:50:00');

/* ---------- Step 4: nominees (Aarav is a minor, so nomination doesn't apply; Farhan opted out) ---------- */
INSERT dbo.ClientNominees (ClientId, FullName, Relationship, DateOfBirth, SharePercent, GuardianName, EnteredByRole, UpdatedByUserId, UpdatedAt)
VALUES
 (@Priya,  N'Meera Sharma',    N'Mother',  '1962-07-02',  60, NULL,              'Client', @PriyaU,  '2025-02-20T09:20:00'),
 (@Priya,  N'Isha Sharma',     N'Daughter','2016-05-18',  40, N'Priya Sharma',   'Client', @PriyaU,  '2025-02-20T09:21:00'),
 (@Rahul,  N'Sneha Kulkarni',  N'Spouse',  '1996-01-30', 100, NULL,              'Client', @RahulU,  '2026-09-22T14:15:00'),
 (@Anita,  N'Kiran Desai',     N'Son',     '2003-03-09', 100, NULL,              'Client', @AnitaU,  '2026-09-24T18:55:00'),
 (@Vikram, N'Riya Mehta',      N'Daughter','2012-02-14', 100, N'Kavita Mehta',   'Client', @VikramU, '2026-09-18T11:20:00'),
 (@Arjun,  N'Gopinath Nair',   N'Father',  '1958-10-01', 100, NULL,              'Client', @ArjunU,  '2026-09-15T06:55:00'),
 (@Rohan,  N'Kabir Kapoor',    N'Son',     '2015-07-07', 100, N'Rohan Kapoor',   'Client', @RohanU,  '2025-09-15T10:20:00');

/* ---------- Step 5: bank accounts (only the last 4 digits are kept). Anita and Sneha haven't reached this step. ---------- */
INSERT dbo.ClientBankDetails (ClientId, AccountHolderName, BankName, AccountNumberLast4, IFSC, AccountType, EnteredByRole, UpdatedByUserId, UpdatedAt)
VALUES
 (@Priya,  N'Priya Sharma',      N'Demo Bank of India', '6604', 'DEMO0001234', 'Savings', 'Client', @PriyaU,   '2025-02-20T09:25:00'),
 (@Rahul,  N'Rahul Kulkarni',    N'Demo Bank of India', '0917', 'DEMO0005678', 'Savings', 'Client', @RahulU,   '2026-09-22T14:20:00'),
 (@Vikram, N'Vikram Mehta',      N'Sample Co-op Bank',  '3321', 'SMPL0004411', 'Savings', 'Client', @VikramU,  '2026-09-18T11:25:00'),
 (@Arjun,  N'Arjun Nair',        N'Demo Bank of India', '7788', 'DEMO0009900', 'NRE',     'Client', @ArjunU,   '2026-09-15T07:00:00'),
 (@Aarav,  N'Aarav Iyer',        N'Sample Co-op Bank',  '1450', 'SMPL0002020', 'Savings', 'Client', @LakshmiU, '2026-09-10T12:20:00'),
 (@Farhan, N'Farhan Qureshi',    N'Demo Bank of India', '5012', 'DEMO0003344', 'Savings', 'Client', @FarhanU,  '2026-09-05T10:20:00'),
 (@Rohan,  N'Rohan Kapoor',      N'Sample Co-op Bank',  '8080', 'SMPL0007070', 'Savings', 'Client', @RohanU,   '2025-09-15T10:25:00');

/* ---------- Step 6: demo documents. Each is a tiny generated PDF that says it is a synthetic sample. ---------- */
DECLARE @Docs TABLE (ClientId INT, UserId INT, DocumentType VARCHAR(30), Label VARCHAR(80), Review VARCHAR(10), Remarks NVARCHAR(500) NULL, UploadedAt DATETIME2(0));
INSERT @Docs VALUES
 (@Priya,  @PriyaU,   'IdentityProof',            'Priya Sharma - identity proof',        'Accepted', NULL, '2025-02-20T09:30:00'),
 (@Priya,  @PriyaU,   'AddressProof',             'Priya Sharma - address proof',         'Accepted', NULL, '2025-02-20T09:31:00'),
 (@Priya,  @PriyaU,   'Photograph',               'Priya Sharma - photograph',            'Accepted', NULL, '2025-02-20T09:32:00'),
 (@Rahul,  @RahulU,   'IdentityProof',            'Rahul Kulkarni - identity proof',      'Pending',  NULL, '2026-09-22T14:25:00'),
 (@Rahul,  @RahulU,   'AddressProof',             'Rahul Kulkarni - address proof',       'Pending',  NULL, '2026-09-22T14:26:00'),
 (@Rahul,  @RahulU,   'Photograph',               'Rahul Kulkarni - photograph',          'Pending',  NULL, '2026-09-22T14:27:00'),
 (@Vikram, @VikramU,  'IdentityProof',            'Vikram Mehta - identity proof',        'Accepted', NULL, '2026-09-18T11:30:00'),
 (@Vikram, @VikramU,  'AddressProof',             'Vikram Mehta - address proof',         'Accepted', NULL, '2026-09-18T11:31:00'),
 (@Vikram, @VikramU,  'Photograph',               'Vikram Mehta - photograph',            'Pending',  NULL, '2026-09-18T11:32:00'),
 (@Vikram, @VikramU,  'JointHolderIdentityProof', 'Kavita Mehta - identity proof',        'Pending',  NULL, '2026-09-18T11:33:00'),
 (@Arjun,  @ArjunU,   'IdentityProof',            'Arjun Nair - identity proof',          'Accepted', NULL, '2026-09-15T07:05:00'),
 (@Arjun,  @ArjunU,   'AddressProof',             'Arjun Nair - address proof',           'Accepted', NULL, '2026-09-15T07:06:00'),
 (@Arjun,  @ArjunU,   'Photograph',               'Arjun Nair - photograph',              'Accepted', NULL, '2026-09-15T07:07:00'),
 (@Arjun,  @ArjunU,   'PassportCopy',             'Arjun Nair - passport copy',           'Rejected', N'The passport copy is blurred. Please upload a clear scan of the photo page.', '2026-09-15T07:08:00'),
 (@Arjun,  @ArjunU,   'OverseasAddressProof',     'Arjun Nair - overseas address proof',  'Accepted', NULL, '2026-09-15T07:09:00'),
 (@Aarav,  @LakshmiU, 'IdentityProof',            'Aarav Iyer - identity proof',          'Accepted', NULL, '2026-09-10T12:25:00'),
 (@Aarav,  @LakshmiU, 'AddressProof',             'Aarav Iyer - address proof',           'Accepted', NULL, '2026-09-10T12:26:00'),
 (@Aarav,  @LakshmiU, 'Photograph',               'Aarav Iyer - photograph',              'Accepted', NULL, '2026-09-10T12:27:00'),
 (@Aarav,  @LakshmiU, 'MinorAgeProof',            'Aarav Iyer - birth certificate',       'Accepted', NULL, '2026-09-10T12:28:00'),
 (@Aarav,  @LakshmiU, 'GuardianIdentityProof',    'Lakshmi Iyer - identity proof',        'Accepted', NULL, '2026-09-10T12:29:00'),
 (@Farhan, @FarhanU,  'IdentityProof',            'Farhan Qureshi - identity proof',      'Rejected', N'The name on the document does not match the application.', '2026-09-05T10:25:00'),
 (@Farhan, @FarhanU,  'AddressProof',             'Farhan Qureshi - address proof',       'Accepted', NULL, '2026-09-05T10:26:00'),
 (@Farhan, @FarhanU,  'Photograph',               'Farhan Qureshi - photograph',          'Accepted', NULL, '2026-09-05T10:27:00'),
 (@Rohan,  @RohanU,   'IdentityProof',            'Rohan Kapoor - identity proof',        'Accepted', NULL, '2025-09-15T10:30:00'),
 (@Rohan,  @RohanU,   'AddressProof',             'Rohan Kapoor - address proof',         'Accepted', NULL, '2025-09-15T10:31:00'),
 (@Rohan,  @RohanU,   'Photograph',               'Rohan Kapoor - photograph',            'Accepted', NULL, '2025-09-15T10:32:00'),
 (@Rohan,  @RohanU,   'JointHolderIdentityProof', 'Meera Kapoor - identity proof',        'Accepted', NULL, '2025-09-15T10:33:00');

INSERT dbo.ClientDocuments (ClientId, DocumentType, OriginalFileName, ContentType, SizeBytes, Sha256, Content, ReviewStatus, ReviewRemarks,
                            ReviewedByUserId, ReviewedAt, UploadedByRole, UploadedByUserId, UploadedAt)
SELECT d.ClientId, d.DocumentType, CONCAT(LOWER(d.DocumentType), '.pdf'), 'application/pdf',
       DATALENGTH(p.Bytes), HASHBYTES('SHA2_256', p.Bytes), p.Bytes,
       d.Review, d.Remarks,
       CASE WHEN d.Review = 'Pending' THEN NULL ELSE @Verifier END,
       CASE WHEN d.Review = 'Pending' THEN NULL ELSE DATEADD(HOUR, 20, d.UploadedAt) END,
       'Client', d.UserId, d.UploadedAt
FROM @Docs d
CROSS APPLY (SELECT CAST(CONCAT(
    '%PDF-1.4', CHAR(10),
    '1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj', CHAR(10),
    '2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj', CHAR(10),
    '3 0 obj<</Type/Page/MediaBox[0 0 420 200]/Parent 2 0 R/Resources<</Font<</F1 4 0 R>>>>/Contents 5 0 R>>endobj', CHAR(10),
    '4 0 obj<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>endobj', CHAR(10),
    '5 0 obj<</Length 150>>stream', CHAR(10),
    'BT /F1 16 Tf 24 140 Td (SAMPLE DOCUMENT - SYNTHETIC DEMO DATA) Tj 0 -32 Td /F1 12 Tf (', d.Label, ') Tj 0 -24 Td (AI Wealth Simulator - not a real KYC document) Tj ET', CHAR(10),
    'endstream endobj', CHAR(10), 'trailer<</Root 1 0 R>>', CHAR(10), '%%EOF') AS VARBINARY(MAX)) AS Bytes) AS p;

/* ---------- Onboarding status ---------- */
INSERT dbo.ClientOnboarding (ClientId, Status, CurrentStep, NomineeDecision, StartedAt, SubmittedAt, VerifiedAt, VerifiedByUserId,
                             InvestmentReadyAt, InvestmentReadyByUserId, InvestmentReadyNotes, RejectedAt, RejectedByUserId, RejectionReason, UpdatedAt)
VALUES
 (@Priya,  'InvestmentReady',          7, 'Nominate', '2025-02-20T09:10:00', '2025-02-20T09:40:00', '2025-02-21T11:00:00', @Verifier,
           '2025-02-21T11:30:00', @Admin, N'All sections verified; documents match.', NULL, NULL, NULL, '2025-02-21T11:30:00'),
 (@Rahul,  'SubmittedForVerification', 7, 'Nominate', '2026-09-22T14:05:00', '2026-09-22T14:35:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-22T14:35:00'),
 (@Anita,  'InProgress',               5, 'Nominate', '2026-09-24T18:35:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-24T18:55:00'),
 (@Vikram, 'VerificationInProgress',   7, 'Nominate', '2026-09-18T11:05:00', '2026-09-18T11:40:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-19T10:00:00'),
 (@Arjun,  'ChangesRequested',         7, 'Nominate', '2026-09-15T06:35:00', '2026-09-15T07:15:00', NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-16T09:00:00'),
 (@Aarav,  'Verified',                 7, NULL,       '2026-09-10T12:05:00', '2026-09-10T12:40:00', '2026-09-12T15:00:00', @Verifier, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-12T15:00:00'),
 (@Sneha,  'NotStarted',               2, NULL,       NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, '2026-09-25T16:45:00'),
 (@Farhan, 'Rejected',                 7, 'OptOut',   '2026-09-05T10:05:00', '2026-09-05T10:40:00', NULL, NULL, NULL, NULL, NULL,
           '2026-09-07T12:00:00', @Admin, N'The identity document belongs to a different person. Please register again with your own documents.', '2026-09-07T12:00:00'),
 (@Rohan,  'InvestmentReady',          7, 'Nominate', '2025-09-15T10:05:00', '2025-09-15T10:40:00', '2025-09-16T12:00:00', @Verifier,
           '2025-09-16T12:30:00', @Admin, N'Joint account verified for both holders.', NULL, NULL, NULL, '2025-09-16T12:30:00');

/* ---------- Section reviews: nine rows per client; sections that don't apply to the client type are NotApplicable
              (until a type is chosen, the type-specific sections count as not applicable) ---------- */
INSERT dbo.OnboardingSectionStatus (ClientId, SectionCode, ReviewStatus)
SELECT c.ClientId, s.Code,
       CASE WHEN (s.Code = 'JointHolders' AND ISNULL(c.ClientType, '') <> 'Joint')
              OR (s.Code = 'Nri'          AND ISNULL(c.ClientType, '') <> 'NRI')
              OR (s.Code = 'Guardian'     AND ISNULL(c.ClientType, '') <> 'Minor')
              OR (s.Code = 'Nominees'     AND c.ClientType = 'Minor')
            THEN 'NotApplicable' ELSE 'PendingReview' END
FROM dbo.Clients c
CROSS JOIN (VALUES ('Registration'), ('Kyc'), ('Personal'), ('JointHolders'), ('Nri'), ('Guardian'), ('Nominees'), ('Bank'), ('Documents')) AS s(Code);

-- Clients whose review is complete: every applicable section verified.
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'Verified', ReviewedByUserId = @Verifier,
    ReviewedAt = CASE ClientId WHEN @Priya THEN '2025-02-21T10:30:00' WHEN @Aarav THEN '2026-09-12T14:30:00' ELSE '2025-09-16T11:30:00' END
WHERE ClientId IN (@Priya, @Aarav, @Rohan) AND ReviewStatus = 'PendingReview';

-- Vikram and Kavita: review under way. Kavita's details were corrected by operations and are awaiting re-review.
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'Verified', ReviewedByUserId = @Verifier, ReviewedAt = '2026-09-19T09:30:00'
WHERE ClientId = @Vikram AND SectionCode IN ('Registration', 'Kyc', 'Personal', 'Nominees');
UPDATE dbo.OnboardingSectionStatus
SET LastEditedByRole = 'Admin', LastEditedByUserId = @Admin, LastEditedAt = '2026-09-19T10:00:00'
WHERE ClientId = @Vikram AND SectionCode = 'JointHolders';

-- Arjun: two corrections requested.
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'Verified', ReviewedByUserId = @Verifier, ReviewedAt = '2026-09-16T08:30:00'
WHERE ClientId = @Arjun AND SectionCode IN ('Registration', 'Kyc', 'Personal', 'Nominees', 'Bank');
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'ChangesRequired', ReviewedByUserId = @Verifier, ReviewedAt = '2026-09-16T08:45:00',
    ReviewRemarks = N'Please add the building or villa number to your overseas address.'
WHERE ClientId = @Arjun AND SectionCode = 'Nri';
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'ChangesRequired', ReviewedByUserId = @Verifier, ReviewedAt = '2026-09-16T08:50:00',
    ReviewRemarks = N'The passport copy is blurred. Please upload a clear scan of the photo page.'
WHERE ClientId = @Arjun AND SectionCode = 'Documents';

-- Farhan: identity documents failed, application rejected.
UPDATE dbo.OnboardingSectionStatus
SET ReviewStatus = 'ChangesRequired', ReviewedByUserId = @Admin, ReviewedAt = '2026-09-07T11:50:00',
    ReviewRemarks = N'The identity document belongs to a different person.'
WHERE ClientId = @Farhan AND SectionCode IN ('Documents');

UPDATE dbo.OnboardingSectionStatus SET LastEditedByRole = 'Client', LastEditedAt = SYSUTCDATETIME()
WHERE LastEditedByRole IS NULL AND ReviewStatus <> 'NotApplicable'
  AND ClientId <> @Sneha;
UPDATE s SET LastEditedByUserId = c.UserId, LastEditedAt = o.SubmittedAt
FROM dbo.OnboardingSectionStatus s
JOIN dbo.Clients c ON c.ClientId = s.ClientId
JOIN dbo.ClientOnboarding o ON o.ClientId = s.ClientId
WHERE s.LastEditedByRole = 'Client';
UPDATE dbo.OnboardingSectionStatus SET LastEditedAt = '2026-09-24T18:55:00' WHERE ClientId = @Anita AND LastEditedByRole = 'Client';
UPDATE dbo.OnboardingSectionStatus SET LastEditedByRole = NULL, LastEditedByUserId = NULL, LastEditedAt = NULL
WHERE ClientId = @Anita AND SectionCode IN ('Bank', 'Documents');

/* ---------- Verification history (what the client sees on their timeline) ---------- */
INSERT dbo.ClientVerificationHistory (ClientId, EventType, SectionCode, FromStatus, ToStatus, Remarks, ActorUserId, ActorRole, CreatedAt)
VALUES
 (@Priya,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @PriyaU, 'Client', '2025-02-20T09:10:00'),
 (@Priya,  'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @PriyaU, 'Client', '2025-02-20T09:40:00'),
 (@Priya,  'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Verifier, 'Admin', '2025-02-21T10:00:00'),
 (@Priya,  'StatusChanged', NULL, 'VerificationInProgress', 'Verified', N'All sections verified.', @Verifier, 'Admin', '2025-02-21T11:00:00'),
 (@Priya,  'StatusChanged', NULL, 'Verified', 'InvestmentReady', N'All sections verified; documents match.', @Admin, 'Admin', '2025-02-21T11:30:00'),
 (@Rahul,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @RahulU, 'Client', '2026-09-22T14:05:00'),
 (@Rahul,  'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @RahulU, 'Client', '2026-09-22T14:35:00'),
 (@Anita,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @AnitaU, 'Client', '2026-09-24T18:35:00'),
 (@Vikram, 'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @VikramU, 'Client', '2026-09-18T11:05:00'),
 (@Vikram, 'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @VikramU, 'Client', '2026-09-18T11:40:00'),
 (@Vikram, 'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Verifier, 'Admin', '2026-09-19T09:00:00'),
 (@Vikram, 'AssistedEdit', 'JointHolders', NULL, NULL, N'Kavita''s date of birth was entered as 1948; the client confirmed 1984 by phone.', @Admin, 'Admin', '2026-09-19T10:00:00'),
 (@Vikram, 'ClientConfirmed', 'JointHolders', NULL, NULL, NULL, @VikramU, 'Client', '2026-09-19T12:15:00'),
 (@Arjun,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @ArjunU, 'Client', '2026-09-15T06:35:00'),
 (@Arjun,  'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @ArjunU, 'Client', '2026-09-15T07:15:00'),
 (@Arjun,  'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Verifier, 'Admin', '2026-09-16T08:00:00'),
 (@Arjun,  'DocumentReviewed', 'Documents', NULL, 'Rejected', N'Passport copy: the passport copy is blurred. Please upload a clear scan of the photo page.', @Verifier, 'Admin', '2026-09-16T08:50:00'),
 (@Arjun,  'SectionReviewed', 'Nri', NULL, 'ChangesRequired', N'Please add the building or villa number to your overseas address.', @Verifier, 'Admin', '2026-09-16T08:45:00'),
 (@Arjun,  'StatusChanged', NULL, 'VerificationInProgress', 'ChangesRequested', N'2 corrections needed: NRI details and passport copy.', @Verifier, 'Admin', '2026-09-16T09:00:00'),
 (@Aarav,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @LakshmiU, 'Client', '2026-09-10T12:05:00'),
 (@Aarav,  'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @LakshmiU, 'Client', '2026-09-10T12:40:00'),
 (@Aarav,  'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Verifier, 'Admin', '2026-09-12T14:00:00'),
 (@Aarav,  'StatusChanged', NULL, 'VerificationInProgress', 'Verified', N'Minor and guardian documents verified.', @Verifier, 'Admin', '2026-09-12T15:00:00'),
 (@Farhan, 'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @FarhanU, 'Client', '2026-09-05T10:05:00'),
 (@Farhan, 'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @FarhanU, 'Client', '2026-09-05T10:40:00'),
 (@Farhan, 'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Admin, 'Admin', '2026-09-07T11:30:00'),
 (@Farhan, 'StatusChanged', NULL, 'VerificationInProgress', 'Rejected', N'The identity document belongs to a different person. Please register again with your own documents.', @Admin, 'Admin', '2026-09-07T12:00:00'),
 (@Rohan,  'StatusChanged', NULL, 'NotStarted', 'InProgress', NULL, @RohanU, 'Client', '2025-09-15T10:05:00'),
 (@Rohan,  'StatusChanged', NULL, 'InProgress', 'SubmittedForVerification', NULL, @RohanU, 'Client', '2025-09-15T10:40:00'),
 (@Rohan,  'StatusChanged', NULL, 'SubmittedForVerification', 'VerificationInProgress', NULL, @Verifier, 'Admin', '2025-09-16T11:00:00'),
 (@Rohan,  'StatusChanged', NULL, 'VerificationInProgress', 'Verified', NULL, @Verifier, 'Admin', '2025-09-16T12:00:00'),
 (@Rohan,  'StatusChanged', NULL, 'Verified', 'InvestmentReady', N'Joint account verified for both holders.', @Admin, 'Admin', '2025-09-16T12:30:00');

/* ---------- Admin assistance: operations corrected Kavita's date of birth, and Vikram confirmed it ---------- */
INSERT dbo.AdminAssistanceLog (BatchId, ClientId, AdminUserId, SectionCode, FieldName, OldValue, NewValue, Reason, RequiresClientConfirmation,
                               ClientResponse, ClientComment, ClientRespondedAt, CreatedAt)
VALUES ('6F1C2B8E-0D4A-4E52-9C11-3B7A5E9D2F10', @Vikram, @Admin, 'JointHolders', N'Second holder: date of birth', N'19-11-1948', N'19-11-1984',
        N'Kavita''s date of birth was entered as 1948; the client confirmed 1984 by phone.', 1, 'Confirmed', N'Yes, 1984 is correct.', '2026-09-19T12:15:00', '2026-09-19T10:00:00');

INSERT dbo.AdminActivityLog (AdminUserId, ClientId, Action, Details, CreatedAt)
VALUES (@Admin, @Anita, 'Note', N'Called the client on 25 Sep: she will share her bank details by email and asked us to fill them in.', '2026-09-25T11:00:00'),
       (@Verifier, @Arjun, 'Note', N'Everything else checks out. Waiting for a clear passport copy.', '2026-09-16T09:05:00');

/* ======================================================================
   Investments
   ====================================================================== */

-- 12 fictional schemes. StartNav, SimulatedReturnPercent and SimulatedVolatilityPercent drive the synthetic NAV series.
INSERT dbo.MutualFundSchemes (SchemeCode, SchemeName, FundHouse, Category, AssetClass, RiskLevel, ExpenseRatio, MinInvestment, MinSipAmount, ExitLoad, Description,
                              StartNav, SimulatedReturnPercent, SimulatedVolatilityPercent)
VALUES
 ('AIW-EQ-LC01', N'Bluechip Index Fund - Direct Growth',     N'Demo Mutual Fund', N'Large Cap',          'Equity', 'Very High',       0.20,  500, 500, N'Nil',                       N'Tracks a synthetic index of the 100 largest listed companies.', 180.0000, 12.00, 16.00),
 ('AIW-EQ-FC01', N'Flexi Cap Fund - Direct Growth',          N'Demo Mutual Fund', N'Flexi Cap',          'Equity', 'Very High',       0.65,  500, 500, N'1% if redeemed within 1 year', N'Invests across large, mid and small companies.',                60.0000, 13.50, 18.00),
 ('AIW-EQ-MC01', N'Midcap 150 Index Fund - Direct Growth',   N'Demo Mutual Fund', N'Mid Cap',            'Equity', 'Very High',       0.30,  500, 500, N'Nil',                       N'Tracks a synthetic index of 150 mid-sized companies.',          17.0000, 15.00, 22.00),
 ('AIW-EQ-SC01', N'Small Cap Fund - Direct Growth',          N'Demo Mutual Fund', N'Small Cap',          'Equity', 'Very High',       0.70, 1000, 1000, N'1% if redeemed within 1 year', N'Invests in smaller companies; the most volatile scheme here.', 95.0000, 17.00, 26.00),
 ('AIW-EQ-ELSS', N'Tax Saver (ELSS) Fund - Direct Growth',   N'Demo Mutual Fund', N'ELSS',               'Equity', 'Very High',       0.75,  500, 500, N'3-year lock-in',            N'Equity-linked savings scheme with a 3-year lock-in.',             80.0000, 13.00, 18.00),
 ('AIW-HY-BA01', N'Balanced Advantage Fund - Direct Growth', N'Demo Mutual Fund', N'Balanced Advantage', 'Hybrid', 'High',            0.55,  500, 500, N'Nil',                       N'Moves between equity and debt as markets change.',               33.0000, 10.00,  9.00),
 ('AIW-HY-AR01', N'Arbitrage Fund - Direct Growth',          N'Demo Mutual Fund', N'Arbitrage',          'Hybrid', 'Low',             0.35,  500, 500, N'0.25% within 30 days',      N'Low-risk hybrid that earns the cash-futures price gap.',         28.0000,  6.80,  0.80),
 ('AIW-DT-CB01', N'Corporate Bond Fund - Direct Growth',     N'Demo Mutual Fund', N'Corporate Bond',     'Debt',   'Moderate',        0.35,  500, 500, N'Nil',                       N'High-rated corporate bonds.',                                    28.0000,  7.50,  2.50),
 ('AIW-DT-GL01', N'Gilt Fund - Direct Growth',               N'Demo Mutual Fund', N'Gilt',               'Debt',   'Moderate',        0.45,  500, 500, N'Nil',                       N'Government securities; sensitive to interest rates.',            84.0000,  7.00,  4.50),
 ('AIW-DT-SD01', N'Short Duration Fund - Direct Growth',     N'Demo Mutual Fund', N'Short Duration',     'Debt',   'Low to Moderate', 0.40,  500, 500, N'Nil',                       N'Bonds maturing in 1 to 3 years.',                                24.0000,  7.20,  1.80),
 ('AIW-GD-FOF1', N'Gold ETF Fund of Fund - Direct Growth',   N'Demo Mutual Fund', N'Gold FoF',           'Gold',   'High',            0.15,  500, 500, N'Nil',                       N'Invests in a synthetic gold ETF.',                               22.0000,  9.00, 14.00),
 ('AIW-LQ-0001', N'Liquid Fund - Direct Growth',             N'Demo Mutual Fund', N'Liquid',             'Liquid', 'Low to Moderate', 0.15,  500, 500, N'Graded, up to 7 days',      N'Very short-term money market; for parking cash.',              3400.0000,  6.50,  0.30);

-- 15 fictional listed companies (every name ends in "(Demo)"). Stocks share this table with the funds: they are bought
-- by whole quantity instead of by amount, and their synthetic daily prices come from the same formula as the NAVs below.
INSERT dbo.MutualFundSchemes (SchemeCode, SchemeName, InstrumentType, FundHouse, Category, AssetClass, RiskLevel, ExpenseRatio, MinInvestment,
                              MinSipAmount, ExitLoad, Description, StartNav, SimulatedReturnPercent, SimulatedVolatilityPercent)
VALUES
 ('AIW-ST-IRON', N'Ironbridge Steel (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Metals', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Makes flat and long steel products.', 145.0000, 12.00, 30.00),
 ('AIW-ST-GRID', N'Brightgrid Energy (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Power', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Generates and distributes electricity.', 210.0000, 10.00, 20.00),
 ('AIW-ST-CODE', N'Codewave Technologies (Demo)', 'Stock', N'Synthetic exchange (demo)', N'IT Services', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Software services for overseas clients.', 1480.0000, 14.00, 24.00),
 ('AIW-ST-HRBR', N'Harbour Bank (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Banking', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Private-sector retail and business bank.', 890.0000, 13.00, 22.00),
 ('AIW-ST-FRSH', N'Dailyfresh Consumer (Demo)', 'Stock', N'Synthetic exchange (demo)', N'FMCG', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Packaged foods and household products.', 2350.0000, 11.00, 16.00),
 ('AIW-ST-CURE', N'Curewell Pharma (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Pharma', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Generic medicines for India and export.', 640.0000, 12.00, 21.00),
 ('AIW-ST-ROAD', N'Roadstar Motors (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Automobiles', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Cars and two-wheelers.', 1120.0000, 15.00, 27.00),
 ('AIW-ST-STON', N'Stonebase Cement (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Cement', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Cement plants across western India.', 480.0000, 11.00, 25.00),
 ('AIW-ST-SKYL', N'Skylink Telecom (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Telecom', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Mobile and broadband services.', 95.0000, 9.00, 32.00),
 ('AIW-ST-PURE', N'Purechem Industries (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Chemicals', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Specialty chemicals for industry.', 760.0000, 16.00, 29.00),
 ('AIW-ST-SUNF', N'Sunfield Renewables (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Renewables', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Solar and wind power projects.', 58.0000, 20.00, 38.00),
 ('AIW-ST-CART', N'Cartwheel Retail (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Retail', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Supermarkets and online grocery.', 330.0000, 14.00, 26.00),
 ('AIW-ST-BILD', N'Buildright Infra (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Infrastructure', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Roads, bridges and metro projects.', 172.0000, 13.00, 30.00),
 ('AIW-ST-SAFE', N'Safeguard Insurance (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Insurance', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Life and health insurance.', 540.0000, 12.00, 20.00),
 ('AIW-ST-SWFT', N'Swiftmove Logistics (Demo)', 'Stock', N'Synthetic exchange (demo)', N'Logistics', 'Equity', 'Very High', 0.00, 1, 0, N'None', N'Warehousing and freight.', 265.0000, 15.00, 28.00);

/*
   Synthetic NAV history, business days (Mon-Fri) from 2 Jan 2023 to today.
   The daily log return is  (mu - sigma^2/2)/252 + sigma/sqrt(252) * z,  where z is a standard normal number made
   from a SHA-256 hash of the scheme code and date (Box-Muller). The NAV on a date is
       StartNav * EXP(sum of the daily returns up to that date),
   so the same date always has the same NAV on every PC. Models/NavGenerator.cs uses the same formula to add new days.
*/
DECLARE @NavStart DATE = '2023-01-02', @Today DATE = CAST(SYSDATETIME() AS DATE);

WITH Tally AS (
    SELECT TOP (DATEDIFF(DAY, @NavStart, @Today) + 1) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS N
    FROM sys.all_columns a CROSS JOIN sys.all_columns b
),
Days AS (
    SELECT DATEADD(DAY, N, @NavStart) AS D FROM Tally
    WHERE (DATEDIFF(DAY, '19000101', DATEADD(DAY, N, @NavStart)) % 7) < 5    -- 1 Jan 1900 was a Monday
),
Noise AS (
    SELECT s.SchemeId, s.StartNav, d.D,
           s.SimulatedReturnPercent / 100.0 AS Mu, s.SimulatedVolatilityPercent / 100.0 AS Sigma,
           (ABS(CAST(HASHBYTES('SHA2_256', CONCAT(s.SchemeCode, ':', CONVERT(CHAR(8), d.D, 112), ':a')) AS BIGINT) % 1000000007) + 1) / 1000000008.0 AS U1,
           (ABS(CAST(HASHBYTES('SHA2_256', CONCAT(s.SchemeCode, ':', CONVERT(CHAR(8), d.D, 112), ':b')) AS BIGINT) % 1000000007) + 1) / 1000000008.0 AS U2
    FROM dbo.MutualFundSchemes s CROSS JOIN Days d
),
Returns AS (
    SELECT SchemeId, StartNav, D,
           (Mu - Sigma * Sigma / 2) / 252.0 + Sigma / SQRT(252.0) * SQRT(-2.0 * LOG(U1)) * COS(2.0 * PI() * U2) AS R
    FROM Noise
)
INSERT dbo.NAVHistory (SchemeId, NavDate, Nav)
SELECT SchemeId, D, ROUND(StartNav * EXP(SUM(R) OVER (PARTITION BY SchemeId ORDER BY D ROWS UNBOUNDED PRECEDING)), 4)
FROM Returns;

/* ---------- SIP plans ---------- */
DECLARE @Scheme TABLE (Code VARCHAR(20) PRIMARY KEY, SchemeId INT);
INSERT @Scheme SELECT SchemeCode, SchemeId FROM dbo.MutualFundSchemes;

INSERT dbo.SIPPlans (ClientId, SchemeId, MonthlyAmount, DayOfMonth, StartDate, NextInstalmentDate, Status, CreatedAt, UpdatedAt)
VALUES
 (@Priya, (SELECT SchemeId FROM @Scheme WHERE Code = 'AIW-EQ-FC01'), 10000, 5,  '2025-03-05', '2026-10-05', 'Active', '2025-03-01T10:00:00', '2025-03-01T10:00:00'),
 (@Priya, (SELECT SchemeId FROM @Scheme WHERE Code = 'AIW-DT-CB01'),  5000, 10, '2025-06-10', '2026-10-10', 'Active', '2025-06-01T10:00:00', '2025-06-01T10:00:00'),
 (@Rohan, (SELECT SchemeId FROM @Scheme WHERE Code = 'AIW-EQ-LC01'), 15000, 1,  '2025-10-01', '2026-10-01', 'Active', '2025-09-20T10:00:00', '2025-09-20T10:00:00');

/* ---------- The ledger: purchases, SIP instalments and one redemption, applied in date order ---------- */
DECLARE @Plan TABLE (Id INT IDENTITY PRIMARY KEY, ClientId INT, SchemeId INT, TxnType VARCHAR(12), Amount DECIMAL(18,2), TxnDate DATETIME2(0), SipPlanId INT NULL);

INSERT @Plan (ClientId, SchemeId, TxnType, Amount, TxnDate, SipPlanId)
SELECT v.ClientId, s.SchemeId, v.TxnType, v.Amount, v.TxnDate, NULL
FROM (VALUES
    (@Priya, 'AIW-EQ-LC01', 'Purchase',    85000.00, CAST('2025-03-03T10:00:00' AS DATETIME2(0))),
    (@Priya, 'AIW-DT-CB01', 'Purchase',   100000.00, '2025-03-03T10:05:00'),
    (@Priya, 'AIW-GD-FOF1', 'Purchase',    28000.00, '2025-08-12T11:00:00'),
    (@Priya, 'AIW-LQ-0001', 'Purchase',    60000.00, '2026-01-15T16:00:00'),
    (@Priya, 'AIW-LQ-0001', 'Redemption',  20000.00, '2026-07-01T12:00:00'),
    (@Rohan, 'AIW-HY-BA01', 'Purchase',   200000.00, '2025-10-03T10:00:00'),
    (@Rohan, 'AIW-DT-GL01', 'Purchase',   100000.00, '2026-02-02T10:00:00')
) AS v(ClientId, Code, TxnType, Amount, TxnDate)
JOIN @Scheme s ON s.Code = v.Code;

-- One SIP instalment a month from each plan's start to 25 Sep 2026.
WITH Instalments AS (
    SELECT p.SipPlanId, p.ClientId, p.SchemeId, p.MonthlyAmount, p.StartDate AS D FROM dbo.SIPPlans p
    UNION ALL
    SELECT i.SipPlanId, i.ClientId, i.SchemeId, i.MonthlyAmount, DATEADD(MONTH, 1, i.D) FROM Instalments i WHERE DATEADD(MONTH, 1, i.D) <= '2026-09-25'
)
INSERT @Plan (ClientId, SchemeId, TxnType, Amount, TxnDate, SipPlanId)
SELECT ClientId, SchemeId, 'SIP', MonthlyAmount, DATEADD(HOUR, 9, CAST(D AS DATETIME2(0))), SipPlanId FROM Instalments
OPTION (MAXRECURSION 100);

DECLARE @Id INT, @C INT, @S INT, @T VARCHAR(12), @Amt DECIMAL(18,2), @When DATETIME2(0), @Sip INT,
        @Nav DECIMAL(18,4), @NavDate DATE, @Units DECIMAL(18,4), @Held DECIMAL(18,4), @Cost DECIMAL(18,2), @Invested DECIMAL(18,2);
DECLARE txn CURSOR LOCAL FAST_FORWARD FOR SELECT Id, ClientId, SchemeId, TxnType, Amount, TxnDate, SipPlanId FROM @Plan ORDER BY TxnDate, Id;
OPEN txn;
FETCH NEXT FROM txn INTO @Id, @C, @S, @T, @Amt, @When, @Sip;
WHILE @@FETCH_STATUS = 0
BEGIN
    -- The NAV used is the latest one on or before the transaction date (weekends use Friday's NAV).
    SELECT TOP (1) @Nav = Nav, @NavDate = NavDate FROM dbo.NAVHistory WHERE SchemeId = @S AND NavDate <= CAST(@When AS DATE) ORDER BY NavDate DESC;
    SET @Units = ROUND(@Amt / @Nav, 4);

    IF @T IN ('Purchase', 'SIP')
    BEGIN
        IF EXISTS (SELECT 1 FROM dbo.PortfolioHoldings WHERE ClientId = @C AND SchemeId = @S)
            UPDATE dbo.PortfolioHoldings SET Units = Units + @Units, InvestedAmount = InvestedAmount + @Amt, UpdatedAt = @When WHERE ClientId = @C AND SchemeId = @S;
        ELSE
            INSERT dbo.PortfolioHoldings (ClientId, SchemeId, Units, InvestedAmount, UpdatedAt) VALUES (@C, @S, @Units, @Amt, @When);
        INSERT dbo.Transactions (ClientId, SchemeId, TransactionType, Amount, Units, Nav, NavDate, SipPlanId, TransactionDate)
        VALUES (@C, @S, @T, @Amt, @Units, @Nav, @NavDate, @Sip, @When);
    END
    ELSE
    BEGIN
        -- Average cost: the units sold carry their share of what was paid for the holding.
        SELECT @Held = Units, @Invested = InvestedAmount FROM dbo.PortfolioHoldings WHERE ClientId = @C AND SchemeId = @S;
        SET @Cost = ROUND(@Invested * @Units / @Held, 2);
        UPDATE dbo.PortfolioHoldings SET Units = Units - @Units, InvestedAmount = InvestedAmount - @Cost, UpdatedAt = @When WHERE ClientId = @C AND SchemeId = @S;
        INSERT dbo.Transactions (ClientId, SchemeId, TransactionType, Amount, Units, Nav, NavDate, CostOfUnitsSold, RealizedGain, TransactionDate)
        VALUES (@C, @S, 'Redemption', @Amt, @Units, @Nav, @NavDate, @Cost, @Amt - @Cost, @When);
    END
    FETCH NEXT FROM txn INTO @Id, @C, @S, @T, @Amt, @When, @Sip;
END
CLOSE txn;
DEALLOCATE txn;

/* ---------- Goals for the planner ---------- */
INSERT dbo.Goals (ClientId, Name, TargetAmountToday, TargetYear, InflationPercent, MonthlySip, StepUpPercent, EarmarkPercent, CreatedAt)
VALUES
 (@Priya, N'Retire at 55',                   15000000.00, 2044, 6.00, 40000.00, 10.00, 70.00, '2025-03-01T10:00:00'),
 (@Priya, N'Daughter''s engineering degree',  2500000.00, 2038, 8.00, 20000.00, 10.00, 30.00, '2025-03-01T10:05:00'),
 (@Rohan, N'Home down payment',               3000000.00, 2031, 6.00, 30000.00,  5.00, 100.00, '2025-09-20T10:00:00');

COMMIT TRANSACTION;

SELECT (SELECT COUNT(*) FROM dbo.Users) AS Users, (SELECT COUNT(*) FROM dbo.Clients) AS Clients,
       (SELECT COUNT(*) FROM dbo.NAVHistory) AS NavRows, (SELECT COUNT(*) FROM dbo.Transactions) AS Transactions;
GO
