#!/bin/bash
# AI Wealth Simulator for macOS: one-time set-up, safe to run again.
# It downloads the local AI (the Ollama engine, then the models: about 6.8 GB in all) after asking you first.
# SQL Server doesn't run on macOS itself, so the app uses its built-in demo data, which needs no set-up.
cd "$(dirname "$0")" || exit 1
source ./prepare-mac.sh
./AIWealthSimulator --setup "$@"
echo
read -r -p "Press Return to close this window."
