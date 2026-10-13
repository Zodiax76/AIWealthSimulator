using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

/// <summary>AI pipeline traces in memory: the demo-data twin of <see cref="AiTraceRepository"/>.</summary>
public sealed partial class DemoDataStore : IAiTraceRepository
{
    private readonly List<AiTrace> _traces = [];

    Task IAiTraceRepository.AddAsync(AiTrace trace, CancellationToken ct)
    {
        lock (_gate) _traces.Add(trace);
        return Task.CompletedTask;
    }

    Task<List<AiTrace>> IAiTraceRepository.GetRecentAsync(int take, string? outcome, string? route, CancellationToken ct)
    {
        lock (_gate)
            return Task.FromResult(_traces.Where(t => (outcome is null || t.Outcome == outcome) && (route is null || t.Route == route))
                .OrderByDescending(t => t.CreatedAt).ThenBy(t => t.TraceId).Take(take).ToList());
    }

    Task<AiTrace?> IAiTraceRepository.GetAsync(Guid traceId, CancellationToken ct)
    {
        lock (_gate) return Task.FromResult(_traces.FirstOrDefault(t => t.TraceId == traceId));
    }
}
