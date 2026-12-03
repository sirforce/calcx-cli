# QA round 8: aerospace and pharma personas

**Date:** 2026-12-02
**Binary reviewed:** calcx 2.0.0 (Native AOT, osx-arm64), commit `5667cf8`
**References:** python3 (`math`, `fractions`), mpmath (40–60 digits), R 4.6

This round ran the two reviewers whose areas had produced most of round 7's serious findings: aerospace for
calculus, pharma for data input. The other four reviewers' open items are tracked in
[open-findings.md](open-findings.md). A verification round with all six reviewers is planned on the round 8 build.

## Approach

Every round so far found its most serious problems in the previous round's new rules: a heuristic that fixed one
reported case created the next. Round 8 changed approach in two ways:

- **Calculus: cross-checks, not acceptance rules.** f's rounding noise is now measured from the size of its terms.
  The evaluator re-rounds each operation up, down or not at all, at random but repeatably, and the spread is the
  noise. Then every answer needs independent estimates that agree: two precise step sizes for a derivative, both
  sides for a limit, |f| against its noise for a root. When they disagree, CalcX refuses with the reason.
- **Data input: ask, don't guess, and `--strict`.** Every remaining layout guess either became a refusal (piped
  CSV, an all-numbers header named by `--column`, numbers with commas) or comes with a note. `--strict` turns every
  note into a refusal for validated pipelines.

Findings were classed (a) bug, (b) inherent limit or ambiguity, or (c) design question. Class (b) items are
documented in [docs/known-limitations.md](../known-limitations.md), which is new in this round.

## Round 7 findings re-checked

| ID | Status in round 8 review | Now |
|---|---|---|
| R7-AERO-1, -2, -5, -8, -9 | Fixed | Still fixed |
| R7-AERO-3 | Fixed for the reported cases; a new blind spot (R8-AERO-5) | Fixed by the noise measurement |
| R7-AERO-4 | Still open: false slope bounds (`1 - cos(x)` at 1e-6) | Fixed: no bound is stated; refusals give f's measured noise; `1 - cos x` and `sqrt(1+x²) − 1` at 1e-6 give 1e-6 (`No_false_slope_bounds`, `Cancellation_slopes_are_measured`) |
| R7-AERO-6 | Partly: threshold not in f's units | Fixed (R8-AERO-8) |
| R7-AERO-7 | Partly: `cosh(x) - 1 - 1e-20` printed 2e-8 or 0 | Fixed: refused from every guess, naming the interval (`Roots_lost_in_rounding_are_refused`) |
| R7-AERO-10 | Regressed: `floor(x·1e6)/1e6` at 0.5 gave 0.5 | Fixed: refused, the limit doesn't exist |
| R6-AERO-6 | Open: generic refusal reasons | Fixed: `1e30 + x` names the noise (±1.5e14); `1/x` at 1e-300 names the double range (`Unmeasurable_slopes_say_why`) |
| R6-AERO-7 | Open: root digits beyond conditioning | Fixed (R8-AERO-7) |
| R7-PHARMA-1 | Fixed for files, open through pipes | Fixed (R8-PHARMA-1) |
| R7-PHARMA-2 | Fixed for exact spellings | Fixed (R8-PHARMA-2) |
| R7-PHARMA-3 | Open: `pt` up to 8.9e-12 for df 10³–10⁴ | Deferred; documented in known-limitations |
| R7-PHARMA-4, -6, -7, -9 | Fixed | Still fixed |
| R7-PHARMA-5 | Fixed except row 1 | Fixed (R8-PHARMA-5) |
| R7-PHARMA-8 | Open: `-p 2` beyond 2⁵³ | Deferred; documented in known-limitations |

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported | 0 | 7 | 5 | 7 |
| Fixed | 0 | 6 | 5 | 6 |
| Partly fixed, documented | 0 | 1 | 0 | 0 |
| Deferred | 0 | 0 | 0 | 1 |

## Findings

Tests are in `tests/CalcX.Tests/QaRound8CalculusTests.cs` and `QaRound8InputTests.cs`. "Smoke" means
`eng/smoke-test.sh` on the native binary.

