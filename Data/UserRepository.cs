using System.Data;
using AIWealthSimulator.Models;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

public interface IUserRepository
{
    Task<User?> GetByEmailAsync(string email);
    Task<User?> GetByIdAsync(int userId);
    Task<(int UserId, int ClientId)> RegisterClientAsync(string email, string passwordHash, string fullName, string mobile);
    Task UpdateLastLoginAsync(int userId);
    Task UpdatePasswordHashAsync(int userId, string passwordHash);
}

public sealed class UserRepository(IDbConnectionFactory db) : IUserRepository
{
    public async Task<User?> GetByEmailAsync(string email)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<User>(
            "SELECT * FROM dbo.Users WHERE Email = @email", new { email });
    }

    public async Task<User?> GetByIdAsync(int userId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<User>(
            "SELECT * FROM dbo.Users WHERE UserId = @userId", new { userId });
    }

    public async Task<(int UserId, int ClientId)> RegisterClientAsync(string email, string passwordHash, string fullName, string mobile)
    {
        using var conn = db.Create();
        try
        {
            return await conn.QuerySingleAsync<(int, int)>(
                "dbo.usp_RegisterClient",
                new { Email = email, PasswordHash = passwordHash, FullName = fullName, Mobile = mobile },
                commandType: CommandType.StoredProcedure);
        }
        catch (SqlException ex) when (ex.Number == 50001 || SqlErrors.IsUniqueViolation(ex))
        {
            throw new DuplicateValueException("An account with this email already exists.");
        }
    }

    public async Task UpdateLastLoginAsync(int userId)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync("UPDATE dbo.Users SET LastLoginAt = SYSUTCDATETIME() WHERE UserId = @userId", new { userId });
    }

    public async Task UpdatePasswordHashAsync(int userId, string passwordHash)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync("UPDATE dbo.Users SET PasswordHash = @passwordHash WHERE UserId = @userId", new { userId, passwordHash });
    }
}
