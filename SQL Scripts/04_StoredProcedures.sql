/*
    04_StoredProcedures.sql
    Procedures for the multi-step writes (registration, transactions) and the read-heavy
    queries (client search, portfolio, reports). Uses CREATE OR ALTER, so it is safe to re-run.
*/
USE AIWealthSimulator;
GO

/* Creates the login, the client record and an onboarding row in one transaction. */
CREATE OR ALTER PROCEDURE dbo.usp_RegisterClient
    @Email        NVARCHAR(256),
    @PasswordHash NVARCHAR(512),
    @FullName     NVARCHAR(150),
    @Mobile       NVARCHAR(15)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF EXISTS (SELECT 1 FROM dbo.Users WHERE Email = @Email)
        THROW 50001, 'An account with this email already exists.', 1;

    BEGIN TRANSACTION;

    INSERT dbo.Users (Email, PasswordHash, FullName, Mobile, Role)
    VALUES (@Email, @PasswordHash, @FullName, @Mobile, N'Client');
    DECLARE @UserId INT = SCOPE_IDENTITY();

    INSERT dbo.Clients (UserId, ClientCode) VALUES (@UserId, CONCAT(N'TMP', @UserId));
    DECLARE @ClientId INT = SCOPE_IDENTITY();

    UPDATE dbo.Clients
    SET ClientCode = CONCAT(N'AIW', RIGHT(CONCAT(N'000000', @ClientId), 6))
    WHERE ClientId = @ClientId;

    INSERT dbo.Onboarding (ClientId) VALUES (@ClientId);

    COMMIT TRANSACTION;

    SELECT @UserId AS UserId, @ClientId AS ClientId;
END
GO

/* Admin search with filters and paging. TotalCount repeats on every row. */
CREATE OR ALTER PROCEDURE dbo.usp_SearchClients
    @SearchText        NVARCHAR(100) = NULL,
    @KycStatus         NVARCHAR(20)  = NULL,
    @OnboardingStatus  NVARCHAR(20)  = NULL,
    @PageNumber        INT = 1,
    @PageSize          INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), N'');
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 100 SET @PageSize = 20;

    WITH ClientRows AS
    (
        SELECT
            c.ClientId, c.ClientCode, u.FullName, u.Email, u.Mobile, c.RiskProfile,
            ISNULL(k.KycStatus, N'Pending') AS KycStatus, k.PAN,
            o.Status AS OnboardingStatus, o.CurrentStep, c.CreatedAt,
            ISNULL((SELECT SUM(h.Units * f.Nav)
                    FROM dbo.PortfolioHoldings h
                    JOIN dbo.MutualFunds f ON f.FundId = h.FundId
                    WHERE h.ClientId = c.ClientId), 0) AS CurrentValue
        FROM dbo.Clients c
        JOIN dbo.Users u            ON u.UserId = c.UserId
        LEFT JOIN dbo.ClientKYC k   ON k.ClientId = c.ClientId
        LEFT JOIN dbo.Onboarding o  ON o.ClientId = c.ClientId
        WHERE (@SearchText IS NULL
               OR u.FullName   LIKE N'%' + @SearchText + N'%'
               OR u.Email      LIKE N'%' + @SearchText + N'%'
               OR c.ClientCode LIKE N'%' + @SearchText + N'%'
               OR u.Mobile     LIKE N'%' + @SearchText + N'%'
               OR k.PAN = UPPER(@SearchText))
          AND (@KycStatus IS NULL OR ISNULL(k.KycStatus, N'Pending') = @KycStatus)
          AND (@OnboardingStatus IS NULL OR o.Status = @OnboardingStatus)
    )
    SELECT *, COUNT(*) OVER () AS TotalCount
    FROM ClientRows
    ORDER BY CreatedAt DESC, ClientId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

/* Holdings valued at the latest NAV. */
CREATE OR ALTER PROCEDURE dbo.usp_GetClientPortfolio
    @ClientId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT h.HoldingId, h.ClientId, h.FundId, h.Units, h.InvestedAmount, h.UpdatedAt,
           f.SchemeName, f.Category, f.AssetClass, f.RiskLevel, f.Nav, f.NavDate
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFunds f ON f.FundId = h.FundId
    WHERE h.ClientId = @ClientId AND h.Units > 0
    ORDER BY h.Units * f.Nav DESC;
END
GO

