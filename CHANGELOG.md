# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [2.0.0] - 2026-12-02

CalcX 2.0 is a rewrite of the `cli-tool-example` calculator as **calcx-cli**, built for everyday use in terminals,
scripts and pipelines. It is written in C# and ships as a Native AOT executable of about 4 MB that starts in a
few milliseconds. See [Upgrading from 1.x](README.md#upgrading-from-1x) for the breaking changes.

### Calculating
- Expressions as the default: `calcx "2 * (3 + 4)"` or `calcx 2 + 2`. They support variables and `;`,
  comparisons, logic, bitwise operators, implicit multiplication, postfix `!`, hex/binary/octal literals,
  underscores in numbers, and 59 functions.
- Exact integers at any size:
  - integer-only expressions (`2^128`, `30!`)
  - integer arguments to the arithmetic and statistics operations, and integers read from files
  - factorial, Fibonacci, combinations, modular arithmetic and base conversion
  - primes, by deterministic Miller–Rabin below 3.3 × 10^24
  - factorisation, by Pollard–Brent
- 122 operations in 14 categories, including:
  - statistics: `stats` (with p90/p95/p99), `percentile` (several at once), `geomean`, `count`
  - finance: `npv`, `irr`, `apy`, `cagr`
  - number theory and bases: `divisors`, `tobase`, `frombase`
  - math: `idiv`, `nthroot`, and the inverse and hyperbolic trigonometric functions
- 198 units in 18 categories, including data sizes (SI and IEC), flow, pressure, energy, temperature differences and angle.
- Numerical calculus that estimates its own error and prints only the digits it can trust:
  - Ridders' derivatives, cross-checked across step sizes against f's measured rounding noise
  - adaptive Gauss–Kronrod integration with a tanh-sinh fallback
  - Brent's method for roots, with a pole check and an honest uncertainty
  - limits by Richardson extrapolation that refuse jumps, oscillation and rounding-dominated tails
  - golden-section optimisation, with `--at` for the location
- `--degrees` for trigonometry, with exact results at multiples of 90°.
- Reproducible random numbers with `--seed`, otherwise from the operating system's random source.

### Scripting
- Numbers from stdin (`seq 100 | calcx sum`). A single-number operation streams one result per number.
- `-` placeholders mark where input goes: once per number, as the list (`npv 0.08 -`), or several per line
  (`distance 0 0 - -`). Arguments are never silently merged with input.
- Files with `--input`, in text, CSV, TSV, JSON or JSON Lines. Script mode evaluates piped lines or `--file`
  one per line, sharing variables and `ans`.
- `-o auto|text|raw|json` (and `--raw`). JSON carries the exact double, and integers beyond 2^53 − 1 are strings.
- `--check` for shell conditions: 0 true, 1 false, 2 or more on error.
- Documented exit codes (0–4, 130). The most severe failure decides the exit code.
- Formatting: `--precision` (`-p2`), `--full-precision`, `--group` (text output only), `--base` and `--bits`
  (two's complement).
- `CALCX_OUTPUT`, `CALCX_PRECISION` and `CALCX_ANGLE` defaults.

### Using CalcX
- Interactive mode with variables, `ans`, a line editor with Tab completion and filtered history, persistent
  history, and `:` commands.
- `calcx help <operation>` with usage and examples (all of them run by the test suite). Topics: `calcx help
  expressions`, `calcx help scripting` and `calcx help windows`. `calcx list` and `calcx units`, plus "did you
  mean" suggestions.
- Tab completion for bash, zsh, fish and PowerShell (`calcx completion <shell>`).

### Safety
- Input is parsed, never executed: a hand-written number grammar for data, with no backtracking regular
  expressions.
- Every operation and input is bounded, with limits checked while streaming and after every exact operation.
  Exceeding one exits with code 4. Long expressions are evaluated without deep recursion.
- Control characters, newlines and bidirectional controls in echoed input are escaped, on stderr and in JSON.
- History is written atomically, owner-only, and never through a symlink or into a shared folder.
- No runtime dependencies, no network access, no telemetry.

### Distribution
- Native AOT binaries for macOS, Linux and Windows on x64 and arm64.
- macOS builds are signed (hardened runtime, no entitlements) and notarized.
- Releases carry build provenance attestations and checksums, and the release pipeline keeps credentials out
  of the jobs that build code. The maintainer's signing step verifies attestations first.
- Homebrew (`brew install sirforce/tap/calcx-cli`). The .NET tool package is attached to the release; nuget.org
  publishing and the winget submission follow.

### QA round 1 (aerospace, pharma and engineering reviews)
See [docs/qa/round-1.md](docs/qa/round-1.md) for every finding and the test that guards it.
- **Calculus:**
  - `integrate` uses adaptive Gauss–Kronrod with a tanh-sinh fallback and accepts infinite limits. It no longer
    misses periodic or peaky integrands.
  - `derivative` adapts its step and refuses kinks and singular points.
  - `root` uses Brent's method, refuses poles and accepts any variable name.
  - Every method reports only the digits its error estimate supports.
- **Units:**
  - Short symbols are case-sensitive, so `Mm`, `Mg` and `NM` no longer collapse into `mm`, `mg` and `nm`.
  - Seven new categories: flow, force, torque, power, density, frequency and temperature difference.
  - Rankine, a separate torr, and definitions shown in `calcx units`.
- **Statistics:**
  - Sample SD and variance by default (`--population` for n).
  - `stats` reports `n`, `missing`, `sd`/`sd_pop`, `se`, `cv`, `gmean`, `gcv` and NA.
  - Percentile definitions `--type` (R) and `--pctldef` (SAS).
  - `auc` with `--logdown`.
- **Expression language:**
  - Normal, t and chi-square distributions; `erf`, `gamma`, `expm1`, `log1p`, `interp`.
  - User-defined functions and `if()`; physical constants, which variables may shadow.
  - Implicit multiplication binds tighter than `/`.
  - Scientific notation is a double; huge exact integers work in `ln`.
- **Formatting:** `-p`, `--sig` (new) and `round()` round half away from zero; `--sci`.
- **Input:** missing values are counted and reported. `--column a,b` reads several columns. Data files take
  plain decimals only. A failed assignment stops a script.
- **Performance:** about 2× faster list input. Native AOT metrics are tracked by `eng/qa/benchmark.py` in CI.

### QA round 8 (aerospace and pharma personas)
See [docs/qa/round-8.md](docs/qa/round-8.md) for every finding and the test that guards it, and
[docs/known-limitations.md](docs/known-limitations.md) (new) for what CalcX refuses or can't resolve.
- **`--strict` (new):** nothing about the input's layout is guessed. CSV and TSV need `--header` or `--no-header`;
  a units row, comment rows, a delimiter found by looking and names counted from the right are refused instead of
  noted; in `map`, a missing value is an error unless `--skip-invalid`.
- **Headers:** piped comma CSV is read as the same file would be (a piped wide PK file lost its header silently);
  only tab or space tool output that starts with a number keeps the piped exception. An all-numbers first row
  named by `--column` is refused as ambiguous. `--column` compares names as numbers (`2` and `2.0`), takes quoted
  names with commas (`--column '"Time, h"'`), and lists columns readably.
- **Rows:** numbers with commas (`12,5`, `1,234`) are refused even with `--skip-invalid`; comment rows before the
  header get a note (with a hint for a commented-out header), and text comment lines too; a record such as `-,S1`
  is no longer taken for a units row; a comment under a one-column header no longer hides the column.
- **Percentiles:** the step definitions (`--type 1–3`, `--pctldef 2, 3, 5`) compute n·p/100 exactly, with a
  relative fuzz: `--pctldef 5` of 1…100 at P14 is 14.5 (was 15).
- **Calculus:** f's rounding noise is measured from the size of its terms (each operation is re-rounded up or
  down, repeatably), so cancellation and staircase noise are seen wherever they are. Derivatives need two precise
  estimates that agree, so aliasing and nearby kinks are refused or resolved; refusals state f's noise rather
  than a slope bound that could be false. `limit` takes f(a) only when both sides converge to it, refuses jumps,
  restarts after a plateau drop-off, and gives e for `(1+3/x)^(x/3)` at ∞ (was 2.83). `root` reports the
  interval over which f is within its noise of 0, judges double roots in f's units, and refuses near misses from
  any guess. The `(1 + 1/x)^x` example now prints `2.7182818`.
- **Messages and output:** `--base` on a non-integer is refused (`--hex 2.5` printed 2.5); U+200B, U+2060 and
  U+FEFF are escaped when echoed.

### QA round 7 (all six personas)
See [docs/qa/round-7.md](docs/qa/round-7.md) for every finding and the test that guards it.
- **Headers:** a CSV first row that mixes names and numbers is refused until `--header` or `--no-header` says
  which (round 6's "rising numbers" guess dropped or kept rows by chance), except piped tool output whose rows
  have one shape; `--header`/`--no-header` together, without data, or with JSON are refused; a numeric
  `--column` that is also a column's name is refused as ambiguous; a column named `0` can be chosen.
- **Rows:** `# 3,4` is a comment (with a note), `#50` is data; units rows in any case (`,GPM,FT`) and with a tag
  cell; `;` files with decimal commas are refused; `free`-style headers count names from the right; `map` binds
  whitespace header names with `--header`; the width note is gone (noise on `ps`, `df`).
- **NA:** `--check` fails on NA; `map` gives NA for a missing value, as the per-number operations do.
- **Calculus:** `limit` handles plateaus (`5 + 1e9/x`), cancellation (`(cos x − 1 + x²/2)/x⁴`), saturation
  (`tanh` at ∞), oscillating approaches to a non-zero value and slow algebraic convergence, with honest digits;
  `root` keeps its digits far out (`sin` from 2e6), accepts double roots within rounding with a note, and
  reports a staircase or cancelling root to the precision f has; derivatives through internal cancellation
  measure the noise at relative spacings; `tanh` at 60 is refused; constants far out are 0.
- **Numbers:** `pt` at df 10⁴ exactly; overflowing sums and `fv`/`compound` say overflow; `pv` at long terms;
  exact Rankine ↔ kelvin.
- **Streams:** output is flushed before stdin blocks (a co-process round trip took 100 ms); `--no-header` CSV
  doesn't wait for row 2.
- **Messages:** `%` at a line end in an argument gets the percent hint; hints use double quotes and the whole
  command line; `- 3` is a value.
- **Security:** iterative special functions are charged by time; over-long script lines are refused before any
  split; U+2028/U+2029 are escaped; `Elide` keeps surrogate pairs whole.

### QA round 6 (all six personas)
See [docs/qa/round-6.md](docs/qa/round-6.md) for every finding and the test that guards it.
- **Headers and rows:** whitespace tool output (`du`, `uniq -c`, `wc`) no longer loses its first row to the
  "text over numbers" header rule, which now applies to CSV only; CSV also recognises rising numeric headers
  (`subject,0.5,1,2,4`, `fluid,20,40,60`) and notes a mixed first row read as data; `--header` and `--no-header`
  override the guess. Units rows must look like units (`S001,BLQ` was dropped), only an otherwise empty `#` row is
  a comment (`#1,100` and `#DIV/0!` were dropped), `;`/tab detection checks the second line, and `sep=⇥` works.
- **Continuation:** a comment line no longer ends a continuation; a trailing `%` no longer swallows the next line.
- **Calculus:** derivatives at large |x| (orbit phase in seconds) choose between step sizes by agreement and
  measured noise, with jumps told from coarse doubles; saturated functions (`tanh` at 20) are refused, not 0;
  `limit` handles continuous points, rational and logarithmic limits at infinity, and limits of 0 by envelope;
  `root` refuses closest approaches that never reach 0.
- **Distributions and functions:** `pt`/`qt` use Hill's expansion from df 10⁴; `qchisq` is exact at any df;
  percentiles don't overflow between ±1e308; `lgamma` near negative integers and at tiny x; `-p` rounds in decimal.
- **Streams:** per-number operations pass NA through, and give NA for blank and comment CSV rows; `round` reads
  stdin; `pmt` doesn't overflow on long terms; a short first line doesn't stop `--column` text input.
- **Messages:** `5 -(3)` is refused like `5 -3`, with a quoted suggestion; `5 km to mi` points to `convert`;
  gauge pressures say what to do; Greek μ is accepted.
- **Security:** failed operations are charged; joining continued script lines is linear and charged; `map` parses
  are charged by time; long script lines are refused before splitting; the separator sniffer reads at most 1 MB.

### QA round 5 (all six personas)
See [docs/qa/round-5.md](docs/qa/round-5.md) for every finding and the test that guards it.
- **Statements and lines:** every statement prints its result (`calcx "sqrt(4); sqrt(9)"` printed only 3, the
  remedy round 4's hint suggested). A line that ends mid-expression continues in scripts, stdin and the
  interactive mode too; in one argument a leading `- 5` continues like `+ 5` (`100⏎+ 20⏎- 5` gave −5), while a
  script refuses a line that starts with an operator rather than silently drop the line above's value. In the
  interactive mode `+ 2` is `ans + 2`. `calcx 5 -3` (a value and a signed number) is refused.
- **Headers and data files:** a first row with text over numbers is a header (`subj,2023,2024` added 2024 into
  a sum), with a note; whitespace text from `ps` and `df` has headers and named `--column`s; a units row under
  the header and `#` comment rows are left out; `.csv` files with `;` or tabs, and Excel's `sep=;`, are read; a
  missing column or `--field` is an error, not a sum of 0; text `--column 1,2` is refused for a single-sample
  statistic like CSV.
- **Alignment:** per-number operations give NA in place for `--skip-invalid`, blank and comment lines (they
  dropped them); `map` over CSV gives NA for blank rows; `#N/A` in text and a quoted empty cell are missing
  values, not comments or nothing.
- **Calculus:** derivatives at high frequency (sin(10⁵x) printed 3e-4 off), of constants and step functions (0),
  and where f underflows (refused); roots: small simple roots from a far guess (`x² − 1e-40` gave 2e-16), even
  multiplicities (`(x − 2)⁴` wasn't found), multiple roots at 0 (`x³` gave 7e-16; `1 − cos x` gave 8.8e-9) and
  bracketed tiny roots; `limit` at `inf`.
- **Special functions:** `pchisq`/`qchisq` for df from 2×10⁴ by Temme's expansion (df 10¹⁵ ran 10⁸ terms and was
  wrong); `pt`/`qt` deep tails at df above 4×10⁵ (Hill's expansion); `qt` beyond the double range is an overflow
  error, not a capped value; `erf` at tiny x, `erfc` far out, `lgamma` near 1 and 2 (lgamma(1) is 0).
- **Output:** `-p` uses exponent form from 1e15 when the digits would be made up; the `abs`/`floor`/`ceil`/
  `trunc`/`round`/`clamp`/`sign` operations keep big integers exact; `stats` gives NA for a field that
  overflows instead of failing.
- **Units:** `N.m`, `kN.m`, `N⋅m`, `lb·ft`, superscripts (`N/mm²`, `m³/h`) and `psia`; nothing below absolute
  zero gets through.
- **Messages:** "Unrecognized option '…'" as in amr-cli; hints for units in expressions, JSON read as text,
  decimal commas, and `-` in a scalar slot (`percentile - 95`).
- **Security:** exact division, `mod`, `lcm`, `ncr`/`npr`, literals and `map` parses are charged by size;
  operations in scripts are charged by time; unused per-record allowance is capped; the CSV unnamed-column
  check and `map` over very wide headers are linear; sniffing reads at most a megabyte.

### QA round 4 (all six personas)
See [docs/qa/round-4.md](docs/qa/round-4.md) for every finding and the test that guards it.
- **Calculus:** the derivative kink test accounts for rounding noise (round 3's rework refused smooth points
  such as x² at 16.37 and vis-viva at LEO radii); slopes below f's rounding noise and beyond the precision of x
  are refused with the reason instead of printing 0; small roots from a far guess (x − 3e-20 from 1); zeros that
  are only underflow or cancellation (exp(−x) at 755) aren't roots.
- **Distributions:** `qt` for df below 0.05 and in the far tails at large df, `pt` far tails at large df,
  `pchisq`/`qchisq` above df 10⁶ (a stable incomplete-gamma prefactor). All within 1e-10 of R, or of mpmath where
  R is off.
- **Input:** a first row with a number is data, not a header (`du -k | calcx sum --column 1` lost a row);
  index columns from R and pandas are accepted; one sniffing rule for pipes, extension-less files, `<(…)` and
  `map`, past comment lines and with `--delimiter`; more missing-value spellings (`na`, `.A`, `#N/A`), in text
  input too; a closed or write-only stdin is an input error (exit 3).
- **map:** several statements run per record with the columns as variables (`q = …; q`); `--column` picks text
  fields; blank and comment lines give NA; `--skip-invalid` covers missing values; `--check` reports the real
  failure; a function can't share a column's name; a field absent from a later record is missing.
- **Streams:** failed script lines and per-number values print NA in place.
- **Language:** parenthesised comparisons are allowed (only bare chains are refused); a newline inside
  parentheses, after an operator or before one continues the expression; separate arguments that would
  multiply (`'sqrt(4)' 'sqrt(9)'`) are refused; `-(…)` is a value; a rounded value from 1e15 up prints in
  exponent form.
- **Units:** `CAL` is ambiguous (cal or Cal) and refused; tiny temperatures and temperature differences are
  exact; `kN·m`-style dots; `in-oz`, `kgf-cm`, `N-cm`, `kip-in`, `MN-m`; `iwc`/`inwg`, `mwc`, `kgf/cm2`,
  `N/mm2`, `kN/m2`, `MBH`, `MMBtu`, `GWh`, `m3/min`, `MGD`; squared prefixes are checked (`Mm2`).
- **Security:** `gcd`, `lcm`, `sum`, `xor`, `abs` and negation are charged by size; `ncr`/`npr` know their size
  before computing; the run's total grows with each record instead of being fixed (round 3's cap stopped long
  pipelines); `map` names and sniffing are linear; parses are cached; a slow non-blocking stdout is waited for,
  not abandoned; musl's libc; `CALC_HISTORY=0` from before the rename still turns history off.
- **Release scripts:** the notary profile default is `calcx-notary`.

### QA round 3 (all six personas) and the CalcX name
See [docs/qa/round-3.md](docs/qa/round-3.md) for every finding and the test that guards it.
- **Renamed:** the command is `calcx` and the repository, Homebrew formula and NuGet tool are `calcx-cli`, so it
  never collides with Windows' `calc.exe`, Homebrew's `calc` or Debian's apcalc. Environment variables are
  `CALCX_*` and history lives in `~/.local/state/calcx`.
- **Output to files:** stdout and stderr are written with `write(2)`, so `calcx … >> log` appends and
  `{ calcx 1; echo a; } > f` keeps everything (round 2's descriptor writes overwrote earlier output). A closed
  stdout or stderr is exit 3, not a crash; on Unix, `calcx … | head` stops early.
- **`map`:** one expression (extra arguments are refused); one output line per record, with `NA` where a record
  fails; `--skip-invalid`, `--column` and `--field` respected; exact integers and exact comparisons; unknown
  names reported once, with a hint about `--input-format`; setup statements (`g0 = 9.80665; …`); notes when a
  column hides a constant or position name; `calcx help map`.
- **Calculus:** derivatives of oscillating functions at large x (sin at 1e12), at extreme magnitudes (exp at
  709, 1/x at 1e-8), and exactly 0 for x·|x| at 0; `root` at any scale of f and x (G-sized coefficients,
  1e20-sized functions, roots near 1e300); genuinely zero integrals over a finite range give 0 with a note.
- **Distributions:** `pt` near 0 and `qt` near the median, `qt` for df < 1 (no overflow at 1e154), `qchisq` at
  very large df.
- **Expressions:** `if()` with a non-integer condition keeps an exact branch; exact integers compare exactly
  with doubles; `idiv()` and exact `floor`/`ceil`/`trunc` of a division; a newline separates statements;
  chained comparisons and a name used for both a variable and a function are refused; 2^53 prints in full.
- **Data:** `NA`, `.` and `N/A` count as missing; a value under an unnamed (Excel-padded) column is an error;
  piped data with `--column`/`--field` is sniffed (TSV, CSV, whitespace text, JSON array or Lines); `--column`
  with `--field`, `--column` without an operation, and `--check` with no input are errors.
- **Units:** temperatures from K and R are exact as written (283.15 K is 50 °F); hyphenated torque spellings
  (`ft-lb`, `ft-lbs`, `in-lbs`, `kN-m`, `N-mm`, `kip-ft`, `kgf-m`) with a hint for energy/torque mix-ups;
  `mmH2O`, `cmH2O`; `Cal` is the food Calorie; prefix messages only for real prefixed units (`MIN` is minute).
- **Statistics:** under `-p`/`--sig`, `stats`, `mean` and `median` format like measurements (`mean 5.00`);
  counts stay bare.
- **Security:** big-integer work is charged by operand size, and a per-run budget bounds scripts and `map`;
  `map`'s per-record work scales with the names used, not the header's width; release jobs download only the
  expected artifacts and check the exact file set; the parser checks the stack.

### QA round 2 (all six personas)
See [docs/qa/round-2.md](docs/qa/round-2.md) for every finding and the test that guards it.
- **Expression language:**
  - Implicit multiplication with a space is an ordinary `*`: `1/2 rho v^2` is ρv²/2. Without a space it still
    binds tighter than `/` (`1/2a` is `1/(2a)`).
  - `a(n2/n1)^3` multiplies when `a` is a variable or constant; the power applies to the parenthesis.
  - A signed exponent takes the product after it: `e^-2x` is `e^(-2x)`.
  - Exact integers stay exact inside user functions, `if()`, `floor`/`round`/`sign`/`clamp`/`sum`, and
    comparisons (`2^64 + 1 > 2^64`).
  - The Avogadro constant is `N_A` (not `NA`, which statistics output uses for not available).
- **Calculus:** `root kep 1` calls a function you defined (it used to solve f(x) = x); `integrate` refuses an
  integrand that was 0 at every sample, and explains a singular upper limit; `derivative` is right at tiny x;
  roots from a starting guess get full precision.
- **Native AOT:** works around a .NET 10 bug that corrupted floating-point registers after a caught exception
  (it lost Colebrook roots); the smoke test checks it on every platform.
- **Units:** case never changes a prefix (`mpa`, `mhz`, `Mbar` are refused with the right spelling); millipascal,
  milliwatt, millinewton, millijoule, gigawatt, `N-m`/`lb-ft`/`in-lb`; inHg consistent with mmHg; temperature
  conversions without rounding noise (0 °C is exactly 32 °F). `calcx units -o json` gives numeric factors.
- **Statistics:** `stats` keeps the same fields (`sd` plus `sd_definition`, `invalid` always present); `se` uses
  the sample SD; exact SD of large integers; `mode` sorts instead of grouping; percentiles stay within the data;
  no overflow near 1e308. `qchisq`, `qt` and `pt` are accurate in the far tails (within 1e-12 of R, and of mpmath
  where R is off). `--population --sample` is an error.
- **Data input:** a CSV row longer than its header is an error; several columns are refused for single-sample
  statistics, and pair operations need exactly two; piped `--column` data is CSV and `--field` data JSON Lines.
- **New:** `calcx map "<expression>"` evaluates an expression per input line, CSV row or JSON record;
  `-q/--quiet` turns off notes.
- **Formatting:** `--sig` rounds half away from zero like `-p`, stays positional up to 1e15, and doesn't pad exact
  integers; `--sci` applies to every number; contradictory format options are errors.
- **Command line:** no keypad-mode escape sequences on the terminal; `calcx … | head` stops early; a failed write
  (full disk) is exit 3 instead of a silent truncation; bare `calcx --check` is an error; `CALCX_ANGLE=degrees`.
- **Interactive mode:** `:vars` lists functions; Tab completes functions with `(`.
- **Security:** evaluation steps are budgeted inside user functions and the stack is checked (no crash or hang
  from recursion); input memory is bounded before lines are split, and JSON arrays stream; modpow, prime search,
  factoring and base conversion are bounded; long echoes are shortened; a FIFO at the history path can't hang
  start-up; releases pin test packages by hash, test in a separate job, and bind attestations to the tag.

### Changed (breaking)
- Results print bare (`18`) instead of `Add Math Result: 18`.
- Renamed or replaced:
  - `seed` became the global `--seed` option.
  - `percent` is `whatpercent`.
  - `apr` returns the nominal rate; the effective rate is `apy`.
  - `pow` takes two numbers.
- `batch` CSV column numbers start at 1. Non-numeric input values are errors unless `--skip-invalid`.
- Predicates print `true`/`false`, and hex output is lowercase.

### Fixed
- Calculus on functions whose text contains the letter x (`exp(x)`, `max(x, 0)`) no longer breaks.
- `geometric` keeps the sign of terms with a negative ratio.
- Operations no longer accept numbers with trailing garbage (`12abc`).
- Prime sieves, factorials, sequences and series can no longer run unbounded.

## [1.0.0] - 2025-12-30

The `cli-tool-example` calculator: arithmetic, statistics, conversions, percentages, combinatorics, GCD/LCM,
expressions, units, batch files, finance, primes, sequences, geometry, random numbers, modular arithmetic,
series and calculus approximations. Design notes for each feature are in [docs/specs](docs/specs).
