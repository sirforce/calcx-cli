#!/usr/bin/env bash
# Finish a release drafted by the Release workflow:
#   1. sign and notarize the macOS binaries built by CI (eng/sign-macos.sh)
#   2. replace them on the draft release and refresh SHA256SUMS.txt
#   3. publish the release
#   4. render the Homebrew formula and winget manifests, and push the formula to the tap
#
#   eng/finish-release.sh <version> [notary-profile]
set -euo pipefail

version="${1:?usage: eng/finish-release.sh <version> [notary-profile]}"
profile="${2:-calc-notary}"
tag="v$version"
repo="${CALC_REPO:-sirforce/calc-cli}"
tap="${CALC_TAP:-sirforce/homebrew-tap}"
root="$(cd "$(dirname "$0")/.." && pwd)"
assets="$root/dist/assets"
packages="$root/dist/packages"

[[ "$(gh release view "$tag" --repo "$repo" --json isDraft -q .isDraft)" == "true" ]] \
  || { echo "$tag is not a draft release on $repo; nothing to finish." >&2; exit 1; }

rm -rf "$assets" && mkdir -p "$assets"
gh release download "$tag" --repo "$repo" --dir "$assets" --pattern "calc-*"

"$root/eng/sign-macos.sh" "$version" "$assets" "$profile"

cp "$root"/dist/release/calc-"$version"-osx-*.tar.gz "$assets/"
(cd "$assets" && shasum -a 256 calc-* > SHA256SUMS.txt && cat SHA256SUMS.txt)
gh release upload "$tag" --repo "$repo" --clobber \
  "$assets/calc-$version-osx-arm64.tar.gz" "$assets/calc-$version-osx-x64.tar.gz" "$assets/SHA256SUMS.txt"
gh release edit "$tag" --repo "$repo" --draft=false --latest
echo "Published https://github.com/$repo/releases/tag/$tag"

rm -rf "$packages"
python3 "$root/eng/render-packaging.py" --version "$version" --sums "$assets/SHA256SUMS.txt" --out "$packages"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
gh repo clone "$tap" "$work/tap" -- --quiet
mkdir -p "$work/tap/Formula"
cp "$packages/homebrew/calc-cli.rb" "$work/tap/Formula/calc-cli.rb"
git -C "$work/tap" add Formula/calc-cli.rb
if git -C "$work/tap" diff --cached --quiet; then
  echo "Homebrew formula unchanged."
else
  git -C "$work/tap" commit --quiet -m "calc-cli $version"
  git -C "$work/tap" push --quiet
  echo "Updated $tap: brew install ${tap%%/*}/${tap#*/homebrew-}/calc-cli"
fi
echo "winget manifests for manual submission: $packages/winget"