/* Buys or redeems by amount at the current NAV and keeps holdings in step with the ledger. */
CREATE OR ALTER PROCEDURE dbo.usp_RecordTransaction
    @ClientId         INT,
    @FundId           INT,
    @TransactionType  NVARCHAR(20),
    @Amount           DECIMAL(18,2)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF @Amount IS NULL OR @Amount <= 0
        THROW 50010, 'Amount must be greater than zero.', 1;

    DECLARE @Nav DECIMAL(18,4) = (SELECT Nav FROM dbo.MutualFunds WHERE FundId = @FundId AND IsActive = 1);
    IF @Nav IS NULL
        THROW 50011, 'Fund not found or no longer open for investment.', 1;

    DECLARE @Units DECIMAL(18,4) = ROUND(@Amount / @Nav, 4);

    BEGIN TRANSACTION;

    IF @TransactionType IN (N'Purchase', N'SIP')
    BEGIN
        MERGE dbo.PortfolioHoldings WITH (HOLDLOCK) AS t
        USING (SELECT @ClientId AS ClientId, @FundId AS FundId) AS s
            ON t.ClientId = s.ClientId AND t.FundId = s.FundId
        WHEN MATCHED THEN
            UPDATE SET Units = t.Units + @Units, InvestedAmount = t.InvestedAmount + @Amount, UpdatedAt = SYSUTCDATETIME()
        WHEN NOT MATCHED THEN
            INSERT (ClientId, FundId, Units, InvestedAmount) VALUES (@ClientId, @FundId, @Units, @Amount);
    END
    ELSE IF @TransactionType = N'Redemption'
    BEGIN
        DECLARE @Held DECIMAL(18,4);
        SELECT @Held = Units
        FROM dbo.PortfolioHoldings WITH (UPDLOCK, HOLDLOCK)
        WHERE ClientId = @ClientId AND FundId = @FundId;

        -- The app shows value held rounded to the paisa, so "redeem all" can land a hair above or
        -- below the units held. Within one paisa's worth of units, redeem exactly what is held
        -- rather than failing or leaving unsellable dust.
        IF @Held IS NOT NULL AND ABS(@Held - @Units) <= 0.01 / @Nav + 0.0001
            SET @Units = @Held;

        IF @Held IS NULL OR @Units > @Held
            THROW 50012, 'Redemption amount is more than the value of units held.', 1;

        -- Invested amount falls in proportion to units sold (average-cost method).
        UPDATE dbo.PortfolioHoldings
        SET InvestedAmount = ROUND(InvestedAmount * (1 - @Units / @Held), 2),
            Units = Units - @Units,
            UpdatedAt = SYSUTCDATETIME()
        WHERE ClientId = @ClientId AND FundId = @FundId;
    END
    ELSE
        THROW 50013, 'Unknown transaction type.', 1;

    INSERT dbo.Transactions (ClientId, FundId, TransactionType, Amount, Units, Nav)
    VALUES (@ClientId, @FundId, @TransactionType, @Amount, @Units, @Nav);
    DECLARE @TransactionId BIGINT = SCOPE_IDENTITY();

    COMMIT TRANSACTION;

    SELECT @TransactionId AS TransactionId;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Report_AumByAssetClass
AS
BEGIN
    SET NOCOUNT ON;

    SELECT f.AssetClass,
           SUM(h.Units * f.Nav)       AS Aum,
           SUM(h.InvestedAmount)      AS Invested,
           COUNT(DISTINCT h.ClientId) AS Investors
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFunds f ON f.FundId = h.FundId
    WHERE h.Units > 0
    GROUP BY f.AssetClass
    ORDER BY Aum DESC;
END
GO

/* How far registered clients have got through onboarding, in step order. */
CREATE OR ALTER PROCEDURE dbo.usp_Report_OnboardingFunnel
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Stage, Clients, StageOrder
    FROM (
        SELECT 1 AS StageOrder, N'Registered' AS Stage, COUNT(*) AS Clients FROM dbo.Clients
        UNION ALL SELECT 2, N'Personal details', COUNT(*) FROM dbo.ClientPersonalDetails
        UNION ALL SELECT 3, N'KYC submitted', COUNT(*) FROM dbo.ClientKYC
        UNION ALL SELECT 4, N'Bank linked', COUNT(DISTINCT ClientId) FROM dbo.BankDetails
        UNION ALL SELECT 5, N'Risk profiled', COUNT(*) FROM dbo.Clients WHERE RiskProfile IS NOT NULL
        UNION ALL SELECT 6, N'Submitted for review', COUNT(*) FROM dbo.Onboarding WHERE Status IN (N'Submitted', N'Approved')
        UNION ALL SELECT 7, N'Approved', COUNT(*) FROM dbo.Onboarding WHERE Status = N'Approved'
    ) AS Funnel
    ORDER BY StageOrder;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Report_TopFunds
    @Top INT = 5
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@Top)
           f.FundId, f.SchemeName, f.Category, f.AssetClass,
           SUM(h.Units * f.Nav)       AS Aum,
           COUNT(DISTINCT h.ClientId) AS Investors
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFunds f ON f.FundId = h.FundId
    WHERE h.Units > 0
    GROUP BY f.FundId, f.SchemeName, f.Category, f.AssetClass
    ORDER BY Aum DESC;
END
GO
