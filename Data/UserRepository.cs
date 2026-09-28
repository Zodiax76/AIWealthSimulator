using System.Data;
using AIWealthSimulator.Models;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

/// <summary>Logins (dbo.Users) and client registration, with ADO.NET.</summary>
public sealed class UserRepository(IDb db) : IUserRepository
{
    private const string SelectUser = """
        SELECT u.UserId, r.RoleName, u.FullName, u.Email, u.Mobile, u.PasswordHash, u.IsActive,
               u.FailedLoginCount, u.LockoutEndsAt, u.CreatedAt, u.LastLoginAt
        FROM dbo.Users u
        JOIN dbo.Roles r ON r.RoleId = u.RoleId
        """;

    public Task<User?> GetByEmailAsync(string email, CancellationToken ct = default) =>
        GetOneAsync(SelectUser + " WHERE u.Email = @Email", c => c.AddParam("@Email", SqlDbType.NVarChar, email.Trim().ToLowerInvariant(), 256), ct);

    public Task<User?> GetByIdAsync(int userId, CancellationToken ct = default) =>
        GetOneAsync(SelectUser + " WHERE u.UserId = @UserId", c => c.AddParam("@UserId", SqlDbType.Int, userId), ct);

    public async Task<(int UserId, int ClientId)> RegisterClientAsync(NewClientRegistration registration, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        // Several inserts that must all happen or none: a SqlTransaction. If anything fails before Commit, disposing the
        // transaction rolls everything back, so there is never a login without a client account.
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        try
        {
            int userId;
            await using (var command = connection.Command("""
                INSERT dbo.Users (RoleId, FullName, Email, Mobile, PasswordHash, CreatedAt)
                OUTPUT INSERTED.UserId
                VALUES (@RoleId, @FullName, @Email, @Mobile, @PasswordHash, @CreatedAt);
                """, tx))
            {
                command.AddParam("@RoleId", SqlDbType.TinyInt, Roles.ClientId);
                command.AddParam("@FullName", SqlDbType.NVarChar, registration.FullName, 150);
                command.AddParam("@Email", SqlDbType.NVarChar, registration.Email.Trim().ToLowerInvariant(), 256);
                command.AddParam("@Mobile", SqlDbType.VarChar, registration.Mobile, 10);
                command.AddParam("@PasswordHash", SqlDbType.NVarChar, registration.PasswordHash, 512);
                command.AddParam("@CreatedAt", SqlDbType.DateTime2, registration.CreatedAt);
                userId = (int)(await command.ExecuteScalarAsync(ct))!;
            }

            int clientId;
            await using (var command = connection.Command(
                "INSERT dbo.Clients (UserId, CreatedAt) OUTPUT INSERTED.ClientId VALUES (@UserId, @CreatedAt);", tx))
            {
                command.AddParam("@UserId", SqlDbType.Int, userId);
                command.AddParam("@CreatedAt", SqlDbType.DateTime2, registration.CreatedAt);
                clientId = (int)(await command.ExecuteScalarAsync(ct))!;
            }

            // Registration is step 1, so the client starts at step 2. The type-specific sections stay "not applicable"
            // until a client type is chosen at step 2.
            await using (var command = connection.Command("""
                INSERT dbo.ClientOnboarding (ClientId, Status, CurrentStep, UpdatedAt) VALUES (@ClientId, 'NotStarted', 2, @At);

                INSERT dbo.OnboardingSectionStatus (ClientId, SectionCode, ReviewStatus, LastEditedByRole, LastEditedByUserId, LastEditedAt)
                SELECT @ClientId, s.Code, s.Review,
                       CASE WHEN s.Code = 'Registration' THEN 'Client' END,
                       CASE WHEN s.Code = 'Registration' THEN @UserId END,
                       CASE WHEN s.Code = 'Registration' THEN @At END
                FROM (VALUES ('Registration', 'PendingReview'), ('Kyc', 'PendingReview'), ('Personal', 'PendingReview'),
                             ('JointHolders', 'NotApplicable'), ('Nri', 'NotApplicable'), ('Guardian', 'NotApplicable'),
                             ('Nominees', 'PendingReview'), ('Bank', 'PendingReview'), ('Documents', 'PendingReview')) AS s(Code, Review);
                """, tx))
            {
                command.AddParam("@ClientId", SqlDbType.Int, clientId);
                command.AddParam("@UserId", SqlDbType.Int, userId);
                command.AddParam("@At", SqlDbType.DateTime2, registration.CreatedAt);
                await command.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return (userId, clientId);
        }
        catch (SqlException ex) when (SqlErrors.IsUniqueViolation(ex))
        {
            throw new DuplicateValueException("An account with this email already exists. Sign in instead.");
        }
    }

    public async Task RecordSuccessfulLoginAsync(int userId, DateTime at, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command(
            "UPDATE dbo.Users SET LastLoginAt = @At, FailedLoginCount = 0, LockoutEndsAt = NULL WHERE UserId = @UserId;");
        command.AddParam("@At", SqlDbType.DateTime2, at);
        command.AddParam("@UserId", SqlDbType.Int, userId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task RecordFailedLoginAsync(int userId, DateTime? lockoutEndsAt, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        // A lockout starts a fresh count, so the next lockout needs another run of failures.
        await using var command = connection.Command("""
            UPDATE dbo.Users
            SET FailedLoginCount = CASE WHEN @LockoutEndsAt IS NULL THEN FailedLoginCount + 1 ELSE 0 END,
                LockoutEndsAt = @LockoutEndsAt
            WHERE UserId = @UserId;
            """);
        command.AddParam("@LockoutEndsAt", SqlDbType.DateTime2, lockoutEndsAt);
        command.AddParam("@UserId", SqlDbType.Int, userId);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task UpdatePasswordHashAsync(int userId, string passwordHash, CancellationToken ct = default)
    {
        await using var connection = await db.OpenAsync(ct);
        await using var command = connection.Command("UPDATE dbo.Users SET PasswordHash = @Hash WHERE UserId = @UserId;");
        command.AddParam("@Hash", SqlDbType.NVarChar, passwordHash, 512);
        command.AddParam("@UserId", SqlDbType.Int, userId);
        await command.ExecuteNonQueryAsync(ct);
    }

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
}
