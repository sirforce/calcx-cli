# Known limitations and considerations

CalcX was reviewed in eight rounds by six reviewers with different needs: an aerospace engineer, a
pharmacometrician, an HVAC/mechanical engineer, a security reviewer, a CLI expert and a shell power user. Their
findings fall into three kinds, and this page is about the second and third:

1. **Bugs:** CalcX printed a wrong answer it could have known was wrong. These are fixed when found, each with a
   regression test, and aren't listed here. [docs/qa/](qa/) has every round's findings and fixes.
2. **Ambiguity:** the input can mean two things and no rule gets every real file right (is row 1 a header?). CalcX
   **asks** instead of guessing (`--header` or `--no-header`), or reads it one documented way with a note, and
   `--strict` turns every such reading into a refusal.
3. **Inherent limits:** 64-bit floating point, or a method that sees a function only at sample points, can't do
   better. CalcX **refuses, or prints fewer digits,** rather than print a number it can't stand behind. Those
   limits are listed here, so you know where the edges are before you reach them.

The aim: a value CalcX prints is right to the digits it prints. The one known exception is a kink hidden in
rounding noise (see Calculus below). Anything else is a bug: report it on the issue tracker, or privately as
[SECURITY.md](../SECURITY.md) describes if it is a security problem.

[docs/qa/open-findings.md](qa/open-findings.md) is the full register of review findings that are still open,
deferred or decided as design, by reviewer.

## Numbers and precision

| Limit | What CalcX does |
|---|---|
| Numbers are IEEE-754 doubles: about 15–16 significant digits. | Prints 15 significant digits; `--full-precision` prints all 17. `0.1 + 0.2 == 0.3` is `false`, because the comparison uses the exact values. |
| Integers are exact only where CalcX can keep them exact (integer expressions, integer arguments, files, number theory). | Elsewhere a double from 2^53 up prints in exponent form (`6.14891469123652e18`), never as made-up zero-padded digits. |
| `-p 2` on an exact integer beyond 2^53, or on a double that size, has no decimal places to round. | Prints the integer, or the double in exponent form, ignoring `-p` (R7-PHARMA-8). |
| Results smaller than 5e-324 become 0 (IEEE gradual underflow). | Literals out of range are errors; computed underflow isn't flagged (R1-25). |
| `--sig 3` is positional from 1e-6 to 1e15. | `--sig 3 999.95` prints `1000`, which is 3 significant figures written positionally (R3-ENG-9). |
| Subnormal results (below 2.2e-308) carry fewer digits. | `integrate 1e-320 0 1` gives `1.012e-320`; the true value is 1e-320 (R4-AERO-10). |

## Calculus: derivative, limit, root, integrate

These methods see a function only at sample points, in floating point. No such method can be right for every
function: SciPy, mpmath at double precision and R fail on the same adversarial cases. CalcX's contract is:

- **Every result carries its own error estimate,** and only the digits within it are printed (at most 13 for
  roots, 12 for integrals and 10 for derivatives).
- **f's rounding noise is measured,** not assumed: CalcX re-evaluates f with each operation rounded slightly up
  or down and takes the spread. That is how it sees cancellation, which no choice of x near the point reveals.
- **Results are cross-checked:** an answer is printed only when independent estimates agree within their errors
  (two precise step sizes for a derivative, both sides of a limit, sign change and |f| against its noise for a
  root).
- **When the checks disagree, or the function is beyond what can be resolved, CalcX refuses with a reason and
  exits 1.** A refusal is the correct output for the cases below, not a failure.

**The supported range:** smooth functions (or functions with isolated kinks, steps and poles, which are detected),
evaluated at |x| between about 1e-8 and 1e8, with features (wiggles, steps, peaks) no narrower than about 1e-6 of
|x|. Inside that range the review batteries check CalcX against mpmath at 50 digits. Outside it, expect fewer
digits or a refusal.

