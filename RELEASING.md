# Releasing

Releases are cut from `main` by tagging. Signing the macOS binaries needs the maintainer's Developer ID
certificate, so the last step runs on a Mac.

## One-time setup

In GitHub:

1. Create an environment named **`release`** (Settings → Environments) with yourself as a required reviewer,
   limited to tags `v*`. The attestation, publishing and release jobs wait for your approval there.
2. Protect tags `v*` (Settings → Rules → Tag rulesets) so only maintainers can create them.

For NuGet (optional):

3. On nuget.org, add a [trusted publishing policy](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)
   for `calcx-cli`: repository `sirforce/calcx-cli`, workflow `release.yml`, environment `release`. Then set the
   repository variables `NUGET_PUBLISH` = `true` and `NUGET_USER` = your nuget.org user name. No API key is
   stored anywhere.

On the signing Mac:

4. A **Developer ID Application** certificate in the login keychain (`security find-identity -v -p codesigning`).
5. A notarization profile stored in the keychain, using an
   [app-specific password](https://support.apple.com/102654) for your Apple ID:

   ```sh
   xcrun notarytool store-credentials calcx-notary --apple-id <you@example.com> --team-id <TEAMID>
   ```
6. The GitHub CLI signed in with access to this repo and the tap (`gh auth status`).

## Cutting a release

1. Update `CHANGELOG.md` and `VersionPrefix` in `Directory.Build.props`, and merge to `main`.
2. Tag and push: `git tag v2.1.0 && git push origin v2.1.0`.
   The **Release** workflow checks the tag against `VersionPrefix`, then:
   - tests, builds and smoke-tests a Native AOT binary on each of the six platforms
   - packs the .NET tool
   - after your approval, attests the files' provenance, publishes the tool to NuGet (if enabled), and creates
     a **draft** GitHub release with `SHA256SUMS.txt` and `CI-SHA256SUMS.txt`
3. When the workflow is green, on the Mac:

   ```sh
   eng/finish-release.sh 2.1.0
   ```

   This verifies every file on the draft against its attestation and CI's checksums, then:
   - signs the macOS binaries (hardened runtime) and notarizes them, and swaps them into the draft
   - refreshes `SHA256SUMS.txt` and publishes the release
   - pushes the Homebrew formula to `sirforce/homebrew-tap`
   - writes the winget manifests to `dist/packages/winget` for submission with
     [wingetcreate](https://github.com/microsoft/winget-create)

macOS command-line binaries can't have a notarization ticket stapled to them; Gatekeeper checks it online the
first time the binary runs. To check a download: `spctl -a -vvv -t install calcx` and `codesign -dv calcx`.
