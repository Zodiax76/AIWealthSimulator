#!/bin/bash
# AI Wealth Simulator for macOS: double-click to start.
# Keep this window open while you use the app; close it (or press Ctrl+C) to stop the server and the local AI.
cd "$(dirname "$0")" || exit 1
source ./prepare-mac.sh
./AIWealthSimulator "$@"
