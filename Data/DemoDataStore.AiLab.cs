using AIWealthSimulator.Models;

namespace AIWealthSimulator.Data;

/// <summary>The AI Laboratory's records in memory: the demo-data twin of <see cref="AiLabRepository"/>.</summary>
public sealed partial class DemoDataStore : IAiLabRepository
{
    private readonly Dictionary<string, (TrainingRunRecord Run, List<TrainingMetricRecord> Metrics)> _runs = [];
    private readonly List<RagEvalRecord> _ragEvals = [];
    private readonly List<ModelVersionRecord> _models = [];

    public Task UpsertTrainingRunAsync(TrainingRunRecord run, IReadOnlyList<TrainingMetricRecord> metrics, CancellationToken ct = default)
    {
        lock (_gate) _runs[run.RunId] = (run, [.. metrics]);
        return Task.CompletedTask;
    }

    public Task<List<TrainingRunRecord>> GetTrainingRunsAsync(CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_runs.Values.Select(v => v.Run).OrderByDescending(r => r.StartedAt).ThenBy(r => r.RunId).ToList());
    }

    public Task<TrainingRunRecord?> GetTrainingRunAsync(string runId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_runs.TryGetValue(runId, out var v) ? v.Run : null);
    }

    public Task<List<TrainingMetricRecord>> GetTrainingMetricsAsync(string runId, CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_runs.TryGetValue(runId, out var v) ? v.Metrics.OrderBy(m => m.Split).ThenBy(m => m.Step).ToList() : []);
    }

    public Task<bool> AddRagEvalRunAsync(RagEvalRecord run, CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_ragEvals.Any(r => r.DatasetVersion == run.DatasetVersion && r.CreatedAt == run.CreatedAt && r.ModelName == run.ModelName)) return Task.FromResult(false);
            run.EvalRunId = _ragEvals.Count + 1;
            _ragEvals.Add(run);
            return Task.FromResult(true);
        }
    }

    public Task<List<RagEvalRecord>> GetRagEvalRunsAsync(CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_ragEvals.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.EvalRunId).ToList());
    }

    public Task<int> UpsertModelVersionAsync(ModelVersionRecord m, CancellationToken ct = default)
    {
        lock (_gate)
        {
            var existing = _models.FirstOrDefault(x => x.Name == m.Name);
            if (existing is null) { m.ModelVersionId = _models.Count + 1; _models.Add(m); return Task.FromResult(m.ModelVersionId); }
            m.ModelVersionId = existing.ModelVersionId;
            m.CreatedAt = existing.CreatedAt;
            _models[_models.IndexOf(existing)] = m;
            return Task.FromResult(m.ModelVersionId);
        }
    }

    public Task<List<ModelVersionRecord>> GetModelVersionsAsync(CancellationToken ct = default)
    {
        lock (_gate) return Task.FromResult(_models.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.ModelVersionId).ToList());
    }
}
