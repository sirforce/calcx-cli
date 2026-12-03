# QA round 3: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calc 2.0.0 (Native AOT, osx-arm64), commit `9a578a9`. The tool was renamed CalcX (command
`calcx`) after this review. The fixes below are on the renamed code.
**References:** python3 standard library (`math`, `fractions`, `decimal`), bc, awk, jq, SciPy 1.18.1, NumPy
2.5.5, mpmath 1.4.1, pandas 3.1.2, R 4.6.2

All six personas re-reviewed the round 2 build: aerospace, pharma, engineering, security, CLI expert and power
user. Each had the round 2 log.

## Round 2 findings re-checked

- Most round 2 fixes held across all six reviews. Among them:
  - user-function names in calculus, prefix case, precedence and signed exponents;
  - the AOT floating-point workaround (Colebrook roots from every guess);
  - `--sig`, the long-row check, the column-count rules, the `stats` fields;
  - bounded recursion and nesting, the number-theory bounds, `--quiet` and the terminal escapes.
- Three round 2 items were still partly open. All three are now fixed:
  - temperature noise from kelvin and Rankine (R2-ENG-5);
  - negative concentrations without `--logdown`. This is **not a defect**: `auc` is a general trapezoid, and only
    `--logdown` assumes concentrations (R2-PHARMA-9);
  - `--column` without input data (R2-CLI-4).
- **One round 2 fix caused the worst finding of this round.** R2-CLI-10 switched to writing through
  descriptors, and that overwrote output in files (R3-CLI-1).

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 1 | 7 | 14 | 30 |
| Fixed | 1 | 7 | 13 | 19 |
| Deferred or not a defect | 0 | 0 | 1 | 11 |

## Findings

Tests are in `tests/CalcX.Tests/QaRound3Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh` on the native
binary.

### Critical and high

