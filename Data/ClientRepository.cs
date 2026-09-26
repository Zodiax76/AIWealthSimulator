using System.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;
using Dapper;

namespace AIWealthSimulator.Data;

public interface IClientRepository
{
    Task<Client?> GetByUserIdAsync(int userId);
    Task<Client?> GetByIdAsync(int clientId);
    Task UpdateRiskProfileAsync(int clientId, string riskProfile, int riskScore);
    Task<(List<ClientSearchResult> Rows, int TotalCount)> SearchAsync(AdminClientSearchViewModel query);
}

public sealed class ClientRepository(IDbConnectionFactory db) : IClientRepository
{
    private const string SelectClient = """
        SELECT c.ClientId, c.UserId, c.ClientCode, c.RiskProfile, c.RiskScore, c.CreatedAt,
               u.FullName, u.Email, u.Mobile
        FROM dbo.Clients c
        JOIN dbo.Users u ON u.UserId = c.UserId
        """;

    public async Task<Client?> GetByUserIdAsync(int userId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<Client>(SelectClient + " WHERE c.UserId = @userId", new { userId });
    }

    public async Task<Client?> GetByIdAsync(int clientId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<Client>(SelectClient + " WHERE c.ClientId = @clientId", new { clientId });
    }

    public async Task UpdateRiskProfileAsync(int clientId, string riskProfile, int riskScore)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync(
            "UPDATE dbo.Clients SET RiskProfile = @riskProfile, RiskScore = @riskScore WHERE ClientId = @clientId",
            new { clientId, riskProfile, riskScore });
    }

    public async Task<(List<ClientSearchResult> Rows, int TotalCount)> SearchAsync(AdminClientSearchViewModel query)
    {
        using var conn = db.Create();
        var rows = (await conn.QueryAsync<ClientSearchResult>(
            "dbo.usp_SearchClients",
            new
            {
                query.SearchText,
                KycStatus = string.IsNullOrWhiteSpace(query.KycStatus) ? null : query.KycStatus,
                OnboardingStatus = string.IsNullOrWhiteSpace(query.OnboardingStatus) ? null : query.OnboardingStatus,
                PageNumber = query.Page,
                query.PageSize,
            },
            commandType: CommandType.StoredProcedure)).ToList();
        return (rows, rows.FirstOrDefault()?.TotalCount ?? 0);
    }
}
