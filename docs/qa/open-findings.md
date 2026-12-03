# Open findings register

The state of every review finding that is not fully fixed, after QA round 8 (2026-12-02). Fixed findings are in
each round's document ([round-1.md](round-1.md) … [round-8.md](round-8.md)) with the test that guards them.
User-facing limits are explained in [docs/known-limitations.md](../known-limitations.md); planned work is in the
[ROADMAP](../../ROADMAP.md).

**Class:** (a) a bug to fix; (b) an inherent limit of floating point or an ambiguity in the input, documented
rather than fixed; (c) a design question or a missing capability, for the maintainer to decide.

**Severity** is the reviewer's. No open finding is Critical. The only High is the residual of R8-AERO-4, an
inherent limit.

## Summary

| Reviewer | Open | (a) | (b) | (c) |
|---|---:|---:|---:|---:|
| Aerospace | 11 | 2 | 5 | 4 |
| Pharma | 12 | 1 | 2 | 9 |
| Engineering | 14 | 1 | 1 | 12 |
| Security | 6 | 5 | 0 | 1 |
| CLI expert | 10 | 5 | 0 | 5 |
| Power user | 7 | 1 | 1 | 5 |
| **Total** | **60** | **15** | **9** | **36** |

A class like "b (+a for message)" counts by its first letter. R1-33 is listed under aerospace and engineering.

## Aerospace

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R1-25 | Medium | Computed underflow is silent IEEE gradual underflow to 0. Only literals that are too small are errors. | partial / documented limit | b |
| R1-33 (aero, eng) | Low | `root`, `integrate`, `derivative` and `convert` can't be used inside expressions or scripts (Kepler in a trajectory script). No unit arithmetic in expressions (`5 km / 20 min`). | deferred (needs a typed expression engine) | c |
| R2-AERO-8 | Medium | Integrand singular at the upper limit (`1/sqrt(1-x)` on [0,1]) is refused. The message names the substitution. | won't fix / documented limit | b |
| R2-AERO-10 | Low | `root` diagnostics when f has no sign change. R4-AERO-4, R6-AERO-3 and R7-AERO-6 since added specific refusals for underflow, near-miss and double-root cases. | deferred (partly overtaken) | a |
| R3-AERO-10 | Low | No warning for `e^2x` (read as e²·x, while `e^-2x` is e^(−2x)). | deferred | c |
| R3-AERO-11 | Low | `--sig` can ask for more digits than a calculus result's trusted digits. | deferred | c |
| R4-AERO-10 | Low | Subnormal integrals aren't full precision. `integrate 1e-320 0 1` gives 1.012e-320. | deferred | b |
| R5-AERO-8 | Low | `derivative atan -919.27…` prints 8 significant digits, not 10. | won't fix (digits follow the error estimate) / documented | b |
| (R6, no ID; aero) | n/a | `root` from a guess where f overflows (`sinh(x − r)` more than 710 away). `root "sinh(x-1000)" 0` gives "No root found". | deferred | a |
| R2-AERO (capability) | Low | Missing acceleration and impulse units. | deferred | c |
| R8-AERO-4 (rest) | High (residual) | A kink within about 5e-9·\|x\| of x whose step is under about 100× f's rounding noise is invisible to finite differences: the smooth part's slope is printed (20 of 800 battery cases). | documented limit (the one known exception) | b |

