# ADR-010: A set-up command, and macOS packages from the same launcher

## Status
Accepted. Extends [ADR-007](ADR-007-one-exe-launcher-and-demo-data.md).

## Date
2026-09-28

## Context
The owner asked for an exe and a macOS file that both set up and run the project. Before this, the Windows exe only
ran it. Set-up meant running the SQL scripts in SSMS and `LocalAI\setup-ai.ps1` by hand, and there was nothing for a Mac.
On macOS:
- SQL Server doesn't run natively, and there is no Windows Ollama engine.
- Programs built on Windows carry no Unix permissions and no code signature.
- Apple silicon refuses to run a program with no signature at all.

## Decision
- **One launcher for both.** `Launcher/` builds for `win-x64`, `osx-arm64` and `osx-x64`. Only the platform
  details differ:
  - process clean-up: a Windows job object, or on macOS killing its children on exit, Ctrl+C and SIGHUP;
  - the server's file name;
  - where the AI engine comes from: `LocalAI\runtime\ollama.exe` on Windows; on macOS `LocalAI/runtime-macos/ollama`
    (downloaded by set-up), or an Ollama already installed. Either way it runs as a separate instance on port 11535
    with this project's model folder.
- **`--setup`**, safe to run again:
  1. It runs the server with `--setup-database` (`Data/DatabaseSetup.cs`). If SQL Server answers and
     `AIWealthSimulatorDB` doesn't exist, the SQL scripts create it. An existing database is never changed. With no
     SQL Server, the app uses the demo data, and set-up says so.
  2. On macOS, it offers to download Ollama 0.34.3 for macOS, the same version as the Windows engine, about 160 MB.
  3. It offers to download and build the two AIWealth Advisor models, about 6.6 GB. Nothing is downloaded without a
     yes, either typed or passed as `--yes`.
- **Packages.** `build-exe.ps1` builds:
  - `dist\` for Windows, with `Setup AIWealthSimulator.cmd`;
  - `dist-macos\AIWealthSimulator-macos-<arch>.tar.gz` for each Mac chip.

  Each Mac package holds the launcher, the self-contained server, the Modelfiles, a readme and two double-click files,
  `Setup AIWealthSimulator.command` and `Start AIWealthSimulator.command`. `Launcher/macos/package.py` writes the
  archive with the right permissions. On first run, `prepare-mac.sh` clears the download quarantine and ad-hoc signs
  the two programs for that Mac.

## Alternatives considered
- **A signed and notarised `.app`.** The best experience on a Mac, but it needs an Apple Developer account
  (99 USD a year) and a Mac to build on. Rejected for now. The `.command` files give the same double-click start,
  once the user has right-clicked Open the first time.
- **Framework-dependent macOS builds (install .NET first).** Much smaller packages, but a student would have to
  install .NET 10 first. Rejected: a double-click start was the requirement.
- **Shell-script set-up per platform** (`setup-ai.ps1` plus a new `setup-ai.sh`). Two copies of the same steps.
  Rejected in favour of one `--setup` in C#. `setup-ai.ps1` stays for developers.
- **Installing SQL Server from set-up (winget).** It needs admin rights and a large download, and it failed earlier on
  this PC. Rejected. Set-up explains how to install it, and the demo data covers everything.

## Consequences
- The same commands work everywhere: `AIWealthSimulator --setup | --status | --stop`.
- The macOS packages are built and checked on Windows:
  - both programs are 64-bit Mach-O files for the right chip;
  - the executables have permission 0755;
  - the scripts have Unix line endings and pass `bash -n`.

  They have not been run on a Mac yet. The first run on a Mac is a manual test case (TC-127).
- The packages are about 60 MB each, compressed, and are committed alongside `dist\`.