### High

| ID | Finding | Resolution | Test |
|---|---|---|---|
| R8-AERO-1 | `limit`'s continuity rule replaced real jumps with f(a): `1 + 1e-5·sign(x)` at 0 gave 1. | f(a) only when the distances to it keep shrinking on both sides; jumps are refused as "does not exist", with each side's value. | `Jumps_beside_f_of_a_have_no_limit`, `One_sided_limits_across_a_jump` |
| R8-AERO-2 | A plateau then a drop gave the plateau value: `1e5 + exp(-(x/1000)²)` at ∞ gave 100001. 134 of 1,200 battery cases. | A real change far above f's noise restarts the analysis after it. Battery: 0 of 1,200 wrong. | `Plateaus_before_the_approach_are_not_the_limit` |
| R8-AERO-3 | A rounding-dominated tail was accepted: `(1+3/x)^(x/3)` at ∞ gave 2.834. | The noise cut uses the measured noise: 2.7182818. | `Noisy_tails_are_not_constant_tails`, `Compound_interest_limit` |
| R8-AERO-4 | A nearby kink hidden by curvature was averaged: `abs(x − 1000) + x²` at 999.999 gave 1999.998. 37 of 800. | Narrower runs and central differences at the noise-limited step are compared: 1998.998, or refused. **20 of 800 remain:** kinks within about 5e-9 relative whose step is under about 100× f's noise, invisible to any finite difference. Documented as the one known exception. | `Kink_beside_x_is_not_averaged`, `Unresolvable_nearby_kinks_are_refused`; smoke |
| R8-AERO-5 | Staircase noise from a term near 1 was invisible: `exp(x) − 1 − x` at 1e-12 gave −1. | Term noise measured by re-rounding: refused with "about 1e-12 ± 2.8e-14". | `Staircase_noise_is_refused` |
| R8-AERO-6 | The step aliased a periodic term at large x: 24 of 40 sweep points 15–40% off. | Candidates need two precise estimates that agree: 7.88137917e-7. Sweep: 0 of 40 bad. | `Periodic_terms_at_large_x_do_not_alias` |
| R8-PHARMA-1 | Piped wide PK CSV with text IDs lost its header silently (mean 2.3, right 2.95). | Piped CSV is read as the same file would be; only tab or space tool output starting with a number keeps the exception (R7-PU-3). | `Piped_csv_with_text_ids_is_refused_like_the_file` |

### Medium

| ID | Finding | Resolution | Test |
|---|---|---|---|
| R8-AERO-7 | `root` overclaimed on plateaus where f is exactly 0: `1 + x − 1.000000001`. 27 of 600. | The uncertainty is where \|f\| stays within 4× its noise of 0: 1e-9. | `Plateau_roots_are_not_overstated`, `Zero_plateaus_bound_the_digits` |
| R8-AERO-8 | The double-root threshold was in x² units: `(x²−2)²·1e6` refused, `(x−1e6)² + 1e-19` gave 0. | Judged in f's units; near misses refused from any guess. | `Double_roots_in_any_units`, `Near_miss_is_not_a_root_from_far` |
| R8-PHARMA-2 | `--column 2` beside a column named `2.0` silently took position 2. | Names compared as numbers. | `Numeric_column_names_compare_as_numbers` |
| R8-PHARMA-3 | `--pctldef 5` of 1…100: P14 gave 15 (right 14.5); 7 of 99 percentiles wrong. | n·p/100 computed exactly, relative fuzz. Checked against exact arithmetic for every whole p at n = 7…200. | `Pctldef5_matches_exact_arithmetic` |
| R8-PHARMA-4 | `--skip-invalid` dropped decimal-comma values silently (mean 10, right 10.83); the hint suggested it. | Numbers with commas are format errors that `--skip-invalid` doesn't pass over; the hint is gone. | `Decimal_commas_survive_skip_invalid` |

### Low

