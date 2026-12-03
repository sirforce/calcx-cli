# QA round 7: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calcx 2.0.0 (Native AOT, osx-arm64), commit `9457695`
**References:** python3 (`math`, `decimal`, `fractions`), awk, bc, SciPy, mpmath, R 4.6.2

## Round 6 findings re-checked

Every reviewer confirmed round 6's fixes:
- `du`, `uniq -c` and `wc` output keep their first row;
- data rows are no longer dropped as units or as comments;
- `%` at a line end doesn't swallow the next line, and NA passes through per-number operations;
- derivatives at large |x|, near-miss roots, Hill's `pt`, exact `qchisq`, overflow-safe percentiles, `lgamma` and
  decimal `-p`;
- the charges for failed operations and joined script lines.

What reviewers found was mostly in round 6's own new rules, as in every round so far:
- **The "rising numbers" header guess:** it swallowed real rows and kept real headers as data, depending only on
  the first subject's values (R7-PHARMA-1, R7-ENG-1/2/3).
- **The rewritten `limit`:** it returned 0 for `5 + 1e9/x` at ∞ and called finite cancellation limits infinite.
- **`root` far out:** it rounded `sin(x)` from 2e6 to a non-root, 2000000.
- **Noise floor:** it read 0 for functions that cancel internally, so their derivatives were trusted to too many
  digits.

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 0 | 6 | 20 | 17 |
| Fixed | 0 | 6 | 19 | 12 |
| Deferred or partly fixed | 0 | 0 | 1 | 5 |

## Findings

Tests are in `tests/CalcX.Tests/QaRound7Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh` on the native
binary.

