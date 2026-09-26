using AIWealthSimulator.Models;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

public interface IOnboardingRepository
{
    Task<Onboarding?> GetAsync(int clientId);
    Task<ClientPersonalDetails?> GetPersonalDetailsAsync(int clientId);
    Task<ClientKYC?> GetKycAsync(int clientId);
    Task<BankDetails?> GetPrimaryBankAsync(int clientId);
    Task<List<Nominee>> GetNomineesAsync(int clientId);

    Task SavePersonalDetailsAsync(ClientPersonalDetails details);
    Task SaveKycAsync(ClientKYC kyc);
    Task SavePrimaryBankAsync(BankDetails bank);
    Task ReplaceNomineesAsync(int clientId, IReadOnlyCollection<Nominee> nominees);

    /// <summary>Moves CurrentStep forward to <paramref name="step"/>; never moves it back.</summary>
    Task AdvanceStepAsync(int clientId, OnboardingStep step);
    Task SubmitAsync(int clientId);
    /// <summary>Returns false when the application was no longer awaiting review (another admin got there first).</summary>
    Task<bool> ReviewAsync(int clientId, bool approve, string? remarks, int reviewerUserId);
}

public sealed class OnboardingRepository(IDbConnectionFactory db) : IOnboardingRepository
{
    public async Task<Onboarding?> GetAsync(int clientId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<Onboarding>("SELECT * FROM dbo.Onboarding WHERE ClientId = @clientId", new { clientId });
    }

    public async Task<ClientPersonalDetails?> GetPersonalDetailsAsync(int clientId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<ClientPersonalDetails>("SELECT * FROM dbo.ClientPersonalDetails WHERE ClientId = @clientId", new { clientId });
    }

    public async Task<ClientKYC?> GetKycAsync(int clientId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<ClientKYC>("SELECT * FROM dbo.ClientKYC WHERE ClientId = @clientId", new { clientId });
    }

    public async Task<BankDetails?> GetPrimaryBankAsync(int clientId)
    {
        using var conn = db.Create();
        return await conn.QueryFirstOrDefaultAsync<BankDetails>(
            "SELECT TOP (1) * FROM dbo.BankDetails WHERE ClientId = @clientId AND IsPrimary = 1 ORDER BY CreatedAt DESC", new { clientId });
    }