| ID | Finding | Resolution | Test |
|---|---|---|---|
| R8-AERO-9 | Functions exactly 0 in floating point got a 0 slope or a wrong reason. | Refused: smaller than f's rounding noise, with the range. | `Cancelled_to_zero_is_noise` |
| R8-AERO-10 | Small cancellations printed too many digits. | Digits follow the measured noise. | `Small_cancellations_have_honest_digits` |
| R8-PHARMA-5 | A row-1 comment was dropped with no note; NONMEM's `# ID,TIME,DV` left data as the column names. | Note, with a hint for a commented-out header; text comment lines get a note too. | `Leading_comment_rows_get_a_note` |
| R8-PHARMA-6 | `-,S1` over `3,S2` was read as units; the S1 record vanished. | A dash alone doesn't make a units row; an ID over an ID makes it a record. | `A_dash_record_is_not_a_units_row` |
| R8-PHARMA-7 | An all-numbers first row was read as a header or data depending on the selector. | Refused as ambiguous when `--column` names one of its values. An all-numbers header with a positional `--column` is read as data (documented; `--strict` refuses it). | `All_number_first_row_named_by_column_is_ambiguous` |
| R8-PHARMA-8 | NONMEM `C` records are counted as data. | Deferred: documented; `--comment-prefix` in the ROADMAP. | — |
| R8-PHARMA-9 | A column name with a comma couldn't be chosen; the column list was ambiguous. | Quoted names in `--column`; names with commas quoted in the list, with the expression name. | `Column_names_with_commas` |

### Design questions answered

- **Should a regulated user be able to forbid guesses?** Yes: `--strict` (new). CSV and TSV need `--header` or
  `--no-header`; every reading that would be a note is refused; `map` refuses missing values unless
  `--skip-invalid`. Tests: `Strict_refuses_guesses`.
- **Should `root` print a location when it accepts a closest approach?** Partly answered: a root whose uncertainty
  reaches past 0 is refused when f(0) ≠ 0. A double root within rounding is still accepted, with a note.
- **`isna()` in `map`; a `dropped_rows` list in JSON output.** Deferred to the ROADMAP; `--strict` covers the
  audit need today.

### Also fixed in this round

| ID | Finding | Resolution | Test |
|---|---|---|---|
| R3-PU-12 | `--hex 2.5` printed 2.5 with exit 0. | Refused: `--base` shows integers. | `Base_refuses_non_integers` |
| R2-SEC-12 (rest) | U+200B and U+FEFF were echoed raw. | Escaped, with U+2060. | `Zero_width_characters_are_escaped` |
| R3-AERO-8 (rest) | `sin(x)` at 1e16 was refused as "f jumps". | The refusal names the spacing of doubles at x. | `Coarse_doubles_are_named_not_called_a_jump` |
| — | A `#` comment under a one-column header gave "no numeric column found". | A one-column file's column is that column. | `Strict_refuses_guesses` |

## Checks

- **Tests:** 1,268, all passing (1,202 in round 7).
- **Smoke:** `eng/smoke-test.sh` on the native binary, all passing (now includes a staircase root refusal, a noisy
  limit and a nearby kink).
- **JIT versus AOT:** 351 calculations, 0 differences.
- **Calculus batteries** (round 7 binary → round 8):

  | Battery | Before | After |
  |---|---|---|
  | Derivatives, 800 | 46 wrong, 18 false bounds | 0 wrong, 0 false bounds (93 refused) |
  | Plateau limits, 1,200 | 145 wrong | 0 wrong |
  | Aliasing sweep, 40 | 40 bad | 0 bad |
  | Roots, 600 | 27 overclaimed, 1 printed 0 | 0 wrong (one battery flag is a correct non-principal root) |
  | Kinks, 800 | 37 wrong | 20 wrong, all kinks hidden below f's noise (documented) |
  | Round 7 limits | 3 confidently wrong | 0 |

- **Benchmark** (native, `eng/qa/benchmark.py --quick`): no regressions. Derivative, limit and root are at most
  about 1 ms slower (process start is about 5 ms). A first draft of the comma-number check slowed CSV reading by
  14%; a precheck restored it (65.7 ms against 65.2 ms per 100,000 rows).
