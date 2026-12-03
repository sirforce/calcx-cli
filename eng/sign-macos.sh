#!/usr/bin/env bash
# Sign and notarize the macOS binaries that the Release workflow built, and repackage them.
#
#   eng/sign-macos.sh <version> <assets-dir> [notary-profile]
#
# <assets-dir> holds calcx-<version>-osx-{arm64,x64}.tar.gz, already verified by eng/finish-release.sh. The
# CI-built binaries are re-signed rather than rebuilt, so the published bytes are exactly what CI tested.
# calcx is a Native AOT executable (no JIT), so the hardened runtime needs no entitlements.
#
# Needs a "Developer ID Application" certificate in the keychain and a notarytool profile (default name
# "calcx-notary") created once with:
#   xcrun notarytool store-credentials calcx-notary --apple-id <you@example.com> --team-id <TEAMID>
# Set CALCX_SIGN_IDENTITY to pick a certificate when more than one Developer ID is installed.
# Output: dist/release/calcx-<version>-osx-{arm64,x64}.tar.gz
set -euo pipefail

version="${1:?usage: eng/sign-macos.sh <version> <assets-dir> [notary-profile]}"
assets="${2:?usage: eng/sign-macos.sh <version> <assets-dir> [notary-profile]}"
profile="${3:-calcx-notary}"
root="$(cd "$(dirname "$0")/.." && pwd)"
out="$root/dist/release"
identity="${CALCX_SIGN_IDENTITY:-$(security find-identity -v -p codesigning | sed -n 's/.*"\(Developer ID Application: .*\)"/\1/p' | head -1)}"
[[ -n "$identity" ]] || { echo "No Developer ID Application certificate found." >&2; exit 1; }
echo "Signing as: $identity"

mkdir -p "$out"
for rid in osx-arm64 osx-x64; do
  work="$root/dist/sign/$rid"
  rm -rf "$work" && mkdir -p "$work"
  tar -xzf "$assets/calcx-$version-$rid.tar.gz" -C "$work"

  codesign --force --timestamp --options runtime --sign "$identity" "$work/calcx"
  codesign --verify --strict --verbose=2 "$work/calcx"

  # notarytool takes a zip; the ticket is looked up online for a bare binary (stapling only works for
  # .app, .pkg and .dmg).
  ditto -c -k "$work/calcx" "$work/calcx.zip"
  xcrun notarytool submit "$work/calcx.zip" --keychain-profile "$profile" --wait
  rm "$work/calcx.zip"

  # Repackage the attested archive's own files (README.md, LICENSE), not the local checkout's.
  tar -czf "$out/calcx-$version-$rid.tar.gz" -C "$work" calcx README.md LICENSE
  echo "Packaged $out/calcx-$version-$rid.tar.gz"
done
