# Stops AIWealth Advisor. Only processes started from this folder's engine are stopped,
# so any other Ollama on the PC keeps running.
. "$PSScriptRoot\ai-env.ps1"

$ours = Get-CimInstance Win32_Process -Filter "Name = 'ollama.exe'" | Where-Object { $_.ExecutablePath -eq $AiExe }
if (-not $ours) { Write-Host "AIWealth Advisor is not running."; return }
$ours | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Remove-Item $AiPidFile -ErrorAction SilentlyContinue
Write-Host "Stopped AIWealth Advisor ($(@($ours).Count) process(es))."
