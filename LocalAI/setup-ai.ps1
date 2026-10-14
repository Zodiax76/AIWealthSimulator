# One-time setup: downloads the base models into this folder and builds the two
# AIWealth Advisor models from the Modelfiles. Re-running only rebuilds what changed.
param([switch]$SkipSevenB)
. "$PSScriptRoot\ai-env.ps1"
& "$PSScriptRoot\start-ai.ps1"

$builds = @(@{ Base = "qwen2.5:3b"; Name = "aiwealth-advisor:3b"; File = "Modelfile.3b" })
if (-not $SkipSevenB) { $builds += @{ Base = "qwen2.5:7b"; Name = "aiwealth-advisor:7b"; File = "Modelfile.7b" } }

foreach ($b in $builds) {
    Write-Host "Downloading base model $($b.Base) into $AiModels ..."
    & $AiExe pull $b.Base
    if ($LASTEXITCODE -ne 0) { throw "Download of $($b.Base) failed." }
    Write-Host "Building $($b.Name) ..."
    & $AiExe create $b.Name -f (Join-Path $AiRoot $b.File)
    if ($LASTEXITCODE -ne 0) { throw "Build of $($b.Name) failed." }
}

# The knowledge base's embedding model (Rag:EmbeddingModel, about 270 MB). Without it, retrieval falls back to BM25 only.
Write-Host "Downloading the embedding model nomic-embed-text ..."
& $AiExe pull nomic-embed-text
if ($LASTEXITCODE -ne 0) { throw "Download of nomic-embed-text failed." }
& $AiExe list
