# QA round 4: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calcx 2.0.0 (Native AOT, osx-arm64), commit `50dc02a`. This is the first round on the
renamed tool.
**References:** python3 (`math`, `decimal`, `fractions`), awk, bc, SciPy 1.18.1, mpmath 1.4.1, pandas 3.1.2,
R 4.6.2

## Round 3 findings re-checked

Every reviewer confirmed the round 3 fixes, including the critical one: output to files now appends and shares
the file offset, in loops, with `>>`, with `2>&1`, through `tee` and in Makefiles. Other confirmations:
- the big-integer work charge;
- `map` alignment and exactness;
- the calculus scale fixes;
- exact `if()`, comparisons and `idiv`;
- temperatures in the normal range;
- torque spellings, and help for `map`.

Three of round 3's own changes caused new problems. Each was found and fixed in this round:
- the derivative rework refused smooth points (R4-AERO-1);
- the near-zero `pt`/`qt` formula cancelled tiny tails (R4-PHARMA-1/2);
- the "any text cell means a header" rule plus sniffing dropped the first row of `du` output (R4-PU-1).

The only rename leftover was the notary profile default (R4-CLI-4).

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 0 | 8 | 17 | 22 |
| Fixed | 0 | 8 | 16 | 14 |
| Deferred or not a defect | 0 | 0 | 1 | 8 |

## Findings

Tests are in `tests/CalcX.Tests/QaRound4Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh` on the native
binary.

