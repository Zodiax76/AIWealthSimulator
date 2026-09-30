#!/bin/bash
# AI Wealth Simulator for macOS: double-click to stop it.
# Stops only what this folder started (the Start window, the web server and the local AI); another Ollama is left alone.
cd "$(dirname "$0")" || exit 1
source ./prepare-mac.sh
./AIWealthSimulator --stop "$@"
echo
read -r -p "Press Return to close this window."
