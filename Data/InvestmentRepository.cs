using System.Data;
using AIWealthSimulator.Models;
using Dapper;
using Microsoft.Data.SqlClient;

namespace AIWealthSimulator.Data;

public interface IInvestmentRepository
{
    Task<List<MutualFund>> GetActiveFundsAsync();
    Task<MutualFund?> GetFundAsync(int fundId);
    Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId);
    Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 50);
    Task<long> RecordTransactionAsync(int clientId, int fundId, string transactionType, decimal amount);

    Task<List<Goal>> GetGoalsAsync(int clientId);
    Task<Goal?> GetGoalAsync(int clientId, int goalId);
    Task<int> SaveGoalAsync(Goal goal);
    Task DeleteGoalAsync(int clientId, int goalId);
}

public sealed class InvestmentRepository(IDbConnectionFactory db) : IInvestmentRepository
{
    public async Task<List<MutualFund>> GetActiveFundsAsync()
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<MutualFund>(
            "SELECT * FROM dbo.MutualFunds WHERE IsActive = 1 ORDER BY AssetClass, Category, SchemeName")).ToList();
    }

    public async Task<MutualFund?> GetFundAsync(int fundId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<MutualFund>("SELECT * FROM dbo.MutualFunds WHERE FundId = @fundId", new { fundId });
    }

    public async Task<List<PortfolioHolding>> GetHoldingsAsync(int clientId)
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<PortfolioHolding>(
            "dbo.usp_GetClientPortfolio", new { ClientId = clientId }, commandType: CommandType.StoredProcedure)).ToList();
    }

    public async Task<List<Transaction>> GetTransactionsAsync(int clientId, int take = 50)
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<Transaction>("""
            SELECT TOP (@take) t.*, f.SchemeName
            FROM dbo.Transactions t
            JOIN dbo.MutualFunds f ON f.FundId = t.FundId
            WHERE t.ClientId = @clientId
            ORDER BY t.TransactionDate DESC, t.TransactionId DESC
            """, new { clientId, take })).ToList();
    }

    public async Task<long> RecordTransactionAsync(int clientId, int fundId, string transactionType, decimal amount)
    {
        using var conn = db.Create();
        try
        {
            return await conn.QuerySingleAsync<long>(
                "dbo.usp_RecordTransaction",
                new { ClientId = clientId, FundId = fundId, TransactionType = transactionType, Amount = amount },
                commandType: CommandType.StoredProcedure);
        }
        catch (SqlException ex) when (SqlErrors.IsBusinessRule(ex))
        {
            throw new BusinessRuleException(ex.Message);
        }
    }

    public async Task<List<Goal>> GetGoalsAsync(int clientId)
    {
        using var conn = db.Create();
        return (await conn.QueryAsync<Goal>("SELECT * FROM dbo.Goals WHERE ClientId = @clientId ORDER BY TargetYear, GoalId", new { clientId })).ToList();
    }

    public async Task<Goal?> GetGoalAsync(int clientId, int goalId)
    {
        using var conn = db.Create();
        return await conn.QuerySingleOrDefaultAsync<Goal>("SELECT * FROM dbo.Goals WHERE ClientId = @clientId AND GoalId = @goalId", new { clientId, goalId });
    }

    public async Task<int> SaveGoalAsync(Goal goal)
    {
        using var conn = db.Create();
        if (goal.GoalId == 0)
        {
            return await conn.QuerySingleAsync<int>("""
                INSERT dbo.Goals (ClientId, Name, TargetAmountToday, TargetYear, InflationPercent, MonthlySip, StepUpPercent, EarmarkPercent)
                OUTPUT INSERTED.GoalId
                VALUES (@ClientId, @Name, @TargetAmountToday, @TargetYear, @InflationPercent, @MonthlySip, @StepUpPercent, @EarmarkPercent);
                """, goal);
        }
        await conn.ExecuteAsync("""
            UPDATE dbo.Goals
            SET Name = @Name, TargetAmountToday = @TargetAmountToday, TargetYear = @TargetYear, InflationPercent = @InflationPercent,
                MonthlySip = @MonthlySip, StepUpPercent = @StepUpPercent, EarmarkPercent = @EarmarkPercent
            WHERE GoalId = @GoalId AND ClientId = @ClientId;
            """, goal);
        return goal.GoalId;
    }

    public async Task DeleteGoalAsync(int clientId, int goalId)
    {
        using var conn = db.Create();
        await conn.ExecuteAsync("DELETE FROM dbo.Goals WHERE ClientId = @clientId AND GoalId = @goalId", new { clientId, goalId });
    }
}
