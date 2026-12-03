# Releasing

Releases are cut from `main` by tagging. Signing the macOS binaries needs the maintainer's Developer ID
certificate, so the last step runs on a Mac.

## One-time setup

On the signing Mac:

1. A **Developer ID Application** certificate in the login keychain (`security find-identity -v -p codesigning`).
2. A notarization profile stored in the keychain, using an
   [app-specific password](https://support.apple.com/102654) for your Apple ID:

   ```sh
   xcrun notarytool store-credentials calc-notary --apple-id <you@example.com> --team-id <TEAMID>
   ```
3. The GitHub CLI signed in with access to this repo and the tap (`gh auth status`).

For npm (optional):

4. On npmjs.com, add a [trusted publisher](https://docs.npmjs.com/trusted-publishers) for `@sirforce/calc-cli`:
   repository `sirforce/calc-cli`, workflow `release.yml`. Then set the repository variable `NPM_PUBLISH` to
   `true`. No npm token is stored anywhere.

## Cutting a release

1. Update `CHANGELOG.md` and `version` in `package.json` (`npm version 2.1.0 --no-git-tag-version`), and merge
   to `main`.
2. Tag and push: `git tag v2.1.0 && git push origin v2.1.0`.
   The **Release** workflow checks the tag against `package.json`. It then builds and smoke-tests a standalone
   binary on each of the six platforms, attests their provenance, packs (and, if enabled, publishes) the npm
   package, and creates a **draft** GitHub release.
3. When the workflow is green, on the Mac:

   ```sh
   eng/finish-release.sh 2.1.0
   ```

   This downloads the CI-built macOS binaries, signs them with the hardened runtime and notarizes them. It then
   swaps them into the draft, refreshes `SHA256SUMS.txt`, publishes the release, and pushes the Homebrew
   formula to `sirforce/homebrew-tap`. The winget manifests are written to `dist/packages/winget` for
   submission with [wingetcreate](https://github.com/microsoft/winget-create).

macOS command-line binaries can't have a notarization ticket stapled to them; Gatekeeper checks it online the
first time the binary runs. To check a download: `spctl -a -vvv -t install calc` and `codesign -dv calc`.
