/*
    04_StoredProcedures.sql
    Stored procedures for the read-heavy queries: admin search, dashboard counts, portfolio and reports.
    Writes that must succeed or fail together (registration, buy/redeem, reviews, admin assistance) are done
    in C# with ADO.NET SqlTransaction, so the whole rule is visible in one place in the code.
    CREATE OR ALTER makes this script safe to re-run.
*/
USE AIWealthSimulatorDB;
GO

/*
    Admin client search: filters, sorting and paging all run on the server, so only one page of rows is sent back.
    @SortColumn is chosen from a fixed list (never concatenated into SQL): name, ucc, type, registered, status.
*/
CREATE OR ALTER PROCEDURE dbo.usp_SearchClients
    @SearchText      NVARCHAR(100) = NULL,
    @ClientType      VARCHAR(12)   = NULL,
    @Status          VARCHAR(30)   = NULL,
    @SortColumn      VARCHAR(20)   = 'registered',
    @SortDescending  BIT           = 1,
    @PageNumber      INT           = 1,
    @PageSize        INT           = 20,
    @TotalCount      INT           OUTPUT,
    @CreatedFrom     DATETIME2(0)  = NULL,   -- registered on or after (UTC)
    @CreatedBefore   DATETIME2(0)  = NULL    -- registered before (UTC)
