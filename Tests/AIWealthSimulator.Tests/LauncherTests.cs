using AIWealthSimulator.Launcher;

namespace AIWealthSimulator.Tests;

public class LauncherTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("aiw-launcher-").FullName;

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private string Touch(params string[] parts)
    {
        var path = Path.Combine([_root, .. parts]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void With_no_arguments_it_starts_everything_on_the_default_port_and_opens_the_browser()
    {
        var o = LauncherOptions.Parse([]);

        Assert.Equal(LauncherCommand.Start, o.Command);
        Assert.Equal(5080, o.Port);
        Assert.True(o.OpenBrowser);
    }

    [Theory]
    [InlineData("--stop", LauncherCommand.Stop)]
    [InlineData("--status", LauncherCommand.Status)]
    [InlineData("--help", LauncherCommand.Help)]
    [InlineData("-h", LauncherCommand.Help)]
    public void Commands_are_recognised(string arg, LauncherCommand expected)
    {
        Assert.Equal(expected, LauncherOptions.Parse([arg]).Command);
    }

    [Fact]
    public void Setup_asks_before_big_downloads_unless_told_yes_and_can_skip_the_AI()
    {
        var plain = LauncherOptions.Parse(["--setup"]);
        var unattended = LauncherOptions.Parse(["--setup", "--yes", "--skip-ai"]);

        Assert.Equal(LauncherCommand.Setup, plain.Command);
        Assert.False(plain.AssumeYes);
        Assert.False(plain.SkipAi);
        Assert.True(unattended.AssumeYes);
        Assert.True(unattended.SkipAi);
    }

    [Fact]
    public void On_macOS_the_server_has_no_exe_extension()
    {
        var server = Touch("pkg", "server", "AIWealthSimulator");

        Assert.Equal(server, AppLayout.FindServer(Path.Combine(_root, "pkg"), windows: false));
        Assert.Null(AppLayout.FindServer(Path.Combine(_root, "pkg"), windows: true));
    }

    [Fact]
    public void On_macOS_the_engine_comes_from_runtime_macos_or_an_installed_Ollama_with_this_projects_models()
    {
        Touch("pkg", "LocalAI", "Modelfile.7b");
        var installed = Touch("usr", "bin", "ollama");

        var none = AppLayout.FindLocalAi(Path.Combine(_root, "pkg"), windows: false, systemEngines: []);
        var system = AppLayout.FindLocalAi(Path.Combine(_root, "pkg"), windows: false, systemEngines: [installed]);
        var bundled = Touch("pkg", "LocalAI", "runtime-macos", "ollama");
        var own = AppLayout.FindLocalAi(Path.Combine(_root, "pkg"), windows: false, systemEngines: [installed]);

        Assert.Null(none);
        Assert.Equal(Path.Combine(_root, "pkg", "LocalAI"), AppLayout.FindLocalAiRoot(Path.Combine(_root, "pkg")));
        Assert.Equal(installed, system!.Engine);
        Assert.Equal(Path.Combine(_root, "pkg", "LocalAI", "models"), system.Models);   // never the installed Ollama's own models
        Assert.Equal(bundled, own!.Engine);
    }

    [Fact]
    public void The_macOS_engine_download_is_pinned_to_the_same_version_as_the_Windows_one()
    {
        Assert.Equal("https://github.com/ollama/ollama/releases/download/v0.34.3/ollama-darwin.tgz", AppLayout.MacEngineDownload);
    }

    [Fact]
    public void Every_macOS_double_click_file_is_packed_as_executable()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Launcher", "macos"))) dir = dir.Parent;
        var macos = Path.Combine(dir!.FullName, "Launcher", "macos");
        var packer = File.ReadAllText(Path.Combine(macos, "package.py"));

        var commands = Directory.GetFiles(macos, "*.command").Select(Path.GetFileName).ToList();

        Assert.Contains("Stop AIWealthSimulator.command", commands);
        Assert.All(commands, name => Assert.Contains($"\"{name}\"", packer));
    }

    [Fact]
    public void Port_and_browser_can_be_set()
    {
        var o = LauncherOptions.Parse(["--port", "6001", "--no-browser"]);

        Assert.Equal(6001, o.Port);
        Assert.False(o.OpenBrowser);
    }

    [Theory]
    [InlineData("--port", "80")]
    [InlineData("--port", "abc")]
    [InlineData("--frobnicate")]
    public void Bad_arguments_are_reported_rather_than_guessed(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => LauncherOptions.Parse(args));
    }

    [Fact]
    public void The_server_is_found_next_to_the_launcher()
    {
        var server = Touch("dist", "server", "AIWealthSimulator.exe");

        Assert.Equal(server, AppLayout.FindServer(Path.Combine(_root, "dist")));
        Assert.Null(AppLayout.FindServer(_root));
    }

    [Fact]
    public void The_local_AI_is_found_in_the_launcher_folder_or_a_parent()
    {
        var engine = Touch("LocalAI", "runtime", "ollama.exe");
        Directory.CreateDirectory(Path.Combine(_root, "dist"));

        var layout = AppLayout.FindLocalAi(Path.Combine(_root, "dist"));

        Assert.NotNull(layout);
        Assert.Equal(engine, layout.Engine);
        Assert.Equal(Path.Combine(_root, "LocalAI", "models"), layout.Models);
    }

    [Fact]
    public void No_local_AI_means_the_co_pilot_will_use_rules_mode()
    {
        Assert.Null(AppLayout.FindLocalAi(_root));
    }

    [Fact]
    public void The_local_AI_gets_its_own_port_models_and_origins_never_another_instances()
    {
        var env = AppLayout.LocalAiEnvironment(new LocalAiLayout(@"C:\x\LocalAI\runtime\ollama.exe", @"C:\x\LocalAI\models", @"C:\x\LocalAI\logs", @"C:\x\LocalAI"));

        Assert.Equal("127.0.0.1:11535", env["OLLAMA_HOST"]);
        Assert.Equal(@"C:\x\LocalAI\models", env["OLLAMA_MODELS"]);
        Assert.Equal("http://localhost:*,http://127.0.0.1:*", env["OLLAMA_ORIGINS"]);
    }

    [Fact]
    public void The_server_is_bound_to_this_PC_only_and_told_it_is_local()
    {
        var env = AppLayout.ServerEnvironment(5080);

        Assert.Equal("http://127.0.0.1:5080", env["ASPNETCORE_URLS"]);
        Assert.Equal("true", env["Hosting__LocalOnly"]);
        Assert.Equal("Production", env["ASPNETCORE_ENVIRONMENT"]);
        Assert.Equal("http://127.0.0.1:11535", env["LocalAi__BaseUrl"]);
    }
}