| ID | Sev. | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|---|
| R3-CLI-1, R3-AERO-4, R3-PU-1, R3-ENG-1, R3-SEC-1 | Critical | all six | Output to a regular file overwrote earlier bytes. `(calc 1+1; calc 2+2) > f` kept only `4`, `calc … >> log` overwrote the start of the log, and `> log 2>&1` interleaved stdout and stderr over each other. Cause: round 2's FileStream over descriptors 1 and 2 writes with `pwrite` at its own offset. | Fixed. `write(2)` on the descriptor (`UnixOutput`), which shares the shell's offset and honours `O_APPEND`, as `echo` does. | Smoke (append, shared offset) |
| R3-SEC-2 | High | security | The step budget counted expression nodes, not big-integer work, so `0*fact(10000)` in a doubly recursive function could run for days within it. | Fixed. Big-integer `*`, `^`, `!` and `pow` are charged by operand size, calibrated on measured costs: the worst cases now stop at the limit in about 2–11 s. A per-run total (10⁹) bounds scripts and `map` (R3-SEC-4). | `Big_integer_work_is_budgeted` |
| R3-AERO-1 | High | aero | `derivative "sin(x)"` at 1e12, 1e13 and 1e15 printed about 0 with exit 0 (true values 0.79, 0.96, −0.51). At 1e8 and 1e11 it falsely reported a kink. | Fixed through 1e13. Steps are powers of two that halve each row, so x ± h stays exact. Absolute and spacing-based steps are added. The smallest acceptable step is the reference. At 1e15 it refuses (deferred). | `Derivatives_at_extreme_x` |
| R3-AERO-2 | High | aero | `root` returned 0 when f was small in magnitude: `1e-6*(x-2)` from 0, and G-sized coefficients. | Fixed. Whether a root is simple is judged against f's average slope, not against f's units. | `Roots_at_any_scale` |
| R3-AERO-3 | High | aero | `root` rejected correct roots of large-magnitude functions as "a pole or a jump": a gravity balance at 1e20, `1e20*(x^2-2)`. | Fixed. A root is where \|f\| is tiny next to its values a little way off; a pole or jump fails that test. | `Roots_at_any_scale` |
| R3-PHARMA-1, R3-PU-4, R3-ENG-7, R3-CLI-8 | High | pharma, power user, eng, CLI | `map` dropped failed records from text output, so results no longer lined up with subjects or rows. | Fixed. A failed record prints `NA` (`null` in JSON) as well as its error. | `Map_output_stays_aligned` |
| R3-PU-2 | High | power user | `map` used doubles, so `x % 2` of 9007199254740993 was 0, and ids printed as `9.007199254740992e15`. | Fixed. Exact integer evaluation and exact comparisons for records whose values are integers. | `Map_keeps_integers_exact` |
| R3-CLI-2 | High | CLI | `map "x" "x+1"` joined its arguments into `x·x + 1`. | Fixed: one expression only. | `Map_takes_one_expression` |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R3-PHARMA-2, R3-PU-5, R3-ENG-7 | pharma, power user, eng | `map` ignored `--skip-invalid`, even though its own error suggested it. | Fixed: `NA` without an error. | `Map_honours_skip_invalid` |
| R3-CLI-4, R3-CLI-5, R3-PU-6, R3-ENG-5/6/8, R3-PHARMA-10 | several | `map` problems: unknown names were reported per record with a doubled location; a missing JSON field was "unknown name" (exit 2); `--field` gave no `x`, and `--column` was ignored; `Flow (cfm)` was a different name in `map` and `--column`; a column named `pi` silently lost to the constant. | Fixed. Unknown names are reported once, with a hint about `--input-format`. A missing field is missing data (exit 3). `--column`/`--field` bind only those values, with `x` and `x1…`. `--column` also accepts the expression name. A column that hides a constant is used, with a note. Duplicate names are unbound. | `Map_names_and_options` |
| R3-CLI-3, R3-PU-7, R3-PHARMA-9, R3-ENG-5 | four | `map` had no help and wasn't in `--help`. | Fixed: `calcx help map`, `calcx map --help`, `--help` Commands. | `Map_has_help` |
| R3-AERO-5 | aero | Integrals that really are zero were refused (`integrate 0 0 1`, `max(0, x-5)` on [0, 5]). | Fixed. Over a finite range: 0 with a note. Over an infinite range: still refused. | `Zero_integrals_are_zero` |
| R3-AERO-6 | aero | A variable and a function could share a name, and `h(3)` meant a product or a call depending on the order of definition. | Fixed: refused either way. | `Language_ambiguities_are_refused` |
| R3-AERO-7 | aero | `derivative` refused smooth points: `1/x` at 1e-8, `exp(x)` at 709 (overflow in the extrapolation), `x^2` at 1e154. | Fixed. | `Derivatives_at_extreme_x` |
| R3-AERO-9, R3-PU-3 | aero, power user | Exactness gaps: `if(1 > 0.5, 2^60+1, 0)` and `2^53 + 1 > 9007199254740992.0` were inexact; `floor((2^64+1)/3)` was a double; there was no `idiv` in expressions. | Fixed. A double condition still allows an exact branch. Exact integer/double comparisons follow Python. `floor`/`ceil`/`trunc` of a division and `idiv()` are exact. | `Exactness_holds` |
| R3-PHARMA-3 | pharma | `qt` near p = 0.5 (`qt(0.499999999, 10)` 11× off) and `pt` near t = 0 (exactly 0.5) were inaccurate. | Fixed. Complementary beta near 0, and inversion on the central mass. Within 1e-15 for `pt` and about 1e-10 for `qt` near the median at df 1e5. | `Distributions_at_the_edges` |
| R3-PHARMA-4 | pharma | For df < 1, `qt` stopped at ±1.34e154 (√DBL_MAX) with exit 0. | Fixed. The tail and density are computed in logs where t² overflows. mpmath confirms calc where R differs (`qt(0.9999999999, 0.05)`). | `Distributions_at_the_edges` |
| R3-PHARMA-6 | pharma | Under `-p`/`--sig`, `stats` printed `mean 5` beside `q1 3.50`. | Fixed. Statistics are measurements (padded); counts stay bare. | `Statistics_pad_consistently` |
| R3-CLI-6 | CLI | Piped data with `--column`/`--field` mishandled TSV, JSON arrays and whitespace text. | Fixed: the first line is sniffed. `--field` on non-JSON is an error. | `Piped_formats_are_sniffed` |
| R3-CLI-7 | CLI | `--check` with empty stdin was "true"; `--column a </dev/null` exited 0. | Fixed: both are errors. | `Empty_checks_and_stray_options_are_errors` |
| R3-ENG-2 | eng | `P L^3/48 E I` multiplies by E·I. Both readings are common, and the rule is documented. | Not a defect. A note was tried, but it fired on the textbook forms the rule exists for (`1/2 rho v^2`), so it was removed. Write `a/(b c)`. | — |
| R3-SEC-3 | security | `map`'s per-record work scaled with the header width (10k columns: 10 s for 20k rows). JSON records were re-parsed every time. | Fixed: only the names the expression uses are read, lazily; parses are cached by name content. Streaming JSON arrays in `map` is deferred. | — |

### Low

