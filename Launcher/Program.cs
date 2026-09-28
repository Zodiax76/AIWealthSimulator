using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AIWealthSimulator.Launcher;

/// <summary>
/// AIWealthSimulator.exe: starts AIWealth Advisor and the web server, checks both, opens the browser,
/// and stops what it started when the window closes. Things already running are reused and left alone.
/// </summary>
public static partial class Program
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(4) };

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        LauncherOptions options;
        try { options = LauncherOptions.Parse(args); }
        catch (ArgumentException ex)
        {
            Console.WriteLine(ex.Message);
            Console.WriteLine(LauncherOptions.Usage);
            return 2;
        }

        var dir = AppContext.BaseDirectory;
        try
        {
            return options.Command switch
            {
                LauncherCommand.Help => Help(),
                LauncherCommand.Status => await StatusAsync(options, dir),
                LauncherCommand.Stop => Stop(dir),
                _ => await StartAsync(options, dir),
            };
        }
        catch (LauncherException ex)
        {
            Line("  ✗ " + ex.Message, ConsoleColor.Red);
            PauseIfDoubleClicked();
            return 1;
        }
    }

    private static int Help()
    {
        Console.WriteLine(LauncherOptions.Usage);
        return 0;
    }

    // ---------------- start ----------------

    private static async Task<int> StartAsync(LauncherOptions options, string dir)
    {
        Title();
        var serverExe = AppLayout.FindServer(dir)
            ?? throw new LauncherException($"Server files not found: expected server\\AIWealthSimulator.exe in {dir}. Build them with build-exe.ps1.");
        var siteUrl = $"http://127.0.0.1:{options.Port}";
        using var job = new ChildProcessJob();
        List<Process> started = [];

        // 1. AIWealth Advisor, its own private instance.
        Step(1, "Local AI (AIWealth Advisor)");
        if (await AnswersAsync(AppLayout.LocalAiUrl + "/api/version")) Ok($"already running at {AppLayout.LocalAiAddress}");
        else if (AppLayout.FindLocalAi(dir) is { } ai)
        {
            Directory.CreateDirectory(ai.Logs);
            var p = StartLogged(ai.Engine, "serve", Path.GetDirectoryName(ai.Engine)!, AppLayout.LocalAiEnvironment(ai), Path.Combine(ai.Logs, "server.log"));
            job.Add(p);
            started.Add(p);
            if (await WaitForAsync(AppLayout.LocalAiUrl + "/api/version", TimeSpan.FromSeconds(30), p)) Ok($"started at {AppLayout.LocalAiAddress}");
            else Warn($"did not start; see {Path.Combine(ai.Logs, "server.log")}. The co-pilot will use Rules mode.");
        }
        else Warn("not installed (LocalAI\\runtime not found). The co-pilot will use Rules mode.");

        if (await ModelsAsync() is { } models)
        {
            // The app's default is 7B (it scored 72.5% against 3B's 61.2% on the evaluation).
            if (models.Contains("aiwealth-advisor:7b")) Ok("model aiwealth-advisor:7b ready" + (models.Contains("aiwealth-advisor:3b") ? " (3B also installed)" : ""));
            else if (models.Contains("aiwealth-advisor:3b")) Warn("model aiwealth-advisor:7b missing (only 3B is installed): run LocalAI\\setup-ai.ps1, or set LocalAi:Model to aiwealth-advisor:3b.");
            else Warn("model aiwealth-advisor:7b missing: run LocalAI\\setup-ai.ps1 once.");
        }

        // 2. The web server, on this PC only.
        Step(2, "Web server");
        if (await AnswersAsync(siteUrl + "/health")) Ok($"already running at {siteUrl}");
        else
        {
            if (PortInUse(options.Port)) throw new LauncherException($"Port {options.Port} is used by another program. Start with --port 5081 (or another free port).");
            var logs = Path.Combine(dir, "logs");
            Directory.CreateDirectory(logs);
            var log = Path.Combine(logs, "server.log");
            var server = StartLogged(serverExe, "", Path.GetDirectoryName(serverExe)!, AppLayout.ServerEnvironment(options.Port), log);
            job.Add(server);
            started.Add(server);
            if (!await WaitForAsync(siteUrl + "/health", TimeSpan.FromSeconds(90), server))
                throw new LauncherException($"The server did not start. Last lines of {log}:{Environment.NewLine}{Tail(log, 8)}");
            Ok($"started at {siteUrl}");
        }

        // 3. What the server reports about itself.
        Step(3, "Checks");
        var details = await DetailsAsync(siteUrl);
        if (details?.DataMode == "demo")
        {
            Ok("data: built-in demo data (SQL Server not connected; changes last until the server stops)");
            Info("logins: demo@aiwealth.local / Demo@1234 (Client Login) · admin@aiwealth.local / Admin@123 (Admin Login)");
        }
        else if (details?.DataMode == "sql") Ok("data: SQL Server");
        if (details is not null)
        {
            if (details.AiAvailable) Ok($"AI co-pilot: {details.AiModel} on this PC");
            else Warn("AI co-pilot: Rules mode (AIWealth Advisor not available)");
        }

        Console.WriteLine();
        Line($"  AIWealthSimulator is ready: {siteUrl}", ConsoleColor.Green);
        Info($"adviser dashboard demo: {siteUrl}/demo/arthya.html");
        if (options.OpenBrowser) OpenBrowser(siteUrl);

        if (started.Count == 0)
        {
            Info("Everything was already running, so this window can close without stopping anything.");
            PauseIfDoubleClicked();
            return 0;
        }

        Console.WriteLine();
        Line("  Press Ctrl+C or close this window to stop AIWealthSimulator.", ConsoleColor.Yellow);
        using var stop = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };
        foreach (var p in started) { p.EnableRaisingEvents = true; p.Exited += (_, _) => stop.Set(); }
        stop.Wait();

        var crashed = started.FirstOrDefault(p => p.HasExited);
        Console.WriteLine();
        Line(crashed is null ? "  Stopping..." : $"  {Path.GetFileName(crashed.StartInfo.FileName)} stopped unexpectedly (exit code {crashed.ExitCode}). Stopping the rest...", ConsoleColor.Yellow);
        job.Dispose(); // ends everything started above, including the AI's runner processes
        Line("  Stopped.", ConsoleColor.Green);
        if (crashed is not null) PauseIfDoubleClicked();
        return crashed is null ? 0 : 1;
    }

    // ---------------- status and stop ----------------

    private static async Task<int> StatusAsync(LauncherOptions options, string dir)
    {
        Title();
        var siteUrl = $"http://127.0.0.1:{options.Port}";
        var ai = await AnswersAsync(AppLayout.LocalAiUrl + "/api/version");
        Console.WriteLine($"  Local AI     {(ai ? "running at " + AppLayout.LocalAiAddress : "not running")}");
        var details = await DetailsAsync(siteUrl);
        Console.WriteLine($"  Web server   {(details is null ? "not running on port " + options.Port : "running at " + siteUrl)}");
        if (details is not null)
        {
            Console.WriteLine($"  Data         {(details.DataMode == "demo" ? "built-in demo data" : "SQL Server")}");
            Console.WriteLine($"  AI co-pilot  {(details.AiAvailable ? details.AiModel : "Rules mode")}");
        }
        PauseIfDoubleClicked();
        return 0;
    }

    /// <summary>Stops only processes started from this folder's server and LocalAI engine.</summary>
    private static int Stop(string dir)
    {
        Title();
        var targets = new[] { AppLayout.FindServer(dir), AppLayout.FindLocalAi(dir)?.Engine }.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stopped = 0;
        foreach (var p in Process.GetProcessesByName("AIWealthSimulator").Concat(Process.GetProcessesByName("ollama")))
        {
            try
            {
                if (p.MainModule?.FileName is { } path && targets.Contains(path))
                {
                    p.Kill(entireProcessTree: true);
                    stopped++;
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { /* not ours, or already gone */ }
        }
        Console.WriteLine(stopped == 0 ? "  Nothing from this folder was running." : $"  Stopped {stopped} process(es).");
        PauseIfDoubleClicked();
        return 0;
    }

    // ---------------- helpers ----------------

    private sealed record ServerDetails(string DataMode, bool AiAvailable, string AiModel);
    private sealed class LauncherException(string message) : Exception(message);

    private static Process StartLogged(string exe, string arguments, string workingDir, Dictionary<string, string> env, string logPath)
    {
        var psi = new ProcessStartInfo(exe, arguments)
        {
            WorkingDirectory = workingDir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var (k, v) in env) psi.Environment[k] = v;
        var log = new StreamWriter(logPath, append: true) { AutoFlush = true };
        log.WriteLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} started by AIWealthSimulator.exe ====");
        var p = Process.Start(psi) ?? throw new LauncherException($"Could not start {exe}.");
        void Write(string? line) { if (line is null) return; lock (log) log.WriteLine(line); }
        p.OutputDataReceived += (_, e) => Write(e.Data);
        p.ErrorDataReceived += (_, e) => Write(e.Data);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        return p;
    }

    private static async Task<bool> AnswersAsync(string url)
    {
        try { return (await Http.GetAsync(url)).IsSuccessStatusCode; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return false; }
    }

    private static async Task<bool> WaitForAsync(string url, TimeSpan limit, Process process)
    {
        var until = DateTime.UtcNow + limit;
        while (DateTime.UtcNow < until && !process.HasExited)
        {
            if (await AnswersAsync(url)) return true;
            await Task.Delay(500);
        }
        return await AnswersAsync(url);
    }

    private static async Task<HashSet<string>?> ModelsAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(AppLayout.LocalAiUrl + "/api/tags"));
            return doc.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString() ?? "").ToHashSet();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException) { return null; }
    }

    private static async Task<ServerDetails?> DetailsAsync(string siteUrl)
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(siteUrl + "/health/details"));
            var root = doc.RootElement;
            var ai = root.GetProperty("localAi");
            return new ServerDetails(root.GetProperty("dataMode").GetString() ?? "", ai.GetProperty("available").GetBoolean(), ai.GetProperty("model").GetString() ?? "");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    private static bool PortInUse(int port)
    {
        try
        {
            var listener = new TcpListener(System.Net.IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return false;
        }
        catch (SocketException) { return true; }
    }

    private static void OpenBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { Info($"Open {url} in your browser."); }
    }

    private static string Tail(string path, int lines)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return string.Join(Environment.NewLine, new StreamReader(stream).ReadToEnd().Split('\n').TakeLast(lines).Select(l => "    " + l.TrimEnd()));
        }
        catch (IOException) { return "    (log not readable)"; }
    }

    // A window of its own (double-clicked) closes on exit, so keep it open for reading.
    private static void PauseIfDoubleClicked()
    {
        if (Console.IsInputRedirected || GetConsoleProcessList(new uint[4], 4) > 1) return;
        Console.WriteLine();
        Console.Write("  Press any key to close.");
        Console.ReadKey(intercept: true);
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetConsoleProcessList(uint[] processList, uint count);

    private static void Title()
    {
        Console.WriteLine();
        Line("  AIWealthSimulator", ConsoleColor.Cyan);
        Line("  Educational mutual-fund simulator with a private local AI", ConsoleColor.DarkGray);
        Console.WriteLine();
    }

    private static void Step(int n, string what) => Line($"  [{n}/3] {what}", ConsoleColor.White);
    private static void Ok(string text) => Line("      ✓ " + text, ConsoleColor.Green);
    private static void Warn(string text) => Line("      ! " + text, ConsoleColor.Yellow);
    private static void Info(string text) => Line("        " + text, ConsoleColor.Gray);

    private static void Line(string text, ConsoleColor color)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine(text);
        Console.ForegroundColor = previous;
    }
}