| Situation | Why it can't be resolved | What CalcX does |
|---|---|---|
| f is exactly constant in floating point near x (`1 - cos(x/9004000)` at -0.0235) | Every sample of f is the same number, so the slope is lost before CalcX sees it. | Refuses: the slope is smaller than f's rounding noise, which it states. Rewrite the function (`-2 sin(x/2)^2` for `cos(x) - 1`, `expm1`, `log1p`). |
| Cancellation: f is a small difference of large terms (`exp(x) - 1 - x` at 1e-12, a large constant plus a small signal) | The rounding error of the large terms is a staircase in f, wider than any step that sees the slope. | Prints only the digits the noise leaves, or refuses with the estimate and its noise ("about 1e-12 ± 4e-14"). |
| **A kink or jump within about 5e-9·\|x\| of x whose step is under about 100× f's rounding noise** (`2.14*abs(x + 10629.650000087155) + x^2` at -10629.65: the kink is 8.7e-8 away, 8e-12 relative) | **Below the noise, the kink is indistinguishable from the smooth part at every step size.** | **Known exception: prints the slope of the smooth part.** Kinks farther away, or larger, are detected: resolved (1e-3 away gives the right slope) or refused. If f has kinks, evaluate the derivative away from them, or take one-sided slopes yourself. |
| Oscillation at \|x\| ≥ 1e15 (`sin(x)` at 1e16) | The spacing between doubles there is a sizeable part of the period, or larger. | Refuses, naming the spacing of doubles at x. |
| A periodic term whose period is near the step size, at large x | The steps alias the oscillation. | Refuses when the step sizes disagree. |
| A kink or jump near x, above the noise | At a wide step it can pass for curvature. | Narrower runs and central differences at the narrowest steps the noise allows are compared; refuses when they disagree. |
| A jump in a limit (`1 + 1e-5·sign(x)` at 0) | The two sides converge to different values. | Refuses: the limit doesn't exist. One-sided limits (`left`, `right`) give each side. |
| A limit that drops off after a plateau (`1e5 + exp(-(x/1000)^2)` at ∞), or a tail dominated by rounding (`(1+3/x)^(x/3)` at ∞) | Early samples look converged; late samples are mostly rounding. | Follows the change past the plateau and cuts the tail at f's measured noise: gives 100000 and e. Fewer digits when the noise leaves fewer. |
| Logarithmically slow limits (`1 + 1/ln(x)` at 0) | No sequence of doubles gets close enough. | Refuses as too slow. |
| A root where f is within its noise of 0 over a range (`1 + x - 1.000000001`) | Every x in the range is a root to rounding. | Prints the root with only the digits that range allows, or refuses naming the range. |
| A root of a function with decimal constants (`x - 8.01736e-9`) | The constant is rounded to binary before CalcX sees it. | The root can move by about 1e-16 × the size of f's terms ÷ the slope; this is below the printed digits except in cancelling functions. |
| A double root (`(x-1)^2`, `(x^2-2)^2·1e6`), or a near-miss (`cosh(x) - 1 - 1e-20`, `(x-1e6)^2 + 1e-19`) | f touches or nearly touches 0 without changing sign. | A double root reaching 0 within f's noise (judged in f's units) is accepted with a note; a near miss is refused from every starting guess. |
| A singular upper limit in an integral (`1/sqrt(1-x)` on [0, 1]) | The quadrature rule needs the singularity at the lower end. | Refuses, naming the substitution that moves it to 0 (R2-AERO-8). |
| An integrand that is 0 at every sample | It may be 0, or narrower than every panel. | Refuses rather than print 0. |

`root`, `integrate`, `derivative` and `limit` can't yet be used inside expressions or scripts (R1-33).

## Statistics and distributions

| Area | Accuracy |
|---|---|
| `sum`, `mean`, `stats` | Compensated summation: 100,000 × 0.1 is exactly 10000. Overflow gives `inf` with an "(overflow)" note and exit 1. |
| `percentile`, `--type 1–9`, `--pctldef 1–5` | Exact for the definitions as published: n·p/100 is computed exactly for whole p. R's own types 1–3 round n·p in floating point and can differ from the exact value at a few whole percentiles (P7 of 1…100 under type 2: R gives 8, the exact value is 7.5). |
| `pt`, `qt` | Agree with R and mpmath to 4e-14, except **for degrees of freedom between about 1,000 and 10,000, where the error is up to about 1e-11 relative** (R7-PHARMA-3). |
| `pchisq`, `qchisq`, `pnorm`, `qnorm`, `gamma`, `lgamma` | Agree with mpmath to 4e-14 over df 0.01–10^6 and p down to 1e-300. |
| `erfc` | Up to 2.4e-15 relative between 1 and 1.5, the floor of computing e^(−x²) in doubles (R6-PHARMA-9). |
| Upper tails | No `lower.tail = FALSE` yet: `1 - pt(...)` loses digits in the far tail. |
| `stats` on an all-missing column | An error ("contains no numbers"), not n = 0. |

## Data input

What CalcX decides about a file's layout, and how to make it explicit:

