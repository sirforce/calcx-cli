# Security policy

## Reporting a vulnerability

Please **do not** report security vulnerabilities in public issues. Use GitHub's
[private vulnerability reporting](https://github.com/sirforce/calcx-cli/security/advisories/new) instead.
Include the version (`calcx --version`), your OS, and steps to reproduce. We aim to acknowledge reports within a
few business days and to agree on a disclosure date with you.

## Supported versions

Security fixes go into the latest release.

## How CalcX protects you

CalcX is often run on input it didn't write: arguments built by scripts, files from elsewhere, piped data.

**Input is data, never code**

- Expressions are parsed by CalcX's own recursive-descent parser and evaluated over a fixed set of operators and
  functions. Nothing is passed to a shell, a script engine or dynamic code generation, and the release binary is
  Native AOT: there is no JIT and no runtime to inject into.
- Values from files and stdin are read with a strict, hand-written number grammar (no backtracking regular
  expressions, a 1,000-character token limit). They are never evaluated as expressions.
- JSON input is read with `System.Text.Json` (maximum depth 64), and only named properties are read.

**Bounded work**

- Every operation that could grow with its input has a limit:
  - expression length (10,000 characters) and nesting (200 levels)
  - exact-integer size (100,000 digits, checked after every operation)
  - primality testing and factoring (2^4096, with factoring work charged by operand size), nextprime/prevprime
    (2^2048), modpow (16,384-bit modulus and exponent), gcd/lcm (2^65536), base conversion (100,000 digits)
  - list length (1,000,000), prime sieve (10^8), output size
  - evaluation work: 100,000,000 steps per calculation, counted inside user-defined functions too and charged
    by operand size for big-integer arithmetic, so neither recursion (f(x) = f(x-1) + f(x-1)), repeated
    factorials nor calculus can run unbounded; and 1,000,000,000 steps per run plus 10,000 per record, so a
    script or `map` over many records is bounded too. Unused allowance is capped at ten calculations' worth,
    so blank or cheap records can't bank credit for heavy ones, and operations run from a script or a stream
    (`nextprime`, `factor`) are charged to the run by their running time (35 steps per microsecond, about the rate
    of evaluation), whether they succeed or fail, and so is parsing a `map` program. Joining a script's continued
    lines is linear and charged per line, and a script line longer than 10,000 characters is refused before it
    is split. Division, `mod`, `lcm` and `ncr`/`npr` are charged by their size too, and the iterative special
    functions (`qchisq`, `qt`, `pchisq`, `pt`, `erf`, `gamma` and the like) and `isprime` by their running time
  - input size (64 MiB, 10,000,000 numbers, counted while streaming and before a long line is split). Memory
    is bounded by that cap but not proportional to it: a single line of tens of megabytes is held as text and as
    values together, several times its size; format sniffing reads at most 1 MB of it
- Reaching a limit stops the work and exits with code 4. Long operator chains are evaluated iteratively, and
  evaluation checks the remaining stack, so neither long chains nor user functions nested inside deep
  expressions can overflow it.
- Messages that echo input shorten it, so a huge argument can't produce a huge error.

**Terminal and files**

- Control characters (including newlines), C1 characters, bidirectional controls and the Unicode line and paragraph separators in text that CalcX echoes
  back are escaped, on stderr and in JSON. Input can't inject terminal escape sequences or forge extra lines.
- On Unix, CalcX writes stdout and stderr with `write(2)` on the file descriptors (its one native call, to the C
  library). .NET's console streams would put the terminal in keypad mode on every run, and a FileStream over the
  descriptor writes at its own offset, which overwrote earlier output in files (`>>` logs, `{ …; } > file`).
  `write(2)` shares the file offset with the shell and honours append mode, as `echo` does.
- A write that fails (a full disk, a file-size limit with SIGXFSZ ignored, a closed descriptor) is reported on
  stderr with exit code 3, never mistaken for a reader that closed the pipe (`calcx … | head`, a normal end).
  With SIGXFSZ at its default, the kernel stops CalcX at the file-size limit, as it does any program.
- CalcX reads only the files you name. It writes only its interactive history:
  - The file is written to a temporary 0600 file and renamed into place, so a symlink planted at the history
    path is replaced, never followed.
  - It goes in a folder created 0700. Nothing is written to or read from a folder that others can write to,
    nothing is read through a symlink, and only a non-empty file is opened (a FIFO there can't block start-up).
- No network access, no telemetry, no runtime dependencies.

**Releases**

- Binaries and the .NET tool package are built by GitHub Actions from the tagged source.
  - The jobs that build code hold no credentials beyond reading the repository. The job that builds the shipped
    binaries restores only CalcX itself, which has no third-party packages; the tests run in a separate job, and
    their packages are pinned by hash (`packages.lock.json`, locked-mode restore).
  - Provenance attestation, NuGet trusted publishing (OIDC, no stored key) and release creation run in separate
    jobs, behind a protected environment. Those jobs only handle the built files.
  - Every action is pinned to a commit SHA.
- Before the maintainer signs anything, `eng/finish-release.sh` verifies every release file. The draft must hold
  exactly the files in `CI-SHA256SUMS.txt`, each matching its checksum and attested as built by this repository's
  release workflow, from the release tag, on a GitHub-hosted runner. The signed macOS archives reuse the attested
  archive's own README and LICENSE.
- macOS binaries are signed with a Developer ID (hardened runtime, no entitlements) and notarized.
  - The signing replaces the CI-built macOS archives. Their attestation covers the unsigned CI build, recorded
    in `CI-SHA256SUMS.txt`.
  - Verify a download with `codesign -dv calcx` and `spctl -a -vvv -t install calcx`.
- `gh attestation verify <file> --repo sirforce/calcx-cli` works for the Linux and Windows archives and the
  `.nupkg`. `SHA256SUMS.txt` lists every file of the release; it and `CI-SHA256SUMS.txt` aren't attested
  themselves.

## Known limitations

- Random numbers come from the operating system's secure source by default, but CalcX isn't intended for
  generating secrets. With `--seed` they're deliberately predictable.
- Results are IEEE-754 doubles except where CalcX computes exact integers; see "Precision" in the README.
- Reading from a FIFO with no writer waits, as any Unix tool does.
- The Native AOT runtime honours some `DOTNET_*` environment variables. `DOTNET_DbgEnableMiniDump=1` makes a crash
  run `createdump` from CalcX's folder and write a dump to `DOTNET_DbgMiniDumpName`. Only someone who can already set
  your environment can do this, so no privilege boundary is crossed.
- The Native AOT build works around a .NET 10 bug in which a caught exception could corrupt floating-point
  registers (`src/CalcX/Core/FpGuard.cs`, `eng/qa/aot-fp-repro`). That was a correctness issue, not a security
  one, and the smoke test checks for it on every platform. The reproduction fails on macOS arm64 with .NET 10.0.14
  and 10.0.15, and passes on Windows x64 with 10.0.15 (checked 2026-12-03). It is dotnet/runtime#135616:
  the Mach-O compact-unwind encoding misplaces the d8–d15 flags, so it affects macOS (and likely iOS) only, and
  it is not fixed in the latest patch. The workaround stays in every build.