    public async Task<List<Nominee>> GetNomineesAsync(int clientId)
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<Nominee>("SELECT * FROM dbo.Nominees WHERE ClientId = @clientId ORDER BY NomineeId", new { clientId })).ToList();
    }

    public async Task SavePersonalDetailsAsync(ClientPersonalDetails d)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync("""
            MERGE dbo.ClientPersonalDetails WITH (HOLDLOCK) AS t
            USING (SELECT @ClientId AS ClientId) AS s ON t.ClientId = s.ClientId
            WHEN MATCHED THEN UPDATE SET
                FirstName = @FirstName, LastName = @LastName, DateOfBirth = @DateOfBirth, Gender = @Gender,
                AddressLine = @AddressLine, City = @City, State = @State, Pincode = @Pincode,
                Occupation = @Occupation, AnnualIncomeBand = @AnnualIncomeBand, UpdatedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT
                (ClientId, FirstName, LastName, DateOfBirth, Gender, AddressLine, City, State, Pincode, Occupation, AnnualIncomeBand)
                VALUES (@ClientId, @FirstName, @LastName, @DateOfBirth, @Gender, @AddressLine, @City, @State, @Pincode, @Occupation, @AnnualIncomeBand);
            """, d);
    }

    public async Task SaveKycAsync(ClientKYC k)
    {
        using var conn = db.Create();
        // Editing KYC always sends it back for verification.
        try
        {
            await conn.ExecuteAsync("""
            MERGE dbo.ClientKYC WITH (HOLDLOCK) AS t
            USING (SELECT @ClientId AS ClientId) AS s ON t.ClientId = s.ClientId
            WHEN MATCHED THEN UPDATE SET
                PAN = @PAN, AadhaarLast4 = @AadhaarLast4, KycStatus = N'Submitted', SubmittedAt = SYSUTCDATETIME(),
                VerifiedAt = NULL, VerifiedByUserId = NULL, Remarks = NULL
            WHEN NOT MATCHED THEN INSERT (ClientId, PAN, AadhaarLast4, KycStatus)
                VALUES (@ClientId, @PAN, @AadhaarLast4, N'Submitted');
            """, k);
        }
        catch (SqlException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            throw new DuplicateValueException("This PAN is already registered with another account.");
        }
    }

    public async Task SavePrimaryBankAsync(BankDetails b)
    {
        using var conn = db.Create();
        conn.Open();
        using var tx = conn.BeginTransaction();
        await conn.ExecuteAsync("UPDATE dbo.BankDetails SET IsPrimary = 0 WHERE ClientId = @ClientId", b, tx);
        await conn.ExecuteAsync("""
            INSERT dbo.BankDetails (ClientId, AccountHolderName, BankName, AccountNumberLast4, IFSC, AccountType, IsPrimary)
            VALUES (@ClientId, @AccountHolderName, @BankName, @AccountNumberLast4, @IFSC, @AccountType, 1);
            """, b, tx);
        tx.Commit();
    }

    public async Task ReplaceNomineesAsync(int clientId, IReadOnlyCollection<Nominee> nominees)
    {
        using var conn = db.Create();
        conn.Open();
        using var tx = conn.BeginTransaction();
        await conn.ExecuteAsync("DELETE FROM dbo.Nominees WHERE ClientId = @clientId", new { clientId }, tx);
        await conn.ExecuteAsync("""
            INSERT dbo.Nominees (ClientId, FullName, Relationship, DateOfBirth, SharePercent)
            VALUES (@ClientId, @FullName, @Relationship, @DateOfBirth, @SharePercent);
            """, nominees, tx);
        tx.Commit();
    }

    public async Task AdvanceStepAsync(int clientId, OnboardingStep step)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync(
            "UPDATE dbo.Onboarding SET CurrentStep = CASE WHEN CurrentStep < @step THEN @step ELSE CurrentStep END WHERE ClientId = @clientId",
            new { clientId, step = (int)step });
    }

    public async Task SubmitAsync(int clientId)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync("""
            UPDATE dbo.Onboarding
            SET Status = N'Submitted', SubmittedAt = SYSUTCDATETIME(), CurrentStep = 6, ReviewRemarks = NULL
            WHERE ClientId = @clientId AND Status IN (N'InProgress', N'Rejected');
            """, new { clientId });
    }

    public async Task<bool> ReviewAsync(int clientId, bool approve, string? remarks, int reviewerUserId)
    {
        using var conn = db.Create();
        conn.Open();
        using var tx = conn.BeginTransaction();
        var p = new
        {
            clientId,
            remarks,
            reviewerUserId,
            kycStatus = approve ? KycStatuses.Verified : KycStatuses.Rejected,
            onboardingStatus = approve ? OnboardingStatuses.Approved : OnboardingStatuses.Rejected,
        };
        // Claim the application first. If another admin already reviewed it, nothing matches
        // and KYC is left alone, so onboarding and KYC can never disagree.
        var claimed = await conn.ExecuteAsync("""
            UPDATE dbo.Onboarding
            SET Status = @onboardingStatus, ReviewRemarks = @remarks,
                CompletedAt = CASE WHEN @onboardingStatus = N'Approved' THEN SYSUTCDATETIME() ELSE NULL END
            WHERE ClientId = @clientId AND Status = N'Submitted';
            """, p, tx);
        if (claimed == 0)
        {
            tx.Rollback();
            return false;
        }
        await conn.ExecuteAsync("""
            UPDATE dbo.ClientKYC
            SET KycStatus = @kycStatus, VerifiedAt = SYSUTCDATETIME(), VerifiedByUserId = @reviewerUserId, Remarks = @remarks
            WHERE ClientId = @clientId;
            """, p, tx);
        tx.Commit();
        return true;
    }
}
