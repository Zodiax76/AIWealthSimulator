using AIWealthSimulator.Data;
using AIWealthSimulator.Models;

namespace AIWealthSimulator.Services;

/// <summary>
/// At start-up, adds the synthetic NAVs for any business days since the database was seeded, so prices never go stale.
/// It uses the same formula as the seed script (Models/NavGenerator.cs), so the series simply continues.
/// </summary>
public sealed class NavTopUpService(IServiceScopeFactory scopes, TimeProvider clock, ILogger<NavTopUpService> log) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var added = await TopUpAsync(scope.ServiceProvider.GetRequiredService<IInvestmentRepository>(), IndiaTime.Today(clock), ct);
            if (added > 0) log.LogInformation("Added {Count} synthetic NAV rows up to today", added);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Stale NAVs are a nuisance, not a reason to stop the whole site from starting.
            log.LogWarning(ex, "Could not add the latest synthetic NAVs");
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;

    public static async Task<int> TopUpAsync(IInvestmentRepository investments, DateTime today, CancellationToken ct = default)
    {
        var latest = await investments.GetLatestNavDatesAsync(ct);
        var missing = new List<NavPoint>();
        foreach (var scheme in await investments.GetSchemesAsync(activeOnly: false, ct))
        {
            var last = latest.GetValueOrDefault(scheme.SchemeId, DateTime.MinValue);
            if (last >= today) continue;
            missing.AddRange(NavGenerator.Series(scheme, today).Where(p => p.NavDate > last));
        }
        await investments.AddNavPointsAsync(missing, ct);
        return missing.Count;
    }
}
