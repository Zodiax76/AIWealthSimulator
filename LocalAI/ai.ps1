# Runs an Ollama command against AIWealth Advisor only, e.g.  .\ai.ps1 list   or   .\ai.ps1 ps
. "$PSScriptRoot\ai-env.ps1"
& $AiExe @args
