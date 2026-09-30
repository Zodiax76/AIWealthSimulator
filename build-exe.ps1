<#
  Builds the double-click launcher and the web server for Windows and macOS.

    dist\AIWealthSimulator.exe            Windows launcher (single file, about 11 MB, no .NET install needed)
    dist\Setup AIWealthSimulator.cmd      Windows one-time set-up (database and local AI)
    dist\Stop AIWealthSimulator.cmd       Windows: stop the app (launcher window, server and local AI)
    dist\server\                          Windows web server, self-contained
    dist-macos\AIWealthSimulator-macos-arm64.tar.gz   macOS package for Apple silicon Macs
    dist-macos\AIWealthSimulator-macos-x64.tar.gz     macOS package for Intel Macs

  Each macOS package holds the launcher, the server, the LocalAI Modelfiles and three double-click files:
  "Setup AIWealthSimulator.command", "Start AIWealthSimulator.command" and "Stop AIWealthSimulator.command" (see Launcher\macos\README-macOS.txt).
  The server is self-contained and not trimmed (MVC is not trim-safe), so it stays a folder.

  On Windows the launcher finds AIWealth Advisor in LocalAI\ next to dist\ (or up to three folders above).
  "Setup AIWealthSimulator" downloads its models once; without them the co-pilot uses mock mode.

    .\build-exe.ps1              build everything (runs the tests first)
    .\build-exe.ps1 -SkipTests   build without running the tests
    .\build-exe.ps1 -SkipMacOS   Windows only

  The macOS packages are made with Python (Launcher\macos\package.py), which keeps the Unix file permissions.
#>
param([switch]$SkipTests, [switch]$SkipMacOS)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$distMac = Join-Path $root 'dist-macos'
$launcherProject = Join-Path $root 'Launcher\AIWealthSimulator.Launcher.csproj'
$serverProject = Join-Path $root 'AIWealthSimulator.csproj'

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Run([string]$what, [string[]]$dotnetArgs) {
    & dotnet @dotnetArgs
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}
function PublishServer([string]$rid, [string]$out) {
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    Run "Server publish ($rid)" @('publish', $serverProject, '-c', 'Release', '-r', $rid, '--self-contained', 'true',
        '-o', $out, '--nologo', '-v', 'q', '-p:DebugType=none')
    # Development settings only apply in Development; leave them out of the build.
    Remove-Item (Join-Path $out 'appsettings.Development.json') -ErrorAction SilentlyContinue
}

# A running copy locks its files; stop it (only this folder's copy) before replacing them.
$launcher = Join-Path $dist 'AIWealthSimulator.exe'
if (Test-Path $launcher) {
    Step 'Stopping a running copy from dist\'
    & $launcher --stop | Out-Null
    # --stop ends the server and AI it started; the launcher window itself must close too, or its exe stays locked.
    Get-Process AIWealthSimulator -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $launcher } | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

if (-not $SkipTests) {
    Step 'Tests'
    Run 'Tests' @('test', (Join-Path $root 'Tests\AIWealthSimulator.Tests'), '--nologo', '-v', 'q')
}

# ---------------- Windows ----------------
Step 'Windows: web server -> dist\server'
PublishServer 'win-x64' (Join-Path $dist 'server')

Step 'Windows: launcher -> dist\AIWealthSimulator.exe'
Run 'Launcher publish (win-x64)' @('publish', $launcherProject, '-c', 'Release', '-r', 'win-x64', '-o', $dist, '--nologo', '-v', 'q')
Set-Content -Path (Join-Path $dist 'Setup AIWealthSimulator.cmd') -Encoding ascii -Value @(
    '@echo off',
    'rem One-time set-up for AI Wealth Simulator, safe to run again: creates the SQL Server database if SQL Server',
    'rem is installed and the database is not there yet, and downloads the local AI models (it asks first).',
    '"%~dp0AIWealthSimulator.exe" --setup %*',
    'pause')
Set-Content -Path (Join-Path $dist 'Stop AIWealthSimulator.cmd') -Encoding ascii -Value @(
    '@echo off',
    'rem Stops AI Wealth Simulator: the launcher window, the web server and the local AI started from this folder.',
    'rem Other copies of the app and any other Ollama on this PC are left alone.',
    '"%~dp0AIWealthSimulator.exe" --stop %*',
    'pause')

$exe = Get-Item $launcher
$serverMb = [math]::Round(((Get-ChildItem (Join-Path $dist 'server') -Recurse | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "Built $($exe.FullName) ($([math]::Round($exe.Length / 1MB, 1)) MB) and dist\server ($serverMb MB)." -ForegroundColor Green

# ---------------- macOS ----------------
if (-not $SkipMacOS) {
    New-Item -ItemType Directory -Force $distMac | Out-Null
    foreach ($arch in 'arm64', 'x64') {
        $rid = "osx-$arch"
        $name = "AIWealthSimulator-macos-$arch"
        $pkg = Join-Path $distMac $name
        Step "macOS ($arch): $name.tar.gz"
        if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
        PublishServer $rid (Join-Path $pkg 'server')
        Run "Launcher publish ($rid)" @('publish', $launcherProject, '-c', 'Release', '-r', $rid, '-o', $pkg, '--nologo', '-v', 'q')
        New-Item -ItemType Directory -Force (Join-Path $pkg 'LocalAI') | Out-Null
        Copy-Item (Join-Path $root 'LocalAI\Modelfile.3b'), (Join-Path $root 'LocalAI\Modelfile.7b'), (Join-Path $root 'LocalAI\README.md') (Join-Path $pkg 'LocalAI')
        Copy-Item (Join-Path $root 'Launcher\macos\*.command'), (Join-Path $root 'Launcher\macos\prepare-mac.sh'), (Join-Path $root 'Launcher\macos\README-macOS.txt') $pkg
        & python (Join-Path $root 'Launcher\macos\package.py') $pkg (Join-Path $distMac "$name.tar.gz")
        if ($LASTEXITCODE -ne 0) { throw "Packing $name failed." }
        Remove-Item $pkg -Recurse -Force   # only the .tar.gz is kept
    }
}

Write-Host "`nDouble-click dist\AIWealthSimulator.exe to start (and dist\Setup AIWealthSimulator.cmd once to set up)." -ForegroundColor Green
if (-not $SkipMacOS) { Write-Host 'On a Mac: unpack dist-macos\AIWealthSimulator-macos-<arm64|x64>.tar.gz and read README-macOS.txt.' }
