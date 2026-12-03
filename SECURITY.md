# Security policy

## Reporting a vulnerability

Please **do not** report security vulnerabilities in public issues. Use GitHub's
[private vulnerability reporting](https://github.com/sirforce/calc-cli/security/advisories/new) instead.
Include the version (`calc --version`), your OS, and steps to reproduce. We aim to acknowledge reports within a
few business days and to agree on a disclosure date with you.

## Supported versions

Security fixes go into the latest release.

## How calc protects you

calc is often run on input it didn't write: arguments built by scripts, files from elsewhere, piped data.

**Input is data, never code**

- Expressions are parsed by calc's own recursive-descent parser and evaluated over a fixed set of operators and
  functions. Nothing is passed to `eval`, `Function` or a shell, and ESLint forbids those constructs.
- File and stdin values are read with a strict number grammar. They are never evaluated as expressions.
- JSON input is read with `JSON.parse`, and only the object's own properties are read.

**Bounded work**

- Every operation that could grow with its input has a limit: expression length (10,000 characters) and nesting
  (200 levels), exact-integer size (100,000 digits), list length (1,000,000), prime sieve (10^8), iteration
  counts, factorisation effort, and input size (256 MiB, 10,000,000 numbers). Reaching a limit stops the work
  and exits with code 4. Arbitrary input can't hang calc or exhaust memory.

**Terminal and files**

- Control characters and bidirectional-override characters in text that calc echoes back, such as an unknown
  unit name in an error, are escaped. Input can't inject terminal escape sequences.
- calc reads only the files you name. It writes only its interactive history: owner-only (0600) in an
  owner-only folder, never following a symlink at the file.
- No network access, no telemetry, no runtime dependencies.

**Releases**

- Release binaries are built by GitHub Actions from the tagged source and carry build provenance attestations
  (`gh attestation verify <file> --repo sirforce/calc-cli`). The npm package is published with provenance.
- macOS binaries are signed with a Developer ID and notarized. They are re-signed after CI builds them, so their
  attestation covers the unsigned build. Verify them with `codesign -dv calc` and `spctl -a -vvv -t install calc`.
- Checksums for every file are in `SHA256SUMS.txt`.

## Known limitations

- Random numbers come from the operating system's secure source by default, but calc isn't intended for
  generating secrets. With `--seed` they're deliberately predictable.
- Results are IEEE-754 doubles except where calc computes exact integers; see "Precision" in the README.
