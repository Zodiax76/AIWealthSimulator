@echo off
rem Stops AI Wealth Simulator: the launcher window, the web server and the local AI started from this folder.
rem Other copies of the app and any other Ollama on this PC are left alone.
"%~dp0AIWealthSimulator.exe" --stop %*
pause
