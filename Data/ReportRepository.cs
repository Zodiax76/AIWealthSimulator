using System.Data;
using AIWealthSimulator.Models;
using Dapper;

namespace AIWealthSimulator.Data;

public interface IReportRepository
{
    Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync();
    Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync();
    Task<List<TopFundRow>> GetTopFundsAsync(int top = 5);
}

public sealed class ReportRepository(IDbConnectionFactory db) : IReportRepository
{
    public async Task<List<AumByAssetClassRow>> GetAumByAssetClassAsync()
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<AumByAssetClassRow>("dbo.usp_Report_AumByAssetClass", commandType: CommandType.StoredProcedure)).ToList();
    }

    public async Task<List<OnboardingFunnelRow>> GetOnboardingFunnelAsync()
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<OnboardingFunnelRow>("dbo.usp_Report_OnboardingFunnel", commandType: CommandType.StoredProcedure)).ToList();
    }

    public async Task<List<TopFundRow>> GetTopFundsAsync(int top = 5)
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<TopFundRow>("dbo.usp_Report_TopFunds", new { Top = top }, commandType: CommandType.StoredProcedure)).ToList();
    }
}
