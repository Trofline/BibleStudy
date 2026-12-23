#!/bin/bash
# Lays everything for the runner into /Users/Shared/mac-runner: GitHub's runner program (checked against the checksum of its release),
# the lock and "start.command". Run it in your everyday account, without sudo. That account then owns the lock, so a job in the
# account of the runner cannot change it. Nothing is registered or started here.
set -euo pipefail
HERE="$(cd "$(dirname "$0")" && pwd)"
DEST="${DEST:-/Users/Shared/mac-runner}"
[ "$(uname -s)" = Darwin ] || { echo "This is for the Mac."; exit 1; }
[ "$(id -u)" -ne 0 ] || { echo "Please run this without sudo."; exit 1; }
case "$(uname -m)" in x86_64) ARCH=x64 ;; *) echo "The checks send only Intel Macs their jobs."; exit 1 ;; esac
[ -x /usr/bin/jq ] || { echo "/usr/bin/jq is missing (it comes with macOS 15 and later)."; exit 1; }

mkdir -p "$DEST"; chmod 755 "$DEST"
[ -O "$DEST" ] || { echo "$DEST belongs to another account."; exit 1; }
REL="$(curl -fsSL https://api.github.com/repos/actions/runner/releases/latest)"
ASSET="$(printf '%s' "$REL" | /usr/bin/jq -c --arg a "$ARCH" '.assets[] | select(.name | test("^actions-runner-osx-" + $a + "-[0-9.]+\\.tar\\.gz$"))')"
URL="$(printf '%s' "$ASSET" | /usr/bin/jq -r .browser_download_url)"
SUM="$(printf '%s' "$ASSET" | /usr/bin/jq -r '.digest // ""' | sed 's/^sha256://')"
[ ${#SUM} -eq 64 ] || { echo "The release names no checksum, stopping."; exit 1; }
curl -fL --progress-bar -o "$DEST/runner.tar.gz.new" "$URL"
echo "$SUM  $DEST/runner.tar.gz.new" | shasum -a 256 -c - || { rm -f "$DEST/runner.tar.gz.new"; echo "Wrong checksum, stopping."; exit 1; }
mv -f "$DEST/runner.tar.gz.new" "$DEST/runner.tar.gz"; chmod 644 "$DEST/runner.tar.gz"
install -m 755 "$HERE/guard.sh" "$DEST/guard.sh"
install -m 755 "$HERE/start.command" "$DEST/start.command"
echo "Ready in $DEST ($(basename "$URL"))."
