using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.Tests;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Eval;

/// <summary>
/// The demo world exactly as the app shows it (DemoSeeder, the same data as SQL Scripts/03_SeedDemoData.sql), in memory,
/// so the evaluation runs without SQL Server and always sees the same household: Priya Sharma.
/// </summary>
public sealed class DemoFixture
{
    public TestWorld World { get; }
    public DemoDataStore Db => World.Db;
    public SimulationService Simulation => World.Simulation;
    public PortfolioService Portfolios => World.Portfolio;
    public int ClientId { get; }
    public int UserId { get; }

    /// <param name="withPriya">False gives just the scheme catalogue, for the dataset generator's random households.</param>
    public DemoFixture(bool withPriya = true)
    {
        DemoDataStore store;
        if (withPriya) store = DemoSeeder.CreateSeeded(new PasswordHasher<User>(), TestWorld.Today);
        else
        {
            store = new DemoDataStore();
            DemoSeeder.AddSchemes(store, TestWorld.Today);
        }
        World = new TestWorld(Stores.InMemory(store));
        if (!withPriya) return;
        var priya = store.GetByEmailAsync("demo@aiwealth.local").GetAwaiter().GetResult()!;
        UserId = priya.UserId;
        ClientId = store.GetClientIdForUserAsync(priya.UserId).GetAwaiter().GetResult()!.Value;
    }

    public AIService Ai(IChatModel chat, LocalAiOptions options) => World.Ai(chat, options);

    /// <summary>A fresh toolbox over the fixture, used to compute the correct answers.</summary>
    public async Task<AdvisorToolbox> ToolboxAsync(int? clientId = null)
    {
        var id = clientId ?? ClientId;
        var portfolio = (await Portfolios.GetPortfolioAsync(id))!;
        var funds = await Db.GetSchemesAsync();
        return new AdvisorToolbox(portfolio, funds, Simulation, TestWorld.Today.Year, await AIService.BuildContextAsync(Db, id, funds));
    }
}