| ID | Persona(s) | Finding | Resolution |
|---|---|---|---|
| R3-PHARMA-5 | pharma | `qchisq(0.5, 1e8)` returned df + 2. | Fixed: Wilson–Hilferty above df 1e7 (exact to double precision there). |
| R3-PHARMA-7 | pharma | A value under an Excel-padded unnamed column was read silently. | Fixed: an error, like a long row. `Excel_padded_columns_are_checked` |
| R3-PHARMA-8 | pharma | `help stats` still described `sd_pop`. | Fixed. |
| R3-PHARMA-11 | pharma | SAS `.` and R `NA` counted as invalid. | Fixed: missing, with `N/A`. `Missing_value_tokens_count_as_missing` |
| R3-PHARMA-12 | pharma | `--field` with `--column` silently ignored one. | Fixed: an error. |
| R3-ENG-3 | eng | Torque spellings were inconsistent (`ft-lb` meant energy), plurals were unknown, and `kN-m`, `N-mm`, `kip-ft`, `kgf-m` were missing. | Fixed. Hyphenated forms are torque, and an energy/torque mix-up gets a hint. `Units_added_in_round_three` |
| R3-ENG-4 | eng | Prefix messages fired on `MIN`, `MPS`, `PC`; `mmH2O` was missing; `Cal` meant cal. | Fixed. Only real prefixed units (by factor) trigger the message. `mmH2O`, `cmH2O`, and `Cal` = kcal added. |
| R3-ENG-5 (R2) | eng | K and R conversions showed noise (283.15 K → 49.9999999999999 °F). | Fixed: decimal arithmetic on the number as written. `Temperatures_from_kelvin_and_rankine_are_exact` |
| R3-ENG-9 | eng | `--sig 3 999.95` → `1000`. | Not a defect: positional with trailing zeros up to 1e15, as round 2 chose (`123000`). |
| R3-PU-9, R3-SEC-5 | power user, security | A closed stdout or stderr gave an "internal error" or SIGABRT. | Fixed: exit 3, or silence on stderr. Smoke |
| R3-PU-10 | power user | A newline inside an argument folded statements together. | Fixed: a newline separates statements. |
| R3-PU-11 | power user | The precedence table merged `||`/`&&` and `|`/`&`; `3 > 2 > 1` was false. | Fixed. The table is separated, and chained comparisons are refused. |
| R3-PU-12 | power user | `2^53 + 0.0` printed with 16 digits in exponent form. | Fixed. `--hex 2.5` is deferred. |
| R3-SEC-6 | security | A line of millions of values cached millions of position names. | Fixed for the cache (widths over 256 aren't cached). Number-at-read is deferred. |
| R3-SEC-7 | security | The column list echoed 100 KB; `--delimiter ""` was a value-count error. | Fixed. |
| R3-SEC-8 | security | Release jobs downloaded every artifact with `merge-multiple`. | Fixed: `binary-*` and `tool` only, and the exact file set is checked before attesting. |
| R3-CLI-9 | CLI | `:help` text for `:vars`/`:reset` was stale. | Fixed. F1 and Ctrl+Space as in amr-cli are deferred. |
| Deferred | several | `map` over JSON arrays streaming; string columns in `map`; option bundling; `e^2x` warning; `derivative` at 1e15 and on rounding-noise functions; `limit` at ∞ (R2); Windows early exit on a closed pipe; pinning the AOT toolchain. | ROADMAP. |

## Performance (Native AOT, osx-arm64)

`python3 eng/qa/benchmark.py dist/bin/calcx --baseline eng/qa/baseline-osx-arm64.json`: **regressions vs baseline:
none.**

| Workload | Round 1 baseline (p50) | Round 3 (p50) |
|---|---:|---:|
| Start-up (`--version`) | 5.2 ms | 5.7 ms |
| `stats` over 1,000,000 numbers | 709 ms | 720 ms |
| Sum of 1,000,000 numbers | 440 ms | 387 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 625 ms |
| JSON field mean, 250,000 objects | 134 ms | 146 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 170 ms |
| Script, 100,000 statement lines | 280 ms | 364 ms |
| Primes up to 10^7 | 496 ms | 445 ms |

The script (+30%) and CSV (+21%) workloads pay for the per-node budget and the stricter CSV checks. Both are
within the 50% tolerance. The binary is 3.91 MB.

## Sign-off

- No open critical or high findings.
- Every medium finding is fixed, or explained as not a defect (R3-ENG-2). R3-SEC-3's remaining part (streaming
  JSON arrays in `map`) is deferred with a reason.
- `dotnet test`: 885 tests pass (822 before this round). `eng/smoke-test.sh`: 39 checks pass on osx-arm64.
- Benchmark: no regressions.

Round 4 re-runs every persona against the fixed, renamed build.