### High

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R7-PHARMA-1 (+ R7-ENG-1, -2, -3) | pharma, eng | Whether a CSV had a header depended on the shape of its data. Wide PK files lost the first subject when that subject's values rose, or averaged the header's time points in when they didn't. `AHU-1,TBD,1.5` became a header. Property tables with temperature names were missed. | The guess is gone. A first row of names is a header and a row of numbers is data. A row mixing them, in a file, is refused until `--header` or `--no-header` says which. Piped tool output whose first rows have the same shape is data (`du`). | `Ambiguous_first_rows_ask`, `Header_options_settle_ambiguous_rows`, `Piped_tool_output_is_data`, smoke |
| R7-AERO-1 | aero | `limit "5 + 1e9/x" inf` gave 0: the zero-envelope test fired before f reached its plateau. | The envelope is measured around the last value, not around 0, and must shrink steadily. Limits of 0 still work (`sin(x)/x`, `ln(x)/x`). | `Limits`, smoke |
| R7-AERO-2 | aero | `root "sin(x)" 2e6` printed 2000000, which is not a root: a linear run far from the root set the error estimate. | The steady tail counts only when Newton stalled; two quadratic steps reset it. | `Roots_far_out`, smoke |
| R7-AERO-3 | aero | Derivatives of functions that cancel internally (`1 - cos(x)` at 1e-4, `ln(1 + (x/3400)²)`, 14% off) were wrong but printed to 8–10 digits: their noise read as 0 at the spacing of doubles. | The noise is also measured at 10⁻¹¹, 10⁻⁹ and 10⁻⁷ of \|x\|. Units where curvature, not noise, grows are skipped, and aliasing units (over 10⁻⁴) aren't used. Kinks keep their message through one-sided slopes. | `Derivatives_through_cancellation`, `Kinks_still_name_both_slopes` |
| R7-AERO-5 | aero | `limit` called finite cancellation limits infinite: `(cos x − 1 + x²/2)/x⁴` at 0, and `1 + 1/ln(x)` at 0. | The divergence test needs \|f\| to grow over the whole sequence, with steps that don't shrink. Rounding noise is cut where two steps grow, or past the smallest step. The error is at least that noise level. Slow logarithmic approaches are refused as too slow. | `Limits`, `Slow_limits_are_refused_honestly`, smoke |
| R7-AERO-7 | aero | A staircase sign change was taken as a precise root: `cosh(x) − 1 − 1e-20` gave 1.49e-8 (true 1.4e-10), and `(1+x)³ − 1 − 3x − 3x²` gave −4.19e-6 (true 0). | A root's uncertainty includes the width of any plateau beside it and the noise divided by a noise-clear slope. Both answers are now 0 to their precision. Double roots now print about 8 digits, which is what a double root carries. | `Staircase_roots_are_zero_to_their_precision`, smoke |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R7-CLI-1 | CLI | `--check` passed on NA. | Fixed: NA isn't true. | `Na_is_not_true`, smoke |
| R7-CLI-2 (+ R7-PHARMA-6) | CLI, pharma | `map` errored on a missing value; `sqrt` gave NA. | `map` gives NA, with a note. Text that isn't a number is still an error. | `Map_passes_missing_values_through`, smoke |
| R7-CLI-3 | CLI | `72%⏎3` in an argument said "Unexpected ';'". | It says "end of line", with the percent hint. | `Messages` |
| R7-CLI-4 (+ R7-CLI-5, R7-PHARMA-9, R7-ENG-8) | CLI, pharma, eng | `--header` and `--no-header` were refused only sometimes, accepted together (last wins), and ignored for JSON. | Refused together, without data to read, in script mode, and for JSON. | `Header_options_are_consistent` |
| R7-CLI-6 | CLI | Docs didn't match: no `--header` row in the README table; the `npv` sweep was undocumented; scripts were said to print NA for blank lines; units rows were described without saying CSV only. | Fixed in the README and help. | — |
| R7-CLI-7 (+ R7-ENG-9) | CLI, eng | Hints used single quotes (which fail in cmd.exe), echoed unbalanced input, and dropped part of the line (`1e3 / 2 -1` suggested `'2 - 1'`). | Double quotes, the whole command line, and only when parentheses balance. | `Messages` |
| R7-PHARMA-2 | pharma | `--column 4` chose position 4 when another column was named `4`. | Refused as ambiguous, with the name-based spelling (`_4`). A column named `0` can be chosen. | `Numeric_column_names_are_ambiguous` |
| R7-PHARMA-4 | pharma | `# 3,4`, a commented-out sample, was counted as data. | `#` and a space is a comment row, with a note; `#1` stays data. | `Comment_rows` |
| R7-ENG-4 | eng | Semicolon-separated decimal commas were read as comma CSV, silently. | Refused, with a conversion. | `Decimal_commas_with_semicolons_are_refused` |
| R7-ENG-5 | eng | Units rows in capitals (`,GPM,FT`), with a tag cell, or with `-` weren't recognised. | Recognised in any case, when half the cells are units and none is a number or a data value. | `Units_rows_are_recognised` |
| R7-PU-1 | power user | `free`'s header is one name short; `--column used` read the total. | Rows one item wider than the header count names from the right (as R's `read.table` does), with a note. | `Free_style_headers_align_from_the_right` |
| R7-PU-2 | power user | The width note was noise on `ps`, `df` and `netstat`. | Removed; `free` is handled above. | `No_width_noise` |
| R7-PU-3 | power user | Tab-separated `du` output got a CSV note. | Piped same-shape rows are data, silently. | `Piped_tool_output_is_data` |
| R7-PU-4 | power user | Output waited up to 100 ms per line; 50 co-process round trips took 5 s. CSV with `--no-header` waited for row 2. | stdout is flushed whenever stdin is about to be read (0.1 s for 50 round trips); `--no-header` doesn't read ahead. | — (checked by hand) |
| R7-PU-5 | power user | `pv` gave NaN or 0 at long terms; `fv` and `compound` said "undefined". | `pv` is P·e^(−n·ln(1+r)); `ExpM1` returns ∞, not NaN. | `Present_values_at_long_terms`, `Future_values_overflow_honestly` |
| R7-AERO-4 | aero | "Smaller than rounding noise" refusals stated false bounds for cancelling functions. | Partly: the new noise probes resolve most (`1 - cos(x)`, `sqrt(1+x²) − 1`); `ln(1+x²)` at 1e-6 is still refused. | — |
| R7-AERO-6 | aero | Genuine double roots (`(x²−2)²`) were refused, since f never reaches 0 there. | A minimum within rounding of 0 (1e3·ε²·x²) is accepted, with a note saying how close f came. | `Double_roots_within_rounding` |
| R7-AERO-8 | aero | Limits approaching non-zero values were refused: `tanh` at ∞, `3 + sin(x)/x`, `(x² + 3x)/(x² + 100√x)`. | A constant tail reached smoothly is accepted, and the envelope works around any value. | `Limits` |
| R7-SEC-1 | security | Heavy built-ins were charged one step: one invocation ran about 130× a budget. | `pt`, `qt`, `pchisq`, `qchisq`, `erf`, `gamma` and the like, and `isprime`, are charged by time (35 steps/µs). The attack stops in 3 s. | `Heavy_builtins_are_charged` |
| R7-SEC-2 | security | A line starting with an operator was split before the length check (1.3 GB for 60 MB). | The length is checked first. | `Long_operator_lines_are_refused` |

