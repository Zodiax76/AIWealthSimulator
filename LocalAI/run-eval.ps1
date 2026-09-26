# Runs the full 80-question evaluation for each model, one after another, and logs progress.
#   .\LocalAI\run-eval.ps1                         both models
#   .\LocalAI\run-eval.ps1 -Models aiwealth-advisor:3b
param([string[]]$Models = @("aiwealth-advisor:3b", "aiwealth-advisor:7b"))
. "$PSScriptRoot\ai-env.ps1"
& "$PSScriptRoot\start-ai.ps1"

$project = Join-Path $AiRoot "..\Tests\AIWealthSimulator.Eval"
$log = Join-Path $AiLogs "eval.log"
dotnet build $project 2>&1 | Out-Null
foreach ($m in $Models) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    "=== $m started $(Get-Date -Format s)" | Tee-Object -FilePath $log -Append
    dotnet run --project $project --no-build -- --model $m 2>&1 | Tee-Object -FilePath $log -Append
    "=== $m finished in $([math]::Round($sw.Elapsed.TotalMinutes, 1)) min" | Tee-Object -FilePath $log -Append
}
