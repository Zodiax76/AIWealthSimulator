# ADR-007: A one-exe launcher, with built-in demo data when SQL Server isn't there

## Status
Accepted. Later changes: the demo store now implements seven repository interfaces over the new schema (ADR-008), seed parity is checked by `SqlSeedTests`, and `dist\` is committed at the owner's request.

## Date
2026-09-26

## Context
The project owner asked for an exe that runs the server, like the NetSentry project's. Starting the app took four steps: install SQL Server, run four scripts, start the local AI, then `dotnet run`. A PC without SQL Server couldn't run it at all. The owner chose built-in demo data, with SQL Server optional.

## Decision
- **Data mode:** `Data:Mode` is `Auto` (default), `Sql` or `Demo`.
  - `Auto` tries the `WealthDb` connection for 3 seconds at startup. If it connects, the app uses SQL Server; if not, it uses demo data.
  - Demo data is `DemoDataStore`, one thread-safe in-memory store behind all five repository interfaces. It is seeded with the same people, funds, holdings and goals as `03_SeedDemoData.sql`, and applies the same rules the SQL constraints and stored procedures enforce: unique email and PAN, the redemption snap, and a review that only changes a submitted application.
  - Every page shows a banner in demo mode, because changes are lost when the server stops.
- **Launcher:** `Launcher/` builds `AIWealthSimulator.exe`, a self-contained single-file exe like NetSentry's beacon, so it needs no .NET install. It:
  1. starts AIWealth Advisor from `LocalAI\runtime\` if it isn't running, reusing one that is;
  2. starts the published server (`server\AIWealthSimulator.exe`) on `http://127.0.0.1:5080`;
  3. waits for `/health`, reads `/health/details` and prints the data mode and AI status;
  4. opens the browser.
  
  Everything it starts goes in a Windows job object with kill-on-close, so closing the window, Ctrl+C or a crash stops those processes and nothing is left running. It never stops what it didn't start.
- **Local-only hosting:** the launcher sets `Hosting:LocalOnly=true`. The server listens only on `127.0.0.1`, over plain http, so HSTS and HTTPS redirection are off, and the auth cookie follows the request scheme. Other hosting keeps the Secure-only cookie and HSTS.
- **Build:** `build-exe.ps1` runs the tests, then publishes into `dist\` (git-ignored). The server is self-contained but not trimmed, because MVC and Razor rely on reflection; only the launcher is trimmed.

## Alternatives considered
- **Bundle SQL Server LocalDB.** Real SQL everywhere, but it's a separate installer needing admin rights, and it isn't redistributable inside an exe. Rejected.
- **SQLite for demo mode.** It's still SQL, but the scripts and stored procedures are T-SQL, so a second dialect would have to be maintained. The in-memory store reuses the tested `InMemoryDb` approach instead.
- **A single-file exe for the server too.** Razor views, static files and trimming don't mix well, and the result would be about 125 MB either way. The two-part layout keeps the launcher small and the server folder easy to inspect.
- **A .bat file, like `start-netsentry.bat`.** Simpler, but it can't reliably clean up child processes when its window closes.

## Consequences
- The app runs on any Windows 10/11 x64 PC with no .NET, SQL Server or setup. The AI co-pilot still needs `LocalAI\setup-ai.ps1` once, and the app falls back to Rules mode without it.
- Demo data resets whenever the server restarts. That suits demos, and the banner makes it clear.
- `DemoDataStore` has to be kept in step with `03_SeedDemoData.sql` and the SQL rules. `DemoDataTests` pins the seed figures, the logins, purchases and redemptions, unique PANs and parallel registrations.
- `dist\` is about 136 MB: an 11 MB launcher and a 125 MB server.
