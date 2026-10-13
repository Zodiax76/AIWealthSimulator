using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace AIWealthSimulator.Services.AiLab;

/// <summary>The exported MLP (model.json from LocalAI/ml/train_risk_mlp.py).</summary>
public sealed class RiskMlpModel
{
    public string RunId { get; init; } = "";
    public string[] Features { get; init; } = [];
    public string[] Classes { get; init; } = [];
    public double[] Mean { get; init; } = [];
    public double[] Std { get; init; } = [];
    public (double[][] Weights, double[] Bias)[] Layers { get; init; } = [];
    public double TestAccuracy { get; init; }
    public double BaselineAccuracy { get; init; }

    public static RiskMlpModel Load(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var r = doc.RootElement;
        double[] Row(JsonElement e) => [.. e.EnumerateArray().Select(x => x.GetDouble())];
        var model = new RiskMlpModel
        {
            RunId = r.GetProperty("run_id").GetString()!,
            Features = [.. r.GetProperty("features").EnumerateArray().Select(x => x.GetString()!)],
            Classes = [.. r.GetProperty("classes").EnumerateArray().Select(x => x.GetString()!)],
            Mean = Row(r.GetProperty("mean")), Std = Row(r.GetProperty("std")),
            Layers = [.. r.GetProperty("layers").EnumerateArray().Select(l => (l.GetProperty("weights").EnumerateArray().Select(Row).ToArray(), Row(l.GetProperty("bias"))))],
            TestAccuracy = r.GetProperty("test_accuracy").GetDouble(), BaselineAccuracy = r.GetProperty("baseline_accuracy").GetDouble(),
        };
        // Shapes must chain: features → layer 1 → … → classes.
        var width = model.Features.Length;
        foreach (var (w, b) in model.Layers)
        {
            if (w.Length != b.Length || w.Any(row => row.Length != width)) throw new InvalidDataException("The model's layer shapes don't fit together.");
            width = b.Length;
        }
        if (width != model.Classes.Length || model.Mean.Length != model.Features.Length) throw new InvalidDataException("The model's output doesn't match its classes.");
        return model;
    }

    /// <summary>The forward pass, as PyTorch ran it: scale, then Linear + ReLU for each hidden layer, Linear, softmax.</summary>
    public double[] Predict(double[] input)
    {
        if (input.Length != Features.Length) throw new ArgumentException($"Expected {Features.Length} features.");
        var x = input.Select((v, i) => (v - Mean[i]) / Std[i]).ToArray();
        for (var l = 0; l < Layers.Length; l++)
        {
            var (w, b) = Layers[l];
            x = [.. w.Select((row, j) => row.Select((wij, i) => wij * x[i]).Sum() + b[j])];
            if (l < Layers.Length - 1) x = [.. x.Select(v => Math.Max(0, v))];
        }
        var max = x.Max();
        var exp = x.Select(v => Math.Exp(v - max)).ToArray();
        var sum = exp.Sum();
        return [.. exp.Select(v => v / sum)];
    }
}

/// <summary>
/// Starts the MLP trainer as a separate process (the app never imports Python). Only the fixed script runs, with
/// validated numbers as arguments and no shell; one training at a time. The run folder it writes is imported by
/// <see cref="ArtifactSync"/>.
/// </summary>
public sealed class MlpTrainer(ArtifactSync sync, IOptions<AiLabOptions> options, ILogger<MlpTrainer> logger)
{
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);
    private readonly AiLabOptions _o = options.Value;

    public bool IsRunning => OneAtATime.CurrentCount == 0;

    /// <summary>Starts training; returns the run id, or null with a reason.</summary>
    public (string? RunId, string? Problem) Start(int[] hidden, int epochs, double learningRate)
    {
        if (hidden.Length is < 1 or > 3 || hidden.Any(h => h is < 2 or > 256)) return (null, "Use one to three hidden layers of 2 to 256 units.");
        if (epochs is < 5 or > 1000) return (null, "Use 5 to 1,000 epochs.");
        if (learningRate is < 1e-5 or > 0.1) return (null, "Use a learning rate from 0.00001 to 0.1.");
        var python = sync.Resolve(_o.PythonPath);
        var script = sync.Resolve(_o.MlpScript);
        if (!File.Exists(python)) return (null, $"The training Python wasn't found ({python}).");
        if (!File.Exists(script)) return (null, "The training script wasn't found.");
        if (!OneAtATime.Wait(0)) return (null, "A training run is already going; wait for it to finish.");

        var runId = DateTime.Now.ToString("'mlp-'yyyyMMdd-HHmmss");
        var info = new ProcessStartInfo(python) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { script, "--runs", sync.PrimaryRunRoot, "--run-id", runId, "--hidden", string.Join(',', hidden), "--epochs", epochs.ToString(),
                     "--lr", learningRate.ToString(System.Globalization.CultureInfo.InvariantCulture) })
            info.ArgumentList.Add(a);
        try
        {
            var process = Process.Start(info)!;
            _ = Task.Run(async () =>
            {
                try
                {
                    var output = await process.StandardOutput.ReadToEndAsync();
                    var errors = await process.StandardError.ReadToEndAsync();
                    await process.WaitForExitAsync();
                    if (process.ExitCode != 0) logger.LogWarning("MLP training {Run} failed ({Code}): {Errors}", runId, process.ExitCode, errors.Length > 2000 ? errors[^2000..] : errors);
                    else logger.LogInformation("MLP training finished: {Output}", output.Trim());
                }
                finally { OneAtATime.Release(); process.Dispose(); }
            });
            return (runId, null);
        }
        catch (Exception ex)
        {
            OneAtATime.Release();
            logger.LogWarning(ex, "Couldn't start MLP training");
            return (null, "Training couldn't be started: " + ex.Message);
        }
    }
}
