# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [2.0.0] - Unreleased

calc 2.0 is a rewrite of the `cli-tool-example` calculator as **calc-cli**, built for everyday use in terminals,
scripts and pipelines. See [Upgrading from 1.x](README.md#upgrading-from-1x) for the breaking changes.

### Calculating
- Expressions as the default: `calc "2 * (3 + 4)"` or `calc 2 + 2`, with variables and `;`, comparisons, logic,
  bitwise operators, implicit multiplication, postfix `!`, hex/binary/octal literals, underscores in numbers,
  and 42 functions.
- Exact big integers wherever an answer is an integer: integer-only expressions (`2^128`, `30!`), factorial,
  Fibonacci, combinations, primes (deterministic Miller–Rabin below 3.3 × 10^24), factorisation (Pollard–Brent),
  modular arithmetic and base conversion.
- 120 operations in 14 categories. New ones include `stats`, `percentile`, `geomean`, `count`, `idiv`,
  `nthroot`, `apy`, `cagr`, `npv`, `irr`, `reversepercent`, `divisors`, `tobase`, `frombase`, `hypotenuse` and
  the inverse and hyperbolic trigonometric functions.
- 96 units in 11 categories, including data sizes (SI and IEC), speed, area, energy, pressure and angle.
- Numerical calculus rebuilt on a real expression compiler: Ridders' derivatives, adaptive Simpson integration,
  Newton's method with a bracketing fallback, extrapolated limits that detect infinite and oscillating cases,
  and golden-section optimisation with `--at`.
- `--degrees` for trigonometry, with exact results at multiples of 90°.
- Reproducible random numbers with `--seed`, otherwise from the operating system's random source.

### Scripting
- Numbers from stdin (`seq 100 | calc sum`), one result per number for single-value operations, a `-`
  placeholder, and files with `--input` in text, CSV, TSV, JSON or JSON Lines.
- Script mode: piped lines or `--file` are evaluated one per line, sharing variables and `ans`.
- `-o auto|text|raw|json` output, `--check` for shell conditions, and documented exit codes (0–4, 130).
- `--precision`, `--full-precision`, `--group` and `--base` formatting. 15 significant digits by default hide
  floating-point noise.
- `CALC_OUTPUT`, `CALC_PRECISION` and `CALC_ANGLE` defaults.

### Using calc
- Interactive mode with variables, `ans`, Tab completion, persistent history and `:` commands.
- `calc help <operation>` with usage and examples (all of them run by the test suite), `calc help expressions`,
  `calc help scripting`, `calc list` and `calc units`, plus "did you mean" suggestions.
- Tab completion for bash, zsh, fish and PowerShell (`calc completion <shell>`).

### Safety
- Input is parsed, never executed. Every operation and input has bounds on size, digits, iterations and nesting
  depth, so no argument can hang calc or exhaust memory. Exceeding one exits with code 4.
- Control characters in echoed input are escaped before they reach the terminal. History is owner-only.
- No runtime dependencies.

### Distribution
- Standalone binaries for macOS, Linux and Windows on x64 and arm64, with signed and notarized macOS builds,
  build provenance attestations and checksums.
- Homebrew (`brew install sirforce/tap/calc-cli`), npm (`@sirforce/calc-cli`), and winget manifests.

### Changed (breaking)
- Results print bare (`18`) instead of `Add Math Result: 18`.
- `seed` became the global `--seed` option. `apr` returns the nominal rate, and the effective rate is `apy`.
- `batch` CSV column numbers start at 1. Non-numeric input values are errors unless `--skip-invalid`.
- Predicates print `true`/`false`.

### Fixed
- Calculus on functions whose text contains the letter x (`exp(x)`, `max(x, 0)`) no longer breaks.
- `geometric` keeps the sign of terms with a negative ratio. `fibonacci --sequence n` lists F(0)…F(n), as
  documented.
- Operations no longer accept numbers with trailing garbage (`12abc`).
- Prime sieves, factorials, sequences and series can no longer run unbounded.

## [1.0.0] - 2025-12-30

The `cli-tool-example` calculator: arithmetic, statistics, conversions, percentages, combinatorics, GCD/LCM,
expressions, units, batch files, finance, primes, sequences, geometry, random numbers, modular arithmetic,
series and calculus approximations. Design notes for each feature are in [docs/specs](docs/specs).
