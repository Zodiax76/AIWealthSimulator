# GitHub guide

How this project was put on GitHub, and how to get it running on another PC. This project's repository is
`https://github.com/Zodiax76/AIWealthSimulator` (private). The same steps work for any repository name.

> Never type your GitHub password or a personal access token into a chat, a document or a commit. Git asks for sign-in
> itself, in a browser window, the first time you push.

## 1. What you need

| Tool | Why | Get it |
|---|---|---|
| Git for Windows | Version control, and Git Credential Manager for signing in | `winget install Git.Git` or git-scm.com |
| A GitHub account | Hosts the repository | github.com |
| .NET 10 SDK | Builds and runs the app | `winget install Microsoft.DotNet.SDK.10` |
| SQL Server Express + SSMS | The database (optional: the app has built-in demo data) | See [SETUP-SSMS.md](SETUP-SSMS.md) |

Check Git is installed and tell it who you are (this name and email go into every commit):

```powershell
git --version
git config --global user.name  "Your Name"
git config --global user.email "you@example.com"
```

## 2. Put the local project under Git

In the project folder (the one with `AIWealthSimulator.slnx`):

```powershell
git init -b main
git status
```

`.gitignore` is already in the repository. It keeps build output (`bin/`, `obj/`), uploaded files (`App_Data/`), the
local AI's downloaded models and logs, and editor settings out of Git. Read it once so you know what is left out.

Make the first commit:

```powershell
git add .
git commit -m "First version of AI Wealth Simulator"
```

## 3. Create the repository on GitHub

1. Sign in to github.com and click **New** (or go to github.com/new).
2. Repository name: `AIWealthSimulator`. Choose **Private**.
3. Leave **Add a README**, **.gitignore** and **licence** unticked, because the project already has them. Ticking them
   creates a commit on GitHub that your local repository doesn't have, and the first push is refused.
4. Click **Create repository**. GitHub shows the repository's URL, for example
   `https://github.com/<your-user>/AIWealthSimulator.git`.

## 4. Connect and push

```powershell
git remote add origin https://github.com/<your-user>/AIWealthSimulator.git
git push -u origin main
```

The first push opens a browser window from Git Credential Manager. Sign in to GitHub there and approve. Git remembers
this, so later pushes don't ask again. `-u` links your local `main` to GitHub's, so afterwards `git push` and
`git pull` are enough.

**Check it worked:** refresh the repository page on GitHub. You should see the folders and the README. From the terminal:

```powershell
git status          # "Your branch is up to date with 'origin/main'"
git log --oneline -3
git ls-remote origin
```

Only say a push worked after one of these checks shows it.

## 5. Everyday work

```powershell
git switch -c my-change        # a branch for a piece of work
# ...edit, build, run the tests...
dotnet test AIWealthSimulator.slnx
git add -A
git commit -m "Add the SIP report filter"
git push -u origin my-change
```

Then merge the branch into `main`, on GitHub as a pull request or locally:

```powershell
git switch main
git merge my-change
git push
```

This project was built on a branch called `college-brief`, with `main` holding the version before the brief (0.3.0).

## 6. Clone and run on another PC

```powershell
git clone https://github.com/<your-user>/AIWealthSimulator.git
cd AIWealthSimulator
dotnet build AIWealthSimulator.slnx      # restores NuGet packages and builds
dotnet test  AIWealthSimulator.slnx      # optional: 378 tests
dotnet run                               # starts the site; open the URL it prints
```

Without SQL Server, the app starts on its built-in demo data and says so on every page. That is enough to demo it.

To use SQL Server, recreate the database first. Either:
- run `SQL Scripts\01` to `05` in SSMS, in order, or
- restore `Database\AIWealthSimulatorDB.bak`.

[SETUP-SSMS.md](SETUP-SSMS.md) has both, step by step. If the other PC's SQL Server isn't called `.\SQLEXPRESS`, set the
connection string without editing files:

```powershell
dotnet user-secrets set "ConnectionStrings:WealthDb" "Server=<server>;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
```

The local AI's engine is in Git, but its models aren't (they're several GB). On the new PC, run `.\LocalAI\setup-ai.ps1`
once to download them. Without them, the assistant uses Rules mode, which still answers the common questions from
the same tools.

## 7. What must never go into Git

| Never commit | Why | This project |
|---|---|---|
| Passwords, API keys, tokens | Anyone with access to the repository could use them | None. The connection string uses Windows authentication, so it has no password. The AI needs no key |
| Real personal data | Privacy law, and the brief forbids it | All data is synthetic |
| Production connection strings | They point at real systems | There is no production system |
| Build output (`bin/`, `obj/`) | Rebuilt from source, and large | Ignored by `.gitignore` |

Two things are committed on purpose, at the owner's request, because the repository is private:
- the database backup `Database/AIWealthSimulatorDB.bak`, which holds only the synthetic seed data;
- the built `dist/` folder, so the exe runs straight after cloning.

If a secret is ever committed by mistake, deleting it in a new commit isn't enough: it stays in the history. Change the
secret first, then remove it from the history.

## 8. Common problems

| Problem | Fix |
|---|---|
| `rejected ... fetch first` on the first push | The GitHub repository has a commit yours doesn't (a README ticked at creation). Run `git pull --rebase origin main`, then push again |
| `remote origin already exists` | `git remote set-url origin <url>` |
| The browser sign-in doesn't appear | Update Git for Windows (it includes Git Credential Manager), or run `gh auth login` if you use the GitHub CLI |
| `Permission denied` / `Repository not found` | You're signed in as a different GitHub account, or the repository is private and you weren't invited |
| Line-ending warnings (`LF will be replaced by CRLF`) | Harmless. `.gitattributes` fixes the line endings of the files that need them (for example `.bat` files) |
