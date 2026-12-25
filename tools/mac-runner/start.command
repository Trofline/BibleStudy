#!/bin/bash
# Registers this Mac as a runner and starts it with every login. Made by prepare.sh; double-click it in the separate standard account of
# the runner. It asks for the token of the GitHub page (valid for an hour) and stores it nowhere.
set -eu
HERE="$(cd "$(dirname "$0")" && pwd)"
URL="https://github.com/Trofline/BibleStudy"
RUNNER="$HOME/actions-runner"
stop() { echo; echo "STOP: $1"; exit 1; }
[ "$(id -u)" -ne 0 ] || stop "please without sudo."
if id -Gn | tr ' ' '\n' | grep -qx admin; then stop "this account is an administrator. Please use the separate standard account."; fi
[ -r "$HERE/runner.tar.gz" ] && [ -r "$HERE/guard.sh" ] || stop "files are missing, run prepare.sh first."
[ ! -O "$HERE/guard.sh" ] && [ ! -w "$HERE/guard.sh" ] && [ ! -w "$HERE" ] || stop "this account could change the lock (guard.sh). Run prepare.sh in the everyday account."

mkdir -p "$RUNNER"; cd "$RUNNER"
[ -x ./config.sh ] || tar xzf "$HERE/runner.tar.gz"
# the lock first: the runner never runs without it
touch .env; grep -v '^ACTIONS_RUNNER_HOOK_JOB_STARTED=' .env > .env.new || true
echo "ACTIONS_RUNNER_HOOK_JOB_STARTED=$HERE/guard.sh" >> .env.new; mv .env.new .env

if [ ! -f .runner ]; then
  echo "Open $URL/settings/actions/runners/new and copy the token, or the whole line with config.sh."
  printf 'Paste it here (it stays invisible) and press Enter: '
  read -rs LINE; echo
  TOKEN="$(printf '%s\n' "$LINE" | sed -E 's/.*--token[ =]+//; s/[[:space:]].*$//')"; unset LINE
  case "$TOKEN" in ""|*[!A-Z0-9]*) stop "that is not a runner token." ;; esac
  ./config.sh --unattended --url "$URL" --token "$TOKEN" --name "$(scutil --get LocalHostName 2>/dev/null || hostname -s)" --replace
  unset TOKEN
fi
if [ -f .service ]; then ./svc.sh stop || true; ./svc.sh uninstall || true; fi
./svc.sh install; ./svc.sh start
echo; echo "DONE. The runner is locked to the owner's own work. Leave this account logged in; you can switch to your own."