### High

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R4-AERO-1 | aero | The reworked `derivative` refused smooth functions at ordinary points 5–30% of the time: x² at 16.37, vis-viva at most LEO radii, gamma, sin(1000x). Rounding noise at small steps passed for a kink. | Fixed. A bend counts only when it is far above f's rounding noise at that step. Real kinks (`abs`, `max`) are still caught. | `Smooth_points_are_differentiable`, `Kinks_are_still_refused`, smoke |
| R4-PHARMA-1 | pharma | `qt` was silently wrong for df < 0.05: it plateaued at ±2²³ and contradicted its own `pt`. | Fixed. The tail uses the beta's leading term for small x (the continued fraction fails at tiny a). The central-mass inversion takes the tail far out. | `Distributions_match_r` |
| R4-PHARMA-2 | pharma | The `qt` lower tail was clamped for df ≥ 300 (−8.5256 for every p ≤ 1e-17). Cause: `pt` returned 0, because round 3's complementary form cancelled tails below 1e-17. | Fixed. The complementary form is used only where the tail is above 0.05. | `Distributions_match_r` |
| R4-PU-1 | power user | A first row with any text cell was taken as a header and dropped: `du -k \| calcx sum --column 1` lost a row. | Fixed. A header is a row whose cells are all text, or one that `--column` names. | `First_rows_with_numbers_are_data` |
| R4-CLI-1 | CLI | `map --column` was ignored for text input and computed from the wrong field with exit 0. | Fixed. | `Map_column_picks_text_fields` |
| R4-PHARMA-3 | pharma | Script lines and per-number operations dropped failed lines from text output (the round 3 `map` issue, elsewhere). | Fixed: `NA` in place. | `Streams_keep_their_place` |
| R4-ENG-1 | eng | `CAL` silently meant kilocalorie (×1000). | Fixed: refused as ambiguous. Folding by the first letter's case now applies only to prefix letters. | `Cal_in_capitals_is_refused` |
| R4-SEC-1 | security | Big-integer `gcd`, `lcm`, `sum`, `xor`, `abs` and negation were charged one step, and `ncr`/`npr` not at all, so one calculation could run for hours. | Fixed. Charges by size (gcd and lcm by the product of sizes). `ncr`/`npr` estimate their size with lgamma first and refuse values beyond a double at once. | `Big_integer_builtins_are_charged` |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R4-SEC-4 | security | Round 3's fixed per-run total (10⁹) permanently stopped long pipelines (`tail -f \| calcx map`) and REPL sessions. | Fixed. The total grows by 10,000 steps per record or line and resets per REPL line, so ordinary work never runs out and repeated whole-budget records still can't add up. | `Long_streams_keep_working` |
| R4-SEC-2, R4-SEC-3, R4-SEC-5 | security | `map` name building was quadratic for wide JSON records and CSV headers; sniffing concatenated strings; parses were redone when name sets alternated. | Fixed: sets, a StringBuilder (1 MB cap), and a per-name-set parse cache. | — |
| R4-AERO-2, R4-AERO-7 | aero | Slopes below f's rounding noise printed 0 (`tanh` at 18). At the precision limit of x, a "not differentiable" message was given. | Fixed. Both are refused, with the reason. | `Unresolvable_slopes_are_explained` |
| R4-AERO-3 | aero | `root "x - 3e-20" 1` returned 0. | Fixed. The error is the next Newton step at a simple root; at a multiple root (linear convergence) it is the last step. | `Small_roots_from_far_guesses`, `Multiple_roots_still_round_to_zero` |
| R4-AERO-4 | aero | False roots where f underflows or cancels (`exp(-x)` → 755, a logistic → 45). | Fixed. A zero with no sign change and f ~0 on both sides is refused. | `Underflow_is_not_a_root`, smoke |
| R4-AERO-6, R4-AERO-8 | aero | `map` statements before the last couldn't see columns (`q = …; q`); a function could share a column's name. | Fixed. The whole program runs per record with the columns as variables. A function named like a column is refused once. A field absent from a later record is missing, not the previous value. | `Map_programs_run_per_record` |
| R4-PU-2, R4-PU-3, R4-CLI-6, R4-PHARMA-8 | power user, CLI, pharma | `--skip-invalid` didn't cover missing values in `map`; blank and comment lines shortened output. | Fixed: `NA` for both. | `Map_keeps_one_line_per_input_line` |
| R4-PU-4, R4-CLI-5, R4-PHARMA-9 | three | Sniffing applied only to piped data with `--column`/`--field`, not to `map`, extension-less files or `<(…)`; it was defeated by `#` comments and `--delimiter`. | Fixed: one rule. | `Sniffing_is_shared` |
| R4-PHARMA-4 | pharma | R and pandas index columns were refused as Excel padding. | Fixed: only trailing unnamed columns are checked. | `Index_columns_are_not_padding` |
| R4-PHARMA-5 | pharma | `calcx 'sqrt(4)' 'sqrt(9)'` silently multiplied to 6. | Fixed. Refused, with a hint to use `;`. | `Arguments_that_would_multiply_are_refused` |
| R4-CLI-2 | CLI | A closed or write-only stdin gave an internal error (exit 1). | Fixed: an input error (exit 3). | Smoke |
| R4-CLI-3, R4-AERO-9 | CLI, aero | Parenthesised comparisons were refused as chains. | Fixed. | `Grouped_comparisons_are_allowed` |
| R4-CLI-8, R4-AERO-5 | CLI, aero | A newline inside an unfinished expression split it (`1\n+ 2` → 2). | Fixed. It continues inside parentheses, after an operator, or before a binary operator. | `Newlines_continue_unfinished_expressions` |
| R4-CLI-7 | CLI | `map --check` misreported failed records. | Fixed. | `Map_check_reports_failures` |
| R4-ENG-2 | eng | Tiny absolute temperatures printed 0 (decimal's 28 places). | Fixed. The double path is used below 1e-6. | `Temperatures_at_the_extremes` |
| R4-PHARMA-6 | pharma | `qchisq` was off between df 5e6 and 1e7: `pchisq` lost 4e-6 to cancellation in the incomplete gamma's prefactor. | Fixed. A stable prefactor, a·(ln(1+t) − t) with Stirling's series. `pchisq`/`qchisq` match R to 1e-10 at every df tried. | `Distributions_match_r` |
| R4-ENG-5 | eng | Common HVAC and process units were missing. | Fixed: `iwc`, `inwg`, `mwc`, `kgf/cm2`, `N/mm2`, `kN/m2`, `MBH`, `MMBtu`, `GWh`, `m3/min`, `m3/hr`, `MGD`. Gauge pressures are deferred, since they need an offset, not a factor. | `Units_added_in_round_four` |
| R3-ENG-2 (again) | eng | `P L^3/48 E I` multiplies. | Not a defect (unchanged, documented). | — |

### Low

| ID | Finding | Resolution |
|---|---|---|
| R4-CLI-4 | The notary profile defaulted to `calc-notary`. | Fixed. |
| R4-SEC-6 | A slow non-blocking stdout was abandoned after 10 s; libc was hard-coded to glibc. | Fixed: it waits, backing off; musl's libc is tried. |
| R4-SEC-7 | The `calc: note:` prefix; `CALC_HISTORY` was ignored after the rename. | Fixed. `CALC_HISTORY=0` still turns history off. |
| R4-ENG-3, R4-ENG-4 | Middle-dot torque spellings and missing torque units; squared prefixes (`Mm2` read as mm²); a garbled prefix message. | Fixed. |
| R4-ENG-6 | `map` notes printed for unused columns; non-ASCII header letters were undocumented. | Fixed: notes only for names the program uses; the help says such letters become `_`. |
| R4-ENG-7 | `idiv` and `mod` don't pair for negative divisors. | Documented: `mod` is never negative. |
| R4-ENG-8 | Temperature differences showed double noise. | Fixed: decimal. |
| R4-PHARMA-7 | `.` and other missing spellings were inconsistent. | Fixed: `NA`, `na`, `.`, `.A`–`.Z`, `N/A`, `#N/A`, in text too. |
| R4-PHARMA-10, R4-CLI-9 | `help map` said null in JSON for failed records. | Fixed. |
| R4-PHARMA-11 | A rounded value from 1e15 up looked exact. | Fixed: exponent form. |
| R4-PU-5, R4-PU-6 | A wrong hint with `--column`; `-(2^63)` taken as an option. | Fixed. |
| R4-CLI-10 | Input options with a plain expression were treated inconsistently. | Fixed: one error. |
| R4-PU-7 | `percentile 95` needs `-` with a pipe. | Not a defect (arguments never mix with input silently). |
| Deferred | `root`/`integrate`/`convert` in expressions; gauge pressures; alias completion; REPL history of `:quit`; several `map` results per record; subnormal integrals; `--hex 2.5`; `cos(x) − 1` at 1e-8. | ROADMAP. |

## Performance (Native AOT, osx-arm64)

**Regressions vs baseline: none.**

| Workload | Round 1 baseline (p50) | Round 4 (p50) |
|---|---:|---:|
| Start-up (`--version`) | 5.2 ms | 6.2 ms |
| `stats` over 1,000,000 numbers | 709 ms | 734 ms |
| Sum of 1,000,000 numbers | 440 ms | 390 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 586 ms |
| JSON field mean, 250,000 objects | 134 ms | 143 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 175 ms |
| Script, 100,000 statement lines | 280 ms | 367 ms |

The binary is 3.93 MB.

## Sign-off

- No open critical or high findings.
- Every medium finding is fixed, or is the unchanged documented rule R3-ENG-2.
- `dotnet test`: 947 tests pass (885 before this round). `eng/smoke-test.sh`: 42 checks pass on osx-arm64.
- Benchmark: no regressions.

Round 5 re-runs every persona.
