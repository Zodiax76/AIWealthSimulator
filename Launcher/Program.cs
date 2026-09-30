using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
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
                LauncherCommand.Setup => await SetupAsync(options, dir),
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
            ?? throw new LauncherException(ServerMissing(dir));
        var siteUrl = $"http://127.0.0.1:{options.Port}";
        using var job = new ChildProcessJob();
        List<Process> started = [];

        // 1. AIWealth Advisor, its own private instance.
        Step(1, 3, "Local AI (AIWealth Advisor)");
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
        else Warn($"not installed yet: {SetupHint}. Until then the co-pilot uses mock mode.");

        if (await ModelsAsync() is { } models)
        {
            // The app's default is 7B (it scored 72.5% against 3B's 61.2% on the evaluation).
            if (models.Contains("aiwealth-advisor:7b")) Ok("model aiwealth-advisor:7b ready" + (models.Contains("aiwealth-advisor:3b") ? " (3B also installed)" : ""));
            else if (models.Contains("aiwealth-advisor:3b")) Warn($"model aiwealth-advisor:7b missing (only 3B is installed): {SetupHint}, or set LocalAi:Model to aiwealth-advisor:3b.");
            else Warn($"model aiwealth-advisor:7b missing: {SetupHint}.");
        }

        // 2. The web server, on this PC only.
        Step(2, 3, "Web server");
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
        Step(3, 3, "Checks");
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
            else Warn("AI co-pilot: mock mode (AIWealth Advisor not available)");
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

    // ---------------- set-up ----------------

    private static string SetupHint => OperatingSystem.IsWindows()
        ? "run \"Setup AIWealthSimulator\" (AIWealthSimulator.exe --setup) once"
        : "run \"Setup AIWealthSimulator.command\" once";

    private static string ServerMissing(string dir) =>
        $"Server files not found: expected server{Path.DirectorySeparatorChar}{AppLayout.ServerFileName(OperatingSystem.IsWindows())} in {dir}. Build them with build-exe.ps1.";

    /// <summary>The two AIWealth Advisor models, 7B (the default) first. Sizes are the base models' downloads.</summary>
    private static readonly (string Base, string Name, string File, double Gb)[] AiModels =
        [("qwen2.5:7b", "aiwealth-advisor:7b", "Modelfile.7b", 4.7), ("qwen2.5:3b", "aiwealth-advisor:3b", "Modelfile.3b", 1.9)];

    /// <summary>
    /// One-time set-up, safe to run again: (1) create the SQL Server database if SQL Server is there and the database
    /// isn't; (2) get the local AI engine (macOS) and models. Downloads are asked about first unless --yes is given.
    /// </summary>
    private static async Task<int> SetupAsync(LauncherOptions options, string dir)
    {
        Title();
        var serverExe = AppLayout.FindServer(dir) ?? throw new LauncherException(ServerMissing(dir));

        Step(1, 2, "Database");
        var (code, output) = await RunCapturedAsync(serverExe, "--setup-database", Path.GetDirectoryName(serverExe)!, TimeSpan.FromMinutes(5));
        var message = string.Join(" ", output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        if (code == 4)
        {
            Warn(message);
            if (Ask(options, "Rebuild the database from the SQL scripts now? It resets it to the demo data."))
            {
                (code, output) = await RunCapturedAsync(serverExe, "--setup-database --rebuild", Path.GetDirectoryName(serverExe)!, TimeSpan.FromMinutes(5));
                message = string.Join(" ", output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
            }
            else code = -2;
        }
        if (code == -2) Info("left as it is. Until it is rebuilt, the app uses its built-in demo data.");
        else if (code == 0) Ok(message);
        else if (code == 3)
        {
            Ok(message);
            Info(OperatingSystem.IsWindows()
                ? "To use SQL Server instead, install SQL Server Express and run set-up again (docs/college/SETUP-SSMS.md)."
                : "SQL Server doesn't run on macOS itself, and the demo data works fully. To use SQL Server, run it in Docker and set ConnectionStrings__WealthDb.");
        }
        else Warn($"database set-up failed (exit code {code}): {message}");

        Step(2, 2, "Local AI (AIWealth Advisor)");
        if (options.SkipAi) Info("skipped (--skip-ai). Until the models are installed the co-pilot uses mock mode.");
        else await SetupAiAsync(options, dir);

        Console.WriteLine();
        Line($"  Set-up finished. Start the app with {(OperatingSystem.IsWindows() ? "AIWealthSimulator.exe" : "\"Start AIWealthSimulator.command\"")}.", ConsoleColor.Green);
        PauseIfDoubleClicked();
        return 0;
    }

    private static async Task SetupAiAsync(LauncherOptions options, string dir)
    {
        if (AppLayout.FindLocalAiRoot(dir) is not { } root)
        {
            Warn("the LocalAI folder was not found next to the app, so the co-pilot will use mock mode.");
            return;
        }
        var ai = AppLayout.FindLocalAi(dir);
        if (ai is null && !OperatingSystem.IsWindows())
        {
            if (!Ask(options, "Download the AI engine (Ollama for macOS, about 160 MB) into LocalAI/runtime-macos?"))
            {
                Info("skipped. The co-pilot will use mock mode.");
                return;
            }
            if (!await DownloadMacEngineAsync(root)) return;
            ai = AppLayout.FindLocalAi(dir);
        }
        if (ai is null)
        {
            Warn($"engine not found at {AppLayout.WindowsEngine(root)} (it comes with the project from GitHub). The co-pilot will use mock mode.");
            return;
        }
        Ok($"engine {ai.Engine}");

        using var job = new ChildProcessJob();   // stops the engine again if set-up started it
        if (!await AnswersAsync(AppLayout.LocalAiUrl + "/api/version"))
        {
            Directory.CreateDirectory(ai.Logs);
            Directory.CreateDirectory(ai.Models);
            var engine = StartLogged(ai.Engine, "serve", Path.GetDirectoryName(ai.Engine)!, AppLayout.LocalAiEnvironment(ai), Path.Combine(ai.Logs, "server.log"));
            job.Add(engine);
            if (!await WaitForAsync(AppLayout.LocalAiUrl + "/api/version", TimeSpan.FromSeconds(30), engine))
            {
                Warn($"the engine did not start; see {Path.Combine(ai.Logs, "server.log")}.");
                return;
            }
        }

        var installed = await ModelsAsync() ?? [];
        var missing = AiModels.Where(m => !installed.Contains(m.Name)).ToList();
        if (missing.Count == 0)
        {
            Ok("models aiwealth-advisor:7b and aiwealth-advisor:3b are already installed");
            return;
        }
        if (!Ask(options, $"Download and build {string.Join(" and ", missing.Select(m => m.Name))} (about {missing.Sum(m => m.Gb):0.#} GB, into {ai.Models})?"))
        {
            Info("skipped. Run set-up again any time; until then the co-pilot uses mock mode.");
            return;
        }
        foreach (var m in missing)
        {
            Info($"downloading {m.Base} ...");
            if (await RunVisibleAsync(ai.Engine, ["pull", m.Base], ai) != 0) { Warn($"the download of {m.Base} failed. Run set-up again to carry on."); return; }
            Info($"building {m.Name} from {m.File} ...");
            if (await RunVisibleAsync(ai.Engine, ["create", m.Name, "-f", Path.Combine(ai.Root, m.File)], ai) != 0) { Warn($"building {m.Name} failed."); return; }
            Ok($"{m.Name} ready");
        }
    }

    /// <summary>Downloads Ollama for macOS into LocalAI/runtime-macos and unpacks it (the archive keeps the file modes and library links).</summary>
    private static async Task<bool> DownloadMacEngineAsync(string root)
    {
        var target = Path.Combine(root, "runtime-macos");
        var archive = Path.Combine(target, "ollama-darwin.tgz");
        try
        {
            Directory.CreateDirectory(target);
            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using (var response = await http.GetAsync(AppLayout.MacEngineDownload, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var file = File.Create(archive);
                var buffer = new byte[1 << 16];
                long done = 0, nextReport = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0 && done >= nextReport) { Info($"{done * 100 / total}% of {total / 1_000_000} MB"); nextReport += total / 5; }
                }
            }
            await using (var gz = new GZipStream(File.OpenRead(archive), CompressionMode.Decompress))
                await TarFile.ExtractToDirectoryAsync(gz, target, overwriteFiles: true);
            File.Delete(archive);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(AppLayout.MacEngine(root), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            Ok("engine downloaded");
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Warn($"the engine download failed ({ex.Message}). Check the internet connection and run set-up again.");
            return false;
        }
    }

    /// <summary>Asks a yes/no question; the default is no. --yes answers yes, and with no keyboard (redirected input) the answer is no.</summary>
    private static bool Ask(LauncherOptions options, string question)
    {
        if (options.AssumeYes) { Info(question + " yes (--yes)"); return true; }
        if (Console.IsInputRedirected) { Info(question + " no (nobody to ask; use --yes)"); return false; }
        Line($"      ? {question} [y/N] ", ConsoleColor.White, newLine: false);
        return Console.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes";
    }

    /// <summary>Runs the engine's command line in this window (so its download progress shows), against our own instance.</summary>
    private static async Task<int> RunVisibleAsync(string exe, string[] arguments, LocalAiLayout ai)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = ai.Root };
        foreach (var a in arguments) psi.ArgumentList.Add(a);
        foreach (var (k, v) in AppLayout.LocalAiEnvironment(ai)) psi.Environment[k] = v;
        using var p = Process.Start(psi) ?? throw new LauncherException($"Could not start {exe}.");
        await p.WaitForExitAsync();
        return p.ExitCode;
    }

    private static async Task<(int Code, string Output)> RunCapturedAsync(string exe, string arguments, string workingDir, TimeSpan limit)
    {
        var psi = new ProcessStartInfo(exe, arguments) { WorkingDirectory = workingDir, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        using var p = Process.Start(psi) ?? throw new LauncherException($"Could not start {exe}.");
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(limit);
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { p.Kill(entireProcessTree: true); return (-1, "timed out"); }
        return (p.ExitCode, (await stdout) + (await stderr));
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
            Console.WriteLine($"  AI co-pilot  {(details.AiAvailable ? details.AiModel : "mock mode")}");
        }
        PauseIfDoubleClicked();
        return 0;
    }

    /// <summary>
    /// Stops only this folder's copy: its launcher windows first (so they don't report the server as crashed), then the
    /// server and LocalAI engine they or anything else started from here. Other copies and other Ollamas are left alone.
    /// </summary>
    private static int Stop(string dir)
    {
        Title();
        var launchers = new[] { Environment.ProcessPath }.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var targets = new[] { AppLayout.FindServer(dir), AppLayout.FindLocalAi(dir)?.Engine }.OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var windows = StopProcesses(["AIWealthSimulator"], launchers);
        var stopped = StopProcesses(["AIWealthSimulator", "ollama"], targets);
        // Closing a launcher window also ends what it started, so those don't show up in "stopped".
        var parts = new List<string>();
        if (windows > 0) parts.Add($"closed {windows} launcher window(s) and what they started");
        if (stopped > 0) parts.Add($"stopped {stopped} other process(es) from this folder");
        Console.WriteLine(parts.Count == 0 ? "  Nothing from this folder was running." : $"  AIWealthSimulator stopped: {string.Join("; ", parts)}.");
        PauseIfDoubleClicked();
        return 0;
    }

    private static int StopProcesses(string[] names, HashSet<string> paths)
    {
        var stopped = 0;
        foreach (var p in names.SelectMany(Process.GetProcessesByName))
        {
            try
            {
                if (p.Id != Environment.ProcessId && p.MainModule?.FileName is { } path && paths.Contains(path))
                {
                    p.Kill(entireProcessTree: true);
                    p.WaitForExit(5000);
                    stopped++;
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { /* not ours, or already gone */ }
        }
        return stopped;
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
        log.WriteLine($"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} started by the AIWealthSimulator launcher ====");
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
    // (On macOS the .command files run in Terminal, which stays open by itself.)
    private static void PauseIfDoubleClicked()
    {
        if (!OperatingSystem.IsWindows() || Console.IsInputRedirected || GetConsoleProcessList(new uint[4], 4) > 1) return;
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

    private static void Step(int n, int of, string what) => Line($"  [{n}/{of}] {what}", ConsoleColor.White);
    private static void Ok(string text) => Line("      ✓ " + text, ConsoleColor.Green);
    private static void Warn(string text) => Line("      ! " + text, ConsoleColor.Yellow);
    private static void Info(string text) => Line("        " + text, ConsoleColor.Gray);

    private static void Line(string text, ConsoleColor color, bool newLine = true)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        if (newLine) Console.WriteLine(text); else Console.Write(text);
        Console.ForegroundColor = previous;
    }
}