AS
BEGIN
    SET NOCOUNT ON;

    SET @SearchText = NULLIF(LTRIM(RTRIM(@SearchText)), N'');
    IF @PageNumber < 1 SET @PageNumber = 1;
    IF @PageSize NOT BETWEEN 1 AND 100 SET @PageSize = 20;
    IF @SortColumn NOT IN ('name', 'ucc', 'type', 'registered', 'status') SET @SortColumn = 'registered';

    DECLARE @Like NVARCHAR(110) = N'%' + @SearchText + N'%';

    SELECT c.ClientId
    INTO #Matches
    FROM dbo.Clients c
    JOIN dbo.Users u            ON u.UserId = c.UserId
    JOIN dbo.ClientOnboarding o ON o.ClientId = c.ClientId
    WHERE (@SearchText IS NULL
           OR u.FullName LIKE @Like
           OR u.Email    LIKE @Like
           OR u.Mobile   LIKE @Like
           OR c.DemoUcc  LIKE @Like
           OR EXISTS (SELECT 1 FROM dbo.ClientHolders h
                      WHERE h.ClientId = c.ClientId AND (h.PanDemo = UPPER(@SearchText) OR h.FullName LIKE @Like)))
      AND (@ClientType IS NULL OR c.ClientType = @ClientType)
      AND (@Status IS NULL OR o.Status = @Status
           -- 'AwaitingReview' is a filter, not a status: submitted or in review, as the dashboard counts them
           OR (@Status = 'AwaitingReview' AND o.Status IN ('SubmittedForVerification', 'VerificationInProgress')))
      AND (@CreatedFrom IS NULL OR c.CreatedAt >= @CreatedFrom)
      AND (@CreatedBefore IS NULL OR c.CreatedAt < @CreatedBefore);

    SET @TotalCount = @@ROWCOUNT;

    SELECT c.ClientId, c.DemoUcc, u.FullName, u.Email, u.Mobile, c.ClientType, c.CreatedAt, o.Status, o.CurrentStep, o.SubmittedAt,
           (SELECT TOP (1) h.PanDemo FROM dbo.ClientHolders h WHERE h.ClientId = c.ClientId AND h.HolderRole = 'Primary') AS PrimaryPan,
           r.SectionsVerified, r.SectionsApplicable, r.SectionsNeedingChanges,
           CAST(CASE WHEN o.Status = 'InvestmentReady' THEN 1 ELSE 0 END AS BIT) AS IsInvestmentReady
    FROM #Matches m
    JOIN dbo.Clients c          ON c.ClientId = m.ClientId
    JOIN dbo.Users u            ON u.UserId = c.UserId
    JOIN dbo.ClientOnboarding o ON o.ClientId = c.ClientId
    CROSS APPLY (SELECT SUM(CASE WHEN s.ReviewStatus = 'Verified' THEN 1 ELSE 0 END) AS SectionsVerified,
                        SUM(CASE WHEN s.ReviewStatus <> 'NotApplicable' THEN 1 ELSE 0 END) AS SectionsApplicable,
                        SUM(CASE WHEN s.ReviewStatus = 'ChangesRequired' THEN 1 ELSE 0 END) AS SectionsNeedingChanges
                 FROM dbo.OnboardingSectionStatus s WHERE s.ClientId = c.ClientId) AS r
    ORDER BY
        CASE WHEN @SortDescending = 0 AND @SortColumn = 'name'   THEN u.FullName   END ASC,
        CASE WHEN @SortDescending = 1 AND @SortColumn = 'name'   THEN u.FullName   END DESC,
        CASE WHEN @SortDescending = 0 AND @SortColumn = 'ucc'    THEN c.DemoUcc    END ASC,
        CASE WHEN @SortDescending = 1 AND @SortColumn = 'ucc'    THEN c.DemoUcc    END DESC,
        CASE WHEN @SortDescending = 0 AND @SortColumn = 'type'   THEN c.ClientType END ASC,
        CASE WHEN @SortDescending = 1 AND @SortColumn = 'type'   THEN c.ClientType END DESC,
        CASE WHEN @SortDescending = 0 AND @SortColumn = 'status' THEN o.Status     END ASC,
        CASE WHEN @SortDescending = 1 AND @SortColumn = 'status' THEN o.Status     END DESC,
        CASE WHEN @SortDescending = 0 AND @SortColumn = 'registered' THEN c.CreatedAt END ASC,
        CASE WHEN @SortDescending = 1 AND @SortColumn = 'registered' THEN c.CreatedAt END DESC,
        c.ClientId DESC
    OFFSET (@PageNumber - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

/* The six summary cards on the admin dashboard, in one round trip. */
CREATE OR ALTER PROCEDURE dbo.usp_GetAdminDashboardCounts
AS
BEGIN
    SET NOCOUNT ON;

    SELECT COUNT(*)                                                                                      AS TotalClients,
           SUM(CASE WHEN o.Status IN ('SubmittedForVerification', 'VerificationInProgress') THEN 1 ELSE 0 END) AS AwaitingVerification,
           SUM(CASE WHEN o.Status IN ('NotStarted', 'InProgress') THEN 1 ELSE 0 END)                     AS IncompleteOnboarding,
           SUM(CASE WHEN o.Status = 'ChangesRequested' THEN 1 ELSE 0 END)                                AS ChangesRequested,
           SUM(CASE WHEN o.Status = 'Verified' THEN 1 ELSE 0 END)                                        AS Verified,
           SUM(CASE WHEN o.Status = 'InvestmentReady' THEN 1 ELSE 0 END)                                 AS InvestmentReady,
           SUM(CASE WHEN o.Status = 'Rejected' THEN 1 ELSE 0 END)                                        AS Rejected
    FROM dbo.ClientOnboarding o;
END
GO

/* A client's holdings valued at the latest synthetic NAV. */
CREATE OR ALTER PROCEDURE dbo.usp_GetClientPortfolio
    @ClientId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT h.ClientId, h.SchemeId, h.Units, h.InvestedAmount, h.UpdatedAt,
           s.SchemeName, s.InstrumentType, s.Category, s.AssetClass, s.RiskLevel, l.Nav, l.NavDate,
           ISNULL((SELECT SUM(t.RealizedGain) FROM dbo.Transactions t
                   WHERE t.ClientId = h.ClientId AND t.SchemeId = h.SchemeId AND t.TransactionType = 'Redemption'), 0) AS RealizedGain
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFundSchemes s ON s.SchemeId = h.SchemeId
    JOIN dbo.vw_LatestNav l      ON l.SchemeId = h.SchemeId
    WHERE h.ClientId = @ClientId AND h.Units > 0
    ORDER BY h.Units * l.Nav DESC;
END
GO

/* Assets under management by asset class, across every client who holds units (whatever their current status). */
CREATE OR ALTER PROCEDURE dbo.usp_Report_AumByAssetClass
AS
BEGIN
    SET NOCOUNT ON;

    SELECT s.AssetClass,
           SUM(h.Units * l.Nav)       AS Aum,
           SUM(h.InvestedAmount)      AS Invested,
           COUNT(DISTINCT h.ClientId) AS Investors
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFundSchemes s ON s.SchemeId = h.SchemeId
    JOIN dbo.vw_LatestNav l      ON l.SchemeId = h.SchemeId
    WHERE h.Units > 0
    GROUP BY s.AssetClass
    ORDER BY Aum DESC;
END
GO

/* How far clients have got: each stage counts everyone who reached it. */
CREATE OR ALTER PROCEDURE dbo.usp_Report_OnboardingFunnel
AS
BEGIN
    SET NOCOUNT ON;

    SELECT StageOrder, Stage, Clients
    FROM (
        SELECT 1 AS StageOrder, N'Registered' AS Stage, COUNT(*) AS Clients FROM dbo.ClientOnboarding
        UNION ALL SELECT 2, N'Started onboarding',      COUNT(*) FROM dbo.ClientOnboarding WHERE StartedAt IS NOT NULL
        UNION ALL SELECT 3, N'Submitted',               COUNT(*) FROM dbo.ClientOnboarding WHERE SubmittedAt IS NOT NULL
        UNION ALL SELECT 4, N'Verified',                COUNT(*) FROM dbo.ClientOnboarding WHERE VerifiedAt IS NOT NULL
        UNION ALL SELECT 5, N'Investment ready',        COUNT(*) FROM dbo.ClientOnboarding WHERE Status = 'InvestmentReady'
    ) AS Funnel
    ORDER BY StageOrder;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Report_ClientsByTypeAndStatus
AS
BEGIN
    SET NOCOUNT ON;

    SELECT ISNULL(c.ClientType, 'NotChosen') AS ClientType, o.Status, COUNT(*) AS Clients
    FROM dbo.Clients c
    JOIN dbo.ClientOnboarding o ON o.ClientId = c.ClientId
    GROUP BY c.ClientType, o.Status
    ORDER BY ClientType, o.Status;
END
GO

CREATE OR ALTER PROCEDURE dbo.usp_Report_TopSchemes
    @Top INT = 5
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@Top) s.SchemeId, s.SchemeName, s.Category, s.AssetClass,
           SUM(h.Units * l.Nav)       AS Aum,
           COUNT(DISTINCT h.ClientId) AS Investors
    FROM dbo.PortfolioHoldings h
    JOIN dbo.MutualFundSchemes s ON s.SchemeId = h.SchemeId
    JOIN dbo.vw_LatestNav l      ON l.SchemeId = h.SchemeId
    WHERE h.Units > 0
    GROUP BY s.SchemeId, s.SchemeName, s.Category, s.AssetClass
    ORDER BY Aum DESC;
END
GO
