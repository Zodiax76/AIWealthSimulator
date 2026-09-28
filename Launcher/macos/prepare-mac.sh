# Sourced by the two .command files. The first time only, it lets macOS run the programs in this folder:
#   - it removes the "downloaded from the internet" quarantine flag from this folder, and
#   - it signs the launcher and the server for this Mac only (an "ad hoc" signature, which Apple Silicon
#     needs before it runs any program; a build made on a Mac gets the same signature automatically).
# Nothing is installed anywhere else, and no password is needed.
if [ ! -f .prepared ]; then
  echo "Preparing AI Wealth Simulator for this Mac (first run only)..."
  xattr -dr com.apple.quarantine . 2>/dev/null
  chmod +x AIWealthSimulator server/AIWealthSimulator ./*.command 2>/dev/null
  for program in AIWealthSimulator server/AIWealthSimulator; do
    codesign --force --sign - "$program" >/dev/null 2>&1 || echo "  (could not sign $program; if macOS refuses to run it, see README-macOS.txt)"
  done
  touch .prepared
fi
