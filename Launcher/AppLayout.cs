namespace AIWealthSimulator.Launcher;

public sealed record LocalAiLayout(string Engine, string Models, string Logs);

/// <summary>Where the launcher finds the web server and AIWealth Advisor, and the settings it gives each.</summary>
public static class AppLayout
{
    public const string LocalAiAddress = "127.0.0.1:11535";
    public const string LocalAiUrl = "http://" + LocalAiAddress;

    /// <summary>The published web server: server\AIWealthSimulator.exe next to the launcher.</summary>
    public static string? FindServer(string launcherDir)
    {
        var path = Path.Combine(launcherDir, "server", "AIWealthSimulator.exe");
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// AIWealth Advisor's own engine: LocalAI\runtime\ollama.exe in the launcher's folder or up to
    /// three folders above it (dist\ sits inside the project, next to LocalAI\).
    /// </summary>
    public static LocalAiLayout? FindLocalAi(string launcherDir)
    {
        var dir = new DirectoryInfo(launcherDir);
        for (var depth = 0; dir is not null && depth < 4; depth++, dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "LocalAI");
            var engine = Path.Combine(root, "runtime", "ollama.exe");
            if (File.Exists(engine)) return new LocalAiLayout(engine, Path.Combine(root, "models"), Path.Combine(root, "logs"));
        }
        return null;
    }

    /// <summary>Same settings as LocalAI\ai-env.ps1: its own port and model folder, never another Ollama's.</summary>
    public static Dictionary<string, string> LocalAiEnvironment(LocalAiLayout ai) => new()
    {
        ["OLLAMA_HOST"] = LocalAiAddress,
        ["OLLAMA_MODELS"] = ai.Models,
        ["OLLAMA_KEEP_ALIVE"] = "30m",
        ["OLLAMA_NUM_PARALLEL"] = "1",
        ["OLLAMA_MAX_LOADED_MODELS"] = "1",
        ["OLLAMA_ORIGINS"] = "http://localhost:*,http://127.0.0.1:*",
    };

    /// <summary>The server listens on this PC only, and knows it may use plain http.</summary>
    public static Dictionary<string, string> ServerEnvironment(int port) => new()
    {
        ["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}",
        ["ASPNETCORE_ENVIRONMENT"] = "Production",
        ["Hosting__LocalOnly"] = "true",
        ["LocalAi__BaseUrl"] = LocalAiUrl,
    };
}
