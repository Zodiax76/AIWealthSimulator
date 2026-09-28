/*
    05_SampleQueries.sql
    Optional: queries to explore the demo data in SSMS (for example during a viva). Read-only.
    Highlight one query and press F5 to run just that one.
*/
USE AIWealthSimulatorDB;
GO

-- 1. Every client with their type and onboarding status.
SELECT c.DemoUcc, u.FullName, u.Email, c.ClientType, o.Status, o.CurrentStep, c.CreatedAt
FROM dbo.Clients c
JOIN dbo.Users u            ON u.UserId = c.UserId
JOIN dbo.ClientOnboarding o ON o.ClientId = c.ClientId
ORDER BY c.ClientId;

-- 2. The people on each account (primary holder, joint holders, guardian).
SELECT c.DemoUcc, h.HolderRole, h.FullName, h.DateOfBirth, h.PanDemo, h.RelationshipToPrimary, h.EnteredByRole
FROM dbo.ClientHolders h
JOIN dbo.Clients c ON c.ClientId = h.ClientId
ORDER BY c.ClientId, CASE h.HolderRole WHEN 'Primary' THEN 1 WHEN 'Second' THEN 2 WHEN 'Third' THEN 3 ELSE 4 END;

-- 3. The section-by-section review of one client (Arjun, who has corrections to make).
SELECT s.SectionCode, s.ReviewStatus, s.ReviewRemarks, r.FullName AS ReviewedBy, s.ReviewedAt, s.LastEditedByRole
FROM dbo.OnboardingSectionStatus s
JOIN dbo.Clients c    ON c.ClientId = s.ClientId
LEFT JOIN dbo.Users r ON r.UserId = s.ReviewedByUserId
WHERE c.DemoUcc = 'AIW100005';

-- 4. Everything an admin changed on a client's behalf, with old and new values.
SELECT c.DemoUcc, a.FullName AS AdminName, l.SectionCode, l.FieldName, l.OldValue, l.NewValue, l.Reason,
       l.RequiresClientConfirmation, l.ClientResponse, l.CreatedAt
FROM dbo.AdminAssistanceLog l
JOIN dbo.Clients c ON c.ClientId = l.ClientId
JOIN dbo.Users a   ON a.UserId = l.AdminUserId
ORDER BY l.CreatedAt DESC;

-- 5. A client's timeline: every status change and review.
SELECT h.CreatedAt, h.EventType, h.SectionCode, h.FromStatus, h.ToStatus, h.Remarks, u.FullName AS Actor, h.ActorRole
FROM dbo.ClientVerificationHistory h
JOIN dbo.Users u ON u.UserId = h.ActorUserId
WHERE h.ClientId = (SELECT ClientId FROM dbo.Clients WHERE DemoUcc = 'AIW100001')
ORDER BY h.CreatedAt;

-- 6. Priya's portfolio at the latest synthetic NAV, with unrealised and realised gains.
EXEC dbo.usp_GetClientPortfolio @ClientId = 1;

-- 7. Priya's ledger, newest first.
SELECT t.TransactionDate, s.SchemeName, t.TransactionType, t.Amount, t.Units, t.Nav, t.NavDate, t.RealizedGain
FROM dbo.Transactions t
JOIN dbo.MutualFundSchemes s ON s.SchemeId = t.SchemeId
WHERE t.ClientId = 1
ORDER BY t.TransactionDate DESC;

-- 8. The NAV history of one scheme over the last 30 days.
SELECT n.NavDate, n.Nav
FROM dbo.NAVHistory n
JOIN dbo.MutualFundSchemes s ON s.SchemeId = n.SchemeId
WHERE s.SchemeCode = 'AIW-EQ-FC01' AND n.NavDate >= DATEADD(DAY, -30, CAST(SYSDATETIME() AS DATE))
ORDER BY n.NavDate;

-- 9. The admin search the app runs, for example every Joint account.
DECLARE @Total INT;
EXEC dbo.usp_SearchClients @SearchText = NULL, @ClientType = 'Joint', @Status = NULL, @SortColumn = 'name', @SortDescending = 0,
                           @PageNumber = 1, @PageSize = 20, @TotalCount = @Total OUTPUT;
SELECT @Total AS TotalMatches;

-- 10. Dashboard cards and reports.
EXEC dbo.usp_GetAdminDashboardCounts;
EXEC dbo.usp_Report_OnboardingFunnel;
EXEC dbo.usp_Report_AumByAssetClass;
