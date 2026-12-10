#!/bin/sh
# Downloads the latest PowerShell-based nospeaker release and plays it.
#
#   curl -fsSL a90.com/nospeaker | sh
#
# It installs three files in ~/.local/bin. Remove nospeaker, nospeaker.ps1 and
# NoSpeaker.Native.cs to uninstall.
set -e

fail() {
    printf '\n  nospeaker: %s\n\n' "$1" >&2
    exit 1
}

[ "$(uname -s)" = "Darwin" ] || fail "this runs on macOS only (it plays through a Mac's trackpad)."
command -v pwsh >/dev/null 2>&1 || fail "PowerShell 7.4 or newer is required. Install it from:

    https://learn.microsoft.com/powershell/scripting/install/installing-powershell
"

url="https://github.com/os6/nospeaker/releases/latest/download/nospeaker.zip"
dest="$HOME/.local/bin"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

echo "downloading nospeaker…"
curl -fsSL "$url" -o "$tmp/nospeaker.zip" \
    || fail "the download failed. Check your connection, or get it from github.com/os6/nospeaker/releases"
unzip -q "$tmp/nospeaker.zip" -d "$tmp" \
    || fail "the downloaded package couldn't be unpacked. Get it from github.com/os6/nospeaker/releases"
[ -f "$tmp/nospeaker" ] && [ -f "$tmp/nospeaker.ps1" ] && [ -f "$tmp/NoSpeaker.Native.cs" ] \
    || fail "the downloaded package is incomplete. Get it from github.com/os6/nospeaker/releases"
mkdir -p "$dest"
install -m 755 "$tmp/nospeaker" "$dest/nospeaker"
install -m 644 "$tmp/nospeaker.ps1" "$dest/nospeaker.ps1"
install -m 644 "$tmp/NoSpeaker.Native.cs" "$dest/NoSpeaker.Native.cs"
echo "installed ~/.local/bin/nospeaker and its PowerShell support files"

# Piped into sh, stdin is the script itself, so give the show the keyboard back.
"$dest/nospeaker" "$@" </dev/tty
