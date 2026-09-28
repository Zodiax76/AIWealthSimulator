namespace AIWealthSimulator.Launcher;

public enum LauncherCommand { Start, Setup, Stop, Status, Help }

public sealed record LauncherOptions(LauncherCommand Command, int Port, bool OpenBrowser, bool AssumeYes = false, bool SkipAi = false)
{
    public const int DefaultPort = 5080;

    public const string Usage = """
        AIWealthSimulator              start the local AI and the server, then open the browser
        AIWealthSimulator --setup      one-time set-up: create the SQL Server database (if SQL Server is there)
                                       and download the local AI models (asks first: about 6.6 GB)
        AIWealthSimulator --status     show what is running
        AIWealthSimulator --stop       stop the server and the local AI started from this folder
        Options:  --port <1024-65535>  (default 5080)   --no-browser
                  --yes (set-up without asking)   --skip-ai (set up the database only)
        """;

    public static LauncherOptions Parse(string[] args)
    {
        var command = LauncherCommand.Start;
        var port = DefaultPort;
        bool browser = true, yes = false, skipAi = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--setup": command = LauncherCommand.Setup; break;
                case "--stop": command = LauncherCommand.Stop; break;
                case "--status": command = LauncherCommand.Status; break;
                case "--help" or "-h" or "/?": command = LauncherCommand.Help; break;
                case "--no-browser": browser = false; break;
                case "--yes" or "-y": yes = true; break;
                case "--skip-ai": skipAi = true; break;
                case "--port":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out port) || port is < 1024 or > 65535)
                        throw new ArgumentException("--port needs a number from 1024 to 65535.");
                    break;
                default: throw new ArgumentException($"Unknown option '{args[i]}'.");
            }
        }
        return new LauncherOptions(command, port, browser, yes, skipAi);
    }
}