| Reading | Default | With `--strict` |
|---|---|---|
| Row 1 all names | Header. | Needs `--header` or `--no-header`. |
| Row 1 all numbers | Data. A header of numbers only (subject IDs `101,102,103`) can't be told from data: pass `--header`. Naming one of its values with `--column` is refused as ambiguous. | Needs `--header` or `--no-header`. |
| Row 1 names and numbers | Refused: `--header` or `--no-header`. Tab-separated tool output starting with a number (`du`) is data. | Refused. |
| A units row under the header | Left out with a note. Lab units such as `10^9/L` aren't recognised as units. | Refused. |
| `#` comment rows | Left out with a note. NONMEM's `C` records (an exclusion flag in a column) are data: filter them first (`grep -v '^C'`). | Refused. |
| A `;` or tab delimiter found by looking | Used, with a note. | Refused unless `--delimiter` or a `sep=` line says so. |
| Missing values (`NA`, `.`, `.A`–`.Z`, `N/A`, `#N/A`, empty) | Counted and left out of statistics, `NA` in per-value output. The tokens aren't configurable. | The same in statistics; an error in `map` unless `--skip-invalid`. |
| `BLQ`, `<LLOQ`, `ND` | Invalid values: an error (exit 3) unless `--skip-invalid`. | The same. |
| Decimal commas, thousands separators | Refused, even with `--skip-invalid`. | The same. |
| Whitespace text whose first line mixes names and numbers (`region 2023 2024`) | Data; `--header` settles it (R7-PU-7). | `--column` needs `--header` or `--no-header`. |

`-q` hides notes. In a validated pipeline, use `--strict` so that nothing is decided by a note nobody reads.

## Units

- `ft·lb` is energy and `ft-lb` is torque (R5-ENG-6).
- All-caps unit names follow an uneven prefix rule: `MMHG` is accepted and `MBAR` refused (R5-ENG-7). No value is
  converted wrongly; some spellings are refused.
- Gauge pressures (psig, barg) aren't distinct quantities: add atmospheric pressure yourself. `psia` is plain psi.
  `inH2O` is the 4 °C value (R4-ENG-5).
- The absolute-zero check uses the parsed double, so `-459.67000000000001 F` (one part in 10^17 below absolute
  zero) converts to 0 K instead of being refused (R6-ENG-6).
- Not yet supported: mass flow, viscosity, thermal conductivity, specific heat, `L/h`, `rad/s`, `kft`, `Mbps`,
  concentrations (`mg/dL`, `ug/L`). See the [ROADMAP](../ROADMAP.md).

## Expressions and the command line

- **A space ends tight implicit multiplication:** `P L^3/48 E I` is `(P L^3/48)·E·I`. Write `P L^3/(48 E I)`
  (R3-ENG-2).
- `e^2x` reads as e²·x, while `e^-2x` is e^(−2x) (R3-AERO-10).
- **Negative numbers as arguments need quoting or `--`:** `calcx 5 -pi` is read as `-p i` (R6-CLI-6).
- In a script read line by line, a line that starts with an operator is refused, because the line above has
  already run (R5-CLI-2).
- When arguments are given, piped stdin is ignored unless a `-` marks its place (R7-PU-6). This is what lets a
  `while read` loop call CalcX safely.
- `--seed` hashes the seed as text: `--seed 1` and `--seed 01` give different sequences (R1-32).
- `a = 1 < 2` prints `1`, not `true` (R4-CLI-12).

## Resources and platform

- One huge line of input uses several times its size in memory, bounded by the 64 MiB input cap (R5-SEC-9).
- `map` over a JSON array reads the whole array (up to 64 MiB) before the first result; JSON Lines streams
  (R3-SEC-3).
- On Windows, CalcX doesn't stop early when the reader of its output closes the pipe, and a closed stdout or
  stdin isn't detected: Windows hands the process a null stream, so output is discarded and input reads as empty
  (on Unix both are errors, exit 3).
- **The native binaries work around a .NET 10 Native AOT bug** in which floating-point registers can be corrupted
  after a caught exception. It shows on macOS arm64 (Apple silicon) with .NET 10.0.14 and 10.0.15, and not on
  Windows x64; it is tracked as [dotnet/runtime#135616](https://github.com/dotnet/runtime/issues/135616). The workaround is in every build all the same. CalcX keeps exception handling out of numerical loops and protects the rest
  (`FpGuard`). Each review round compares the native binary's results with the JIT build's on hundreds of
  calculations, and the smoke test checks the native binary. See [SECURITY.md](../SECURITY.md).
