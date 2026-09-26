<#
  Builds AIWealthSimulator.exe, the double-click launcher, into dist\.

    dist\AIWealthSimulator.exe   the launcher (single file, about 15 MB, no .NET install needed)
    dist\server\                 the web server, self-contained (MVC is not trim-safe, so it stays a folder)

  The launcher finds AIWealth Advisor in LocalAI\ next to dist\ (or up to three folders above), so
  run LocalAI\setup-ai.ps1 once first if you want the AI co-pilot; without it the app runs in Rules mode.

    .\build-exe.ps1            build
    .\build-exe.ps1 -SkipTests build without running the tests first
#>
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'

function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }
function Run([string]$what, [string[]]$dotnetArgs) {
    & dotnet @dotnetArgs
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)." }
}

# A running copy locks its files; stop it (only this folder's copy) before replacing them.
$launcher = Join-Path $dist 'AIWealthSimulator.exe'
if (Test-Path $launcher) {
    Step 'Stopping a running copy from dist\'
    & $launcher --stop | Out-Null
}

if (-not $SkipTests) {
    Step 'Tests'
    Run 'Tests' @('test', (Join-Path $root 'Tests\AIWealthSimulator.Tests'), '--nologo', '-v', 'q')
}

Step 'Web server -> dist\server'
if (Test-Path (Join-Path $dist 'server')) { Remove-Item (Join-Path $dist 'server') -Recurse -Force }
Run 'Server publish' @('publish', (Join-Path $root 'AIWealthSimulator.csproj'), '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', '-o', (Join-Path $dist 'server'), '--nologo', '-v', 'q', '-p:DebugType=none')
# Development settings point at LocalDB and only apply in Development; leave them out of the build.
Remove-Item (Join-Path $dist 'server\appsettings.Development.json') -ErrorAction SilentlyContinue

Step 'Launcher -> dist\AIWealthSimulator.exe'
Run 'Launcher publish' @('publish', (Join-Path $root 'Launcher\AIWealthSimulator.Launcher.csproj'), '-c', 'Release',
    '-o', $dist, '--nologo', '-v', 'q')

$exe = Get-Item $launcher
$serverMb = [math]::Round(((Get-ChildItem (Join-Path $dist 'server') -Recurse | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "`nBuilt $($exe.FullName) ($([math]::Round($exe.Length / 1MB, 1)) MB) and dist\server ($serverMb MB)." -ForegroundColor Green
if (-not (Test-Path (Join-Path $root 'LocalAI\runtime\ollama.exe'))) {
    Write-Host 'AIWealth Advisor is not installed yet; run LocalAI\setup-ai.ps1 for the AI co-pilot.' -ForegroundColor Yellow
}
Write-Host 'Double-click dist\AIWealthSimulator.exe to start.'