## Pharma

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R1-32 | Low | `--seed` hashes the seed as text, so `1` ≠ `01`. | won't fix ("seeds are labels"); documented in known-limitations since round 8. | c |
| R1-34 | Low | No by-group analysis; no shuffle or blocked randomisation lists. | deferred | c |
| R2-PHARMA (capabilities) | Low | No NCA summary (λz, t½, AUC0–∞, %AUCextrap, Cmax/Tmax), no per-subject `--by`, no CIs (`stats --alpha`), no configurable missing tokens. `stats` on an all-missing column doesn't report n = 0: `printf 'NA\nNA\n' \| calcx stats` gives "stdin contains no numbers". Fixed spellings (`NA`, `.`, `N/A`, `#N/A`) were added in R3-PHARMA-11 and R4-PHARMA-7. | deferred (partly) | c |
| R2-PHARMA-9 (rest) | Low | `auc` accepts negative concentrations without `--logdown`, because it is a general trapezoid. | won't fix / not a defect (QA notes only) | c |
| R3-PHARMA (capability) | Low | `map` has no string columns (`sex == "F"`), no several results per record, and no named outputs. | deferred | c |
| R6-PHARMA (capability) | Low | No concentration units (`mg/dL`, `ug/L`, `ng/L`). No upper-tail `pchisq`/`pt` (R's `lower.tail = FALSE`); 1 − p loses digits in the far tail. | deferred | c (upper tail arguably a) |
| R6-PHARMA-9 | Low | `erfc` from 1 to 1.5 is up to 2.4e-15 off: the floor of computing e^(−x²). | partial | b |
| R7-PHARMA-3 | Low | `pt`/`qt` below the Hill boundary (df 10⁴) use the continued fraction: about 1e-11 for df ~10³–10⁴ (the ROADMAP says 5×10³–10⁴). Only df = 10⁴ exactly was fixed. | partial (still open; see round 8) | a |
| R7-PHARMA-8 | Low | `-p` on values beyond 2⁵³ ignores the places. `-p 2 2^60` prints 1152921504606846976 (all exact digits); `-p 2 '2^60+0.5'` prints 1.15292150460685e18. | deferred (still open; see round 8) | c |
| R8-PHARMA-7 (rest) | Low | An all-numbers header (subject IDs) with a positional `--column` is read as data. | documented limit; `--strict` refuses | b |
| R8-PHARMA-8 | Low | NONMEM `C` records (an exclusion flag in a column) are counted as data. | deferred (`--comment-prefix`) / documented | c |
| R8-PHARMA (capability) | Low | No `isna()` in `map` (imputing BLQ as LLOQ/2); no `dropped_rows` list in JSON output for an audit trail that survives `-q`. | deferred (`--strict` covers validated use) | c |

## Engineering

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R1-33 | Low | Shared with aero (see above): calculus and `convert` inside expressions, unit arithmetic. | deferred | c |
| R2-ENG-10, R2-CLI-12 | Low | `interp()` (the function) extrapolates, while the `interp` operation refuses without `--extrapolate`. | won't fix / documented in help | c |
| R2-ENG (capabilities) | Low | Missing units: viscosity, thermal conductivity, heat-transfer coefficient, specific heat, `L/h`, `rad/s`, `rps`, `kft`, `kBtu/h`. | deferred | c |
| R3-ENG-2 | Medium | `P L^3/48 E I` multiplies by E·I: a space ends tight implicit multiplication. The documented rule; write `a/(b c)`. | won't fix / documented design rule (re-raised in R4) | c |
| R3-ENG (capability) | Low | Built-in function names can't be used as variables (`gamma = 62.4`, specific weight). | deferred | c |
| R3-ENG-9 | Low | `--sig 3 999.95` prints `1000` (positional up to 1e15). | won't fix / documented | b |
| R4-ENG-5 (rest) | Medium | No gauge/absolute pressures as distinct quantities (psig, barg). inH2O is the 4 °C value, not the 60/68 °F one. `psia` is plain psi. R6-ENG-8 added a gauge-pressure hint. | deferred | c |
| R4-ENG-7 | Low | `idiv` and `mod` don't pair for negative divisors: `mod` is Euclidean (never negative), `idiv` is floor. | documented limit | c |
| R5-ENG (capabilities) | Low | Missing mass flow (kg/h, lb/h, kg/s), `m3/d`, `gpd`, `MLD`, `mm3`, `dm3`, `^` in unit names (`m^3/h`), `MMBtu/h`, `kBtu`, `bhp`, `kcal/hr`, `mg/L`, `kgf/mm2`, `N/cm2`. | deferred | c |
| R5-ENG-5 (rest) | Low | Decimal commas (`36,6`) aren't read; only a conversion hint is given. | deferred | c |
| R5-ENG-6 | Low | `ft·lb` is energy while `ft-lb` is torque. | documented convention | c |
| R5-ENG-7 (rest) | Low | Uneven all-caps prefix rule (`MMHG` accepted, `MBAR` refused; `HP`, `KW`). No wrong values. | deferred | c |
| R6-ENG-6 | Low | The absolute-zero check uses the parsed double, not the typed decimal. `convert -459.67000000000001 F K` gives 0 rather than a refusal. | deferred | a |
| R7-ENG-11 | Low | Unit gaps: `µl`, `μin`, `kw`, short ton, mass flow, dynamic viscosity. | deferred | c |

## Security

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R3-SEC-3 (rest) | Medium | `map` over a JSON array parses the whole array (up to 64 MiB) instead of streaming. | deferred | a |
| R3-SEC-6 (rest) | Low | A long line's tokens aren't turned into numbers as they're read. | deferred | a |
| R5-SEC-9 | Medium | One huge line uses several times its size in memory (text plus values). Bounded by the 64 MiB cap; the sniffer reads at most 1 MB. | partial / documented limit | a |
| R3-SEC (informational) | n/a | Windows: no early stop when the reader closes the pipe (the console stream hides it). | deferred | a |
| R3-SEC (informational) | n/a | The AOT toolchain (ILCompiler hashes, exact SDK) isn't pinned, so FpGuard isn't checked against a known compiler. | deferred | a |
| R2-AOT-1 / R5 "Native AOT" | n/a | The .NET 10 AOT bug (FP registers corrupted after a caught exception) is worked around, not fixed. FpGuard doesn't cover callers with many live doubles: round 5 removed one exception path, and the limit is recorded in FpGuard's remarks. Remaining risk: any new catch in numerical code. | documented limit / workaround | c (keep the workaround or wait for a .NET fix; keep the JIT-vs-AOT diff gate) |

## CLI expert

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R2-CLI-6 (rest) | Low | No interactive completion of units and option values. Shell completion doesn't narrow to the source unit's category. | deferred | a |
| R2-CLI-7 (rest) | Low | `list -o json` and `units -o json` aren't wrapped in `{"result": …}`; no JSON form for function definitions. | deferred | c |
| R2-CLI-13 (rest) | Low | The Usage line doesn't name the alias typed; no option-scope messages (`--type applies to percentile and stats`). `-help`/`-v` don't suggest `--help`/`-V`: `-help` gets the negative-expression hint. | deferred | a |
| R3-CLI-9 (rest) | Low | No F1 syntax help or Ctrl+Space completion as in amr-cli; `:vars` doesn't show function bodies. | deferred | c (tool-family consistency) |
| R3-CLI-10 | Low | No short-option bundling (`-dq`, `-qp2`). | deferred | c |
| R3-CLI-11 | Low | No `map "-x"` hint that shows `--`. | deferred | a |
| R4-CLI-11 | Low | Operation aliases aren't completed (`su` → `sum`). | deferred | a |
| R4-CLI-12 | Low | `:quit` and `:history` are saved to history. `a = 1 < 2` prints `1`, not `true`. | deferred | a |
| R5-CLI-2 (rest) (+ R5-PU-5) | Medium | In a script read line by line, a line that starts with an operator is refused rather than continued, because the line above has already run. | won't fix / design / documented | c |
| R6-CLI-6 (rest) (+ R6-PU-6) | Medium | `calcx 5 -pi` is parsed as `-p i`. Quote negative expressions. | deferred / documented | c |

## Power user

| ID | Severity | Finding | Status | Class |
|---|---|---|---|---|
| R2-PU-8 | Low | `interp` can't read a stream of x values against a table file. | deferred | c |
| R2-PU-10 | Low | No hint when a finance rate looks like a percent (`fv 5 10 1000`). | deferred | a |
| R2-PU (capabilities) | Low | No unit-suffixed input (`12.5ms`, `4.2G`, `--thousands`), `--human` output, durations, or data-rate units (`Mbps`). | deferred | c |
| R4-PU (capability) | Low | `map` can't give several results per record. | deferred | c |
| R4-PU-7 | Low | `percentile 95` needs `-` with a pipe. | won't fix (arguments never mix with input silently) / documented | c |
| R7-PU-6 | Low | Arguments make piped stdin be ignored silently (`seq 3 \| calcx log 2`). A note would misfire in `while read` loops. | deferred / design | c |
| R7-PU-7 | Low | Whitespace text whose first line mixes names and numbers (`region 2023 2024`) is read as data; `--header` settles it. | documented limit | b/c |

## Fixed in round 8 (were open after round 7)

| ID | Reviewer | Resolution |
|---|---|---|
| R3-AERO-8 / R4-AERO-7 (ROADMAP) | Aerospace | cancellation refusals give the right reason; coarse doubles named |
| R6-AERO-6 | Aerospace | refusals say why |
| R6-AERO-7 | Aerospace | root digits follow the measured noise |
| R7-AERO-4 | Aerospace | no false slope bounds; cancellation measured |
| R7-AERO-10 | Aerospace | jumps refused; one-sided limits right |
| R2-SEC-12 (rest) | Security | U+200B, U+2060, U+FEFF escaped |
| R3-PU-12 / R4-PU-12 | Power user | `--base` refuses non-integers |
| R3-AERO-1 (rest) / R3-AERO-8 | Aerospace | oscillation at 1e15 and beyond is refused naming the spacing of doubles |
| R8-PHARMA-1 … -7, -9 | Pharma | see [round-8.md](round-8.md) |
| R8-AERO-1 … -10 | Aerospace | see [round-8.md](round-8.md); R8-AERO-4 partly |

## How this register is used

1. Each review round re-checks the open items and adds its own.
2. A class (a) finding inside the supported range (see known-limitations) is fixed with a test before the next
   round.
3. A class (b) finding is made safe (CalcX refuses or prints fewer digits) and documented in known-limitations.
4. A class (c) finding goes to the maintainer, and if accepted, to the ROADMAP.
5. Calculus and data-input review stops when a round finds no class (a) finding inside the supported range.
