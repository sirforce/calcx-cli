#!/usr/bin/env bash
# Finish a release drafted by the Release workflow:
#   1. verify every asset on the draft: its build provenance attestation (built by this repo's release
#      workflow) and its checksum in CI-SHA256SUMS.txt — nothing unverified is ever signed
#   2. sign and notarize the macOS binaries (eng/sign-macos.sh) and replace them on the draft
#   3. refresh SHA256SUMS.txt (every file) and publish the release
#   4. render the Homebrew formula and winget manifests, and push the formula to the tap
#
#   eng/finish-release.sh <version> [notary-profile]
set -euo pipefail

version="${1:?usage: eng/finish-release.sh <version> [notary-profile]}"
profile="${2:-calcx-notary}"
tag="v$version"
repo="${CALCX_REPO:-sirforce/calcx-cli}"
tap="${CALCX_TAP:-sirforce/homebrew-tap}"
root="$(cd "$(dirname "$0")/.." && pwd)"
assets="$root/dist/assets"
packages="$root/dist/packages"

[[ "$(gh release view "$tag" --repo "$repo" --json isDraft -q .isDraft)" == "true" ]] \
  || { echo "$tag is not a draft release on $repo; nothing to finish." >&2; exit 1; }

rm -rf "$assets" && mkdir -p "$assets"
gh release download "$tag" --repo "$repo" --dir "$assets"

echo "Verifying assets against CI checksums and provenance attestations…"
(cd "$assets" && shasum -a 256 -c CI-SHA256SUMS.txt)
# The draft must hold exactly what CI built: every asset listed in CI-SHA256SUMS.txt, and nothing else.
expected="$(cd "$assets" && { awk '{print $2}' CI-SHA256SUMS.txt | sed 's/^\*//'; echo CI-SHA256SUMS.txt; echo SHA256SUMS.txt; } | sort -u)"
actual="$(cd "$assets" && ls -1 | sort -u)"
[[ "$expected" == "$actual" ]] \
  || { echo "The draft's assets don't match CI-SHA256SUMS.txt:" >&2; diff <(echo "$expected") <(echo "$actual") >&2; exit 1; }
for file in $(awk '{print $2}' "$assets/CI-SHA256SUMS.txt" | sed 's/^\*//'); do
  [[ "$file" == SHA256SUMS.txt ]] && continue
  # Built by this repository's release workflow, from this tag, on a GitHub-hosted runner.
  gh attestation verify "$assets/$file" --repo "$repo" \
    --signer-workflow "$repo/.github/workflows/release.yml" \
    --source-ref "refs/tags/$tag" --deny-self-hosted-runners >/dev/null
  echo "  attested: $file"
done

"$root/eng/sign-macos.sh" "$version" "$assets" "$profile"

cp "$root"/dist/release/calcx-"$version"-osx-*.tar.gz "$assets/"
(cd "$assets" && shasum -a 256 calcx-* *.nupkg CI-SHA256SUMS.txt > SHA256SUMS.txt && cat SHA256SUMS.txt)
gh release upload "$tag" --repo "$repo" --clobber \
  "$assets/calcx-$version-osx-arm64.tar.gz" "$assets/calcx-$version-osx-x64.tar.gz" "$assets/SHA256SUMS.txt"
# The release notes come from docs/release-notes/<tag>.md when there is one (GitHub's generated notes otherwise).
notes="$root/docs/release-notes/$tag.md"
if [[ -f "$notes" ]]; then
  gh release edit "$tag" --repo "$repo" --notes-file "$notes"
fi
gh release edit "$tag" --repo "$repo" --draft=false --latest
echo "Published https://github.com/$repo/releases/tag/$tag"

rm -rf "$packages"
python3 "$root/eng/render-packaging.py" --version "$version" --sums "$assets/SHA256SUMS.txt" --out "$packages"

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
gh repo clone "$tap" "$work/tap" -- --quiet
mkdir -p "$work/tap/Formula"
cp "$packages/homebrew/calcx-cli.rb" "$work/tap/Formula/calcx-cli.rb"
git -C "$work/tap" add Formula/calcx-cli.rb
if git -C "$work/tap" diff --cached --quiet; then
  echo "Homebrew formula unchanged."
else
  git -C "$work/tap" commit --quiet -m "calcx-cli $version"
  git -C "$work/tap" push --quiet
  echo "Updated $tap: brew install ${tap%%/*}/${tap#*/homebrew-}/calcx-cli"
fi
echo "winget manifests for manual submission: $packages/winget"
