# Shared settings for AIWealth Advisor, the private local AI for AIWealthSimulator.
# It runs its own Ollama engine on its own port with its own model folder, so it never
# touches any other Ollama installation on this PC (for example the netsentry one on 11434).

$script:AiRoot    = $PSScriptRoot
$script:AiPort    = 11535
$script:AiUrl     = "http://127.0.0.1:$AiPort"
$script:AiExe     = Join-Path $AiRoot "runtime\ollama.exe"
$script:AiModels  = Join-Path $AiRoot "models"
$script:AiLogs    = Join-Path $AiRoot "logs"
$script:AiPidFile = Join-Path $AiLogs "server.pid"

# Set for this PowerShell session only; nothing is written to user or system settings.
$env:OLLAMA_HOST              = "127.0.0.1:$AiPort"
$env:OLLAMA_MODELS            = $AiModels
$env:OLLAMA_KEEP_ALIVE        = "30m"    # keep the model in memory between questions
$env:OLLAMA_NUM_PARALLEL      = "1"      # one request at a time: best latency on a 4-core CPU
$env:OLLAMA_MAX_LOADED_MODELS = "2"      # a chat model and the embedder together, so RAG doesn't reload a model per question
# Browser pages allowed to call the AI: only pages served from this PC (the web app serves the
# dashboard at /demo/arthya). Not "*": that would let any website you visit use the model.
$env:OLLAMA_ORIGINS           = "http://localhost:*,http://127.0.0.1:*"

function Test-AiServer {
    try { Invoke-RestMethod "$AiUrl/api/version" -TimeoutSec 2 | Out-Null; return $true } catch { return $false }
}
