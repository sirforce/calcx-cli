#!/usr/bin/env bash
# Sign and notarize the macOS binaries that the Release workflow built, and repackage them.
#
#   eng/sign-macos.sh <version> <assets-dir> [notary-profile]
#
# <assets-dir> holds calc-<version>-osx-{arm64,x64}.tar.gz downloaded from the draft release. The CI-built
# binaries are re-signed rather than rebuilt, so the published bytes are exactly what CI tested.
#
# Needs a "Developer ID Application" certificate in the keychain and a notarytool profile (default name
# "calc-notary") created once with:
#   xcrun notarytool store-credentials calc-notary --apple-id <you@example.com> --team-id <TEAMID>
# Set CALC_SIGN_IDENTITY to pick a certificate when more than one Developer ID is installed.
# Output: dist/release/calc-<version>-osx-{arm64,x64}.tar.gz
set -euo pipefail

version="${1:?usage: eng/sign-macos.sh <version> <assets-dir> [notary-profile]}"
assets="${2:?usage: eng/sign-macos.sh <version> <assets-dir> [notary-profile]}"
profile="${3:-calc-notary}"
root="$(cd "$(dirname "$0")/.." && pwd)"
entitlements="$root/packaging/macos/calc.entitlements"
out="$root/dist/release"
identity="${CALC_SIGN_IDENTITY:-$(security find-identity -v -p codesigning | sed -n 's/.*"\(Developer ID Application: .*\)"/\1/p' | head -1)}"
[[ -n "$identity" ]] || { echo "No Developer ID Application certificate found." >&2; exit 1; }
echo "Signing as: $identity"

mkdir -p "$out"
for rid in osx-arm64 osx-x64; do
  work="$root/dist/sign/$rid"
  rm -rf "$work" && mkdir -p "$work"
  tar -xzf "$assets/calc-$version-$rid.tar.gz" -C "$work"

  # Node's binary carries Apple's signature for Node; the injected app needs ours, with the hardened runtime.
  codesign --remove-signature "$work/calc" 2>/dev/null || true
  codesign --force --timestamp --options runtime --entitlements "$entitlements" --sign "$identity" "$work/calc"
  codesign --verify --strict --verbose=2 "$work/calc"

  # notarytool takes a zip; the ticket is looked up online for a bare binary (stapling only works for
  # .app, .pkg and .dmg).
  ditto -c -k "$work/calc" "$work/calc.zip"
  xcrun notarytool submit "$work/calc.zip" --keychain-profile "$profile" --wait
  rm "$work/calc.zip"

  tar -czf "$out/calc-$version-$rid.tar.gz" -C "$work" calc -C "$root" README.md LICENSE
  echo "Packaged $out/calc-$version-$rid.tar.gz"
done
