# Starts AIWealth Advisor in the background. Safe to run twice.
. "$PSScriptRoot\ai-env.ps1"

if (Test-AiServer) { Write-Host "AIWealth Advisor is already running at $AiUrl"; return }
if (-not (Test-Path $AiExe)) { throw "Engine not found at $AiExe. See LocalAI\README.md." }

New-Item -ItemType Directory -Force $AiLogs, $AiModels | Out-Null
$p = Start-Process -FilePath $AiExe -ArgumentList "serve" -WindowStyle Hidden -PassThru `
    -RedirectStandardOutput (Join-Path $AiLogs "server.out.log") -RedirectStandardError (Join-Path $AiLogs "server.log")
Set-Content -Path $AiPidFile -Value $p.Id

for ($i = 0; $i -lt 60; $i++) {
    if (Test-AiServer) { Write-Host "AIWealth Advisor started at $AiUrl (process $($p.Id))"; return }
    Start-Sleep -Milliseconds 500
}
throw "AIWealth Advisor did not start within 30 seconds. See $AiLogs\server.log"