### Low

| ID | Finding | Resolution |
|---|---|---|
| R7-CLI-8 | `map` ignored whitespace header names; the error named the last unknown name. | `--header` binds them; the first unknown name is reported (`Map_uses_text_header_names`). |
| R7-CLI-9 | Completion error listed only `pwsh`; `help map` broke mid-sentence; no count of width mismatches. | Fixed; the width note is gone. |
| R7-PHARMA-3 | `pt` at exactly df 10⁴ took the old path; 1e-11 below it. | Fixed at 10⁴ (`Student_t_at_the_hill_boundary`); below it is in the ROADMAP. |
| R7-PHARMA-5 | Comment rows were dropped without the promised note. | Fixed (`Comment_rows`). |
| R7-PHARMA-7 | An overflowing sum said "undefined". | It says overflow (`Sum_overflow_is_named`). |
| R7-PHARMA-8 | `-p` on values beyond 2⁵³ ignores the places. | Deferred (ROADMAP). |
| R7-ENG-6 | `#50` was dropped as a comment; `# exported, rev B` became the header. | Fixed (`Comment_rows`). |
| R7-ENG-7 | A column named `0` couldn't be chosen. | Fixed. |
| R7-ENG-10 | `convert 1 R K` was 1 ulp low. | Exact (`Rankine_to_kelvin_is_exact`). |
| R7-ENG-11 | Unit gaps (`µl`, `kw`, mass flow, viscosity). | Deferred (ROADMAP). |
| R7-PU-6 | Arguments make piped stdin ignored (`seq 3 \| calcx log 2`). | Deferred: a note would misfire in `while read` loops. |
| R7-PU-7 | Whitespace text with a mixed first line is read as data. | Documented; `--header` settles it. |
| R7-AERO-9 | Last digits of some limits were wrong. | Fixed: continuity to 1e-4, ×10 error, and the noise level. |
| R7-AERO-10 | `tanh` at 60 gave 0; `floor(x·1e6)/1e6` is refused; `max(x, 2x−1)` just past its kink is refused. | `tanh` fixed (the probe steps ×1.25); the other two are refusals, not wrong values. |
| R7-SEC-3 | A constant at \|x\| > 1.8e300 spun the saturation probe until the budget ran out. | Stops at infinity; gives 0. |
| R7-SEC-4 | U+2028/U+2029 weren't escaped; `Elide` could split a surrogate pair. | Fixed (`Line_separators_are_escaped`). |
| R6-AERO-6/7 | Generic refusal reasons; root conditioning notes. | Still deferred (ROADMAP). |

## Native AOT

- **Diff:** a JIT-versus-AOT comparison of 351 calculus cases, with the new limit cases added, shows no
  differences.
- **Smoke test:** 64 checks pass, 7 of them new.
- **Updated checks:** two older checks were updated for intended changes: number-like headers now need
  `--header`, and the near-miss root case moved to `cosh(x) − 1 + 1e-20`.

## Performance (Native AOT, osx-arm64)

**Regressions vs baseline: none.**

| Workload | Round 1 baseline (p50) | Round 6 (p50) | Round 7 (p50) |
|---|---:|---:|---:|
| Start-up (`--version`) | 5.2 ms | 5.3 ms | 5.3 ms |
| `stats` over 1,000,000 numbers | 709 ms | 697 ms | 705 ms |
| Sum of 1,000,000 numbers | 440 ms | 376 ms | 379 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 571 ms | 585 ms |
| JSON field mean, 250,000 objects | 134 ms | 140 ms | 142 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 168 ms | 173 ms |
| Script, 100,000 statement lines | 280 ms | 361 ms | 363 ms |

Co-process latency fell from 100 ms to under 2 ms a round trip. The binary is 4.09 MB.

## Sign-off

- No open critical or high findings.
- Every medium finding is fixed, except R7-AERO-4, which is partly fixed.
- `dotnet test`: 1,202 tests pass.
- `eng/smoke-test.sh`: 64 checks pass.
- JIT-versus-AOT diff: no differences in 351 cases.
- Benchmark: no regressions.

## A note on the process

Every round from 4 to 7 found its high-severity defects mostly in the previous round's own new heuristics:
header detection, units rows, continuation, and step selection in the numerical methods. This round replaced the
CSV header guess with a question, a rule that can't be wrong in either direction. Where a heuristic has to stay
(the limit and derivative step logic), its batteries are broader.
