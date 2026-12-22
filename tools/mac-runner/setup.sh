#!/bin/bash
# Puts the lock (guard.sh) in front of an already configured GitHub runner and starts it with every login. See README.md.
# Run it in the Mac account made for the runner, never with sudo. It holds and asks for no token.
set -eu
RUNNER="${1:-$HOME/actions-runner}"
HERE="$(cd "$(dirname "$0")" && pwd)"
[ "$(uname -s)" = Darwin ] || { echo "This is for the Mac."; exit 1; }
[ "$(id -u)" -ne 0 ] || { echo "Please run this without sudo."; exit 1; }
if id -Gn | tr ' ' '\n' | grep -qx admin; then echo "This account is an administrator. Please use the separate standard account for the runner."; exit 1; fi
[ -f "$RUNNER/.runner" ] || { echo "No configured runner in $RUNNER. Do the steps of the GitHub page first."; exit 1; }
[ -x /usr/bin/jq ] || { echo "/usr/bin/jq is missing (it comes with macOS 15 and later)."; exit 1; }

mkdir -p "$HOME/runner-guard"
install -m 555 "$HERE/guard.sh" "$HOME/runner-guard/guard.sh"
touch "$RUNNER/.env"
grep -v '^ACTIONS_RUNNER_HOOK_JOB_STARTED=' "$RUNNER/.env" > "$RUNNER/.env.new" || true
echo "ACTIONS_RUNNER_HOOK_JOB_STARTED=$HOME/runner-guard/guard.sh" >> "$RUNNER/.env.new"
mv "$RUNNER/.env.new" "$RUNNER/.env"

cd "$RUNNER"
[ -f .service ] && { ./svc.sh stop || true; ./svc.sh uninstall || true; }
./svc.sh install
./svc.sh start
./svc.sh status
echo "Done. The runner is locked to the owner's own work and starts when this account logs in."
