namespace AIWealthSimulator.Launcher;

public sealed record LocalAiLayout(string Engine, string Models, string Logs, string Root);

/// <summary>
/// Where the launcher finds the web server and AIWealth Advisor, and the settings it gives each. The same launcher
/// runs on Windows and macOS; only file names and where the AI engine comes from differ.
/// </summary>
public static class AppLayout
{
    public const string LocalAiAddress = "127.0.0.1:11535";
    public const string LocalAiUrl = "http://" + LocalAiAddress;

    /// <summary>Ollama for macOS, the same version as LocalAI\runtime\ollama.exe on Windows (models are shared between them).</summary>
    public const string MacEngineDownload = "https://github.com/ollama/ollama/releases/download/v0.34.3/ollama-darwin.tgz";

    /// <summary>An Ollama already installed on a Mac. It is only used as a program: it runs as its own instance on port 11535 with this project's model folder.</summary>
    public static readonly string[] MacSystemEngines =
        ["/opt/homebrew/bin/ollama", "/usr/local/bin/ollama", "/Applications/Ollama.app/Contents/Resources/ollama"];

    public static string ServerFileName(bool windows) => windows ? "AIWealthSimulator.exe" : "AIWealthSimulator";

    /// <summary>The published web server: server\AIWealthSimulator(.exe) next to the launcher.</summary>
    public static string? FindServer(string launcherDir, bool? windows = null)
    {
        var path = Path.Combine(launcherDir, "server", ServerFileName(windows ?? OperatingSystem.IsWindows()));
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// The LocalAI folder, in the launcher's folder or up to three folders above it (dist\ sits inside the project,
    /// next to LocalAI\). It is the one with the Modelfiles or an engine in it.
    /// </summary>
    public static string? FindLocalAiRoot(string launcherDir)
    {
        var dir = new DirectoryInfo(launcherDir);
        for (var depth = 0; dir is not null && depth < 4; depth++, dir = dir.Parent)
        {
            var root = Path.Combine(dir.FullName, "LocalAI");
            if (File.Exists(Path.Combine(root, "Modelfile.7b")) || File.Exists(WindowsEngine(root)) || File.Exists(MacEngine(root))) return root;
        }
        return null;
    }

    public static string WindowsEngine(string root) => Path.Combine(root, "runtime", "ollama.exe");
    public static string MacEngine(string root) => Path.Combine(root, "runtime-macos", "ollama");

    /// <summary>
    /// AIWealth Advisor's engine and folders. Windows: LocalAI\runtime\ollama.exe. macOS: LocalAI/runtime-macos/ollama
    /// (set-up downloads it), or else an Ollama already installed. Null when there's no engine yet.
    /// </summary>
    public static LocalAiLayout? FindLocalAi(string launcherDir, bool? windows = null, IEnumerable<string>? systemEngines = null)
    {
        if (FindLocalAiRoot(launcherDir) is not { } root) return null;
        var engine = (windows ?? OperatingSystem.IsWindows())
            ? (File.Exists(WindowsEngine(root)) ? WindowsEngine(root) : null)
            : File.Exists(MacEngine(root)) ? MacEngine(root) : (systemEngines ?? MacSystemEngines).FirstOrDefault(File.Exists);
        return engine is null ? null : new LocalAiLayout(engine, Path.Combine(root, "models"), Path.Combine(root, "logs"), root);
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
