# Adds a fine-tuned GGUF (from finetune\finetune_aiwealth_advisor.ipynb) to AIWealth Advisor as
# aiwealth-advisor:3b-ft, then evaluates it on the same 80 questions so it can be compared fairly.
#   .\LocalAI\install-finetuned.ps1 -Gguf C:\Downloads\unsloth.Q4_K_M.gguf
param([Parameter(Mandatory)][string]$Gguf, [switch]$SkipEval)
. "$PSScriptRoot\ai-env.ps1"
& "$PSScriptRoot\start-ai.ps1"

if (-not (Test-Path $Gguf)) { throw "GGUF file not found: $Gguf" }
$dir = Join-Path $AiRoot "models\finetuned"
New-Item -ItemType Directory -Force $dir | Out-Null
$target = Join-Path $dir "aiwealth-advisor-ft.gguf"
Copy-Item $Gguf $target -Force

# Same prompt template and settings as the base model, so tool calls work the same way.
$template = Get-Content (Join-Path $AiRoot "finetune\qwen2.5-tools.template") -Raw
$modelfile = @"
FROM $target
TEMPLATE """$template"""
PARAMETER temperature 0.2
PARAMETER top_p 0.9
PARAMETER repeat_penalty 1.05
PARAMETER num_ctx 8192
PARAMETER stop "<|im_end|>"
PARAMETER stop "<|endoftext|>"
"@
$mf = Join-Path $dir "Modelfile.ft"
Set-Content -Path $mf -Value $modelfile -Encoding utf8
& $AiExe create "aiwealth-advisor:3b-ft" -f $mf
if ($LASTEXITCODE -ne 0) { throw "Could not build aiwealth-advisor:3b-ft." }

if (-not $SkipEval) { & "$PSScriptRoot\run-eval.ps1" -Models "aiwealth-advisor:3b-ft" }
Write-Host "Compare docs\ai-eval\aiwealth-advisor-3b-ft.md with docs\ai-eval\aiwealth-advisor-3b.md."
Write-Host "Switch only if it scores better: set LocalAi:Model to aiwealth-advisor:3b-ft in appsettings.json."
