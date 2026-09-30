AI Wealth Simulator for macOS
=============================

An educational mutual-fund simulator. It runs entirely on this Mac: no real investments, payments or KYC.

Which package?
  AIWealthSimulator-macos-arm64   Macs with Apple silicon (M1, M2, M3, M4 ...). Apple menu > About This Mac says "Chip: Apple ...".
  AIWealthSimulator-macos-x64     Macs with an Intel processor ("Processor: Intel ...").
Nothing else needs installing: .NET is built in.

1. Unpack
   Double-click the .tar.gz file. Finder makes a folder next to it. Move the folder wherever you like
   (for example into Documents). Keep everything in it together.

2. Set up (once, optional)
   Right-click "Setup AIWealthSimulator.command" and choose Open, then Open again.
   (Right-click is needed the first time only, because the files aren't from the App Store.)
   It offers to download the local AI: the Ollama engine (about 160 MB) and two models (about 6.6 GB).
   Say no, or skip set-up entirely, and the AI assistant uses its built-in mock mode instead.
   The AI needs a Mac with at least 8 GB of memory; 16 GB is better.

3. Start
   Double-click "Start AIWealthSimulator.command" (right-click > Open the first time).
   A Terminal window opens, starts everything and opens http://127.0.0.1:5080 in your browser.
   Keep the Terminal window open while you use the app. Close it, or press Ctrl+C, to stop.

4. Stop
   Double-click "Stop AIWealthSimulator.command" (right-click > Open the first time). It closes the Start
   window and stops the web server and the local AI that this folder started. Another Ollama is left alone.

Sign in with:
  Client:  demo@aiwealth.local   / Demo@1234   (Client Login)
  Admin:   admin@aiwealth.local  / Admin@123   (Admin Login)

Data
  SQL Server doesn't run on macOS itself, so the app uses its built-in demo data: the same people and
  portfolios as the SQL scripts. Everything works; changes last until the app stops.
  To use a real SQL Server instead (for example SQL Server in Docker), start the app from Terminal with
    ConnectionStrings__WealthDb="Server=localhost,1433;Database=AIWealthSimulatorDB;User ID=sa;Password=...;TrustServerCertificate=True" ./AIWealthSimulator
  after creating the database with the scripts in server/SQL Scripts.

Commands (in Terminal, inside this folder)
  ./AIWealthSimulator            start
  ./AIWealthSimulator --setup    set up (add --yes to skip the questions)
  ./AIWealthSimulator --status   what is running
  ./AIWealthSimulator --stop     stop what this folder started
  ./AIWealthSimulator --port 5081 --no-browser

If macOS says the file "can't be opened" or "is damaged"
  Open Terminal, drag this folder onto it after typing  cd  and a space, press Return, then run:
    xattr -dr com.apple.quarantine . && codesign --force --sign - AIWealthSimulator server/AIWealthSimulator
  and double-click the .command file again.

The local AI runs as its own private Ollama instance on port 11535 with its models inside this folder
(LocalAI/models). If you already use Ollama, it is left alone.
