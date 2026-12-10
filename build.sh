#!/bin/sh
# Packages the PowerShell app and its macOS interop source for a GitHub release.
set -eu
cd "$(dirname "$0")"

if [ "$#" -ne 0 ]; then
    printf '\n  nospeaker: ./build.sh packages the PowerShell source; it does not sign or notarize a binary.\n\n' >&2
    exit 1
fi

if ! command -v pwsh >/dev/null 2>&1; then
    printf '\n  nospeaker: PowerShell 7.4 or newer is required to build the package.\n' >&2
    printf '  Install it from https://learn.microsoft.com/powershell/scripting/install/installing-powershell\n\n' >&2
    exit 1
fi

pwsh -NoLogo -NoProfile -File ./nospeaker.ps1 --check
mkdir -p dist
rm -f dist/nospeaker.zip
zip -q -X -j dist/nospeaker.zip nospeaker nospeaker.ps1 NoSpeaker.Native.cs
printf 'created dist/nospeaker.zip; attach it to the GitHub release\n'
