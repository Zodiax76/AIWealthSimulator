namespace AIWealthSimulator.Launcher;

public enum LauncherCommand { Start, Stop, Status, Help }

public sealed record LauncherOptions(LauncherCommand Command, int Port, bool OpenBrowser)
{
    public const int DefaultPort = 5080;

    public const string Usage = """
        AIWealthSimulator.exe              start the local AI and the server, then open the browser
        AIWealthSimulator.exe --status     show what is running
        AIWealthSimulator.exe --stop       stop the server and the local AI started from this folder
        Options:  --port <1024-65535>  (default 5080)   --no-browser
        """;

    public static LauncherOptions Parse(string[] args)
    {
        var command = LauncherCommand.Start;
        var port = DefaultPort;
        var browser = true;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--stop": command = LauncherCommand.Stop; break;
                case "--status": command = LauncherCommand.Status; break;
                case "--help" or "-h" or "/?": command = LauncherCommand.Help; break;
                case "--no-browser": browser = false; break;
                case "--port":
                    if (i + 1 >= args.Length || !int.TryParse(args[++i], out port) || port is < 1024 or > 65535)
                        throw new ArgumentException("--port needs a number from 1024 to 65535.");
                    break;
                default: throw new ArgumentException($"Unknown option '{args[i]}'.");
            }
        }
        return new LauncherOptions(command, port, browser);
    }
}
