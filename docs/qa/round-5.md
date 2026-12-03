# QA round 5: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calcx 2.0.0 (Native AOT, osx-arm64), commit `c53c62e`
**References:** python3 (`math`, `decimal`, `fractions`), awk, SciPy, mpmath, R 4.6.2

## Round 4 findings re-checked

Every reviewer confirmed the round 4 fixes:
- the derivative kink test at smooth points (1,600 random cases, 0 wrong);
- `qt`/`pt`/`qchisq` against R across 1,495 grid points;
- `du` first rows read as data;
- NA in place for scripts and per-number values;
- `CAL` refused;
- the security charges and the growing per-run total.

Partly open from round 4:
- **Continuation** worked only inside one argument (R5-CLI-2).
- **Missing values:** `#N/A` vanished in text input, and CSV `map` dropped blank lines (R5-PHARMA-4/5).
- **R4-PHARMA-11:** `-p` still printed made-up digits between 1e15 and 1e16.
- **`qt` at df ≤ 0.1** returned a capped value where the quantile overflows (R5-PHARMA-3).

Two of round 4's changes caused new problems, both fixed here:
- Its refusal hint for `'sqrt(4)' 'sqrt(9)'` suggested `"sqrt(4); sqrt(9)"`, which printed only the last result
  (R5-CLI-1).
- Its "a header is all text" rule missed headers such as `subj,2023,2024` (R5-PHARMA-1).

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 0 | 8 | 19 | 18 |
| Fixed | 0 | 8 | 19 | 16 |
| Deferred or not a defect | 0 | 0 | 0 | 2 |

One more defect was found while fixing: it showed only in the native binary, and the smoke test caught it (see
"Native AOT" below).

## Findings

Tests are in `tests/CalcX.Tests/QaRound5Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh` on the native
binary.

### High

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R5-PHARMA-1 | pharma | A header with number-like names (`subj,2023,2024`, nominal times `time,0.5,1,2`) was read as data, silently: `sum --column 3` gave 2084, not 60, and `map` output was shifted by a line. | Fixed. A first row with text over numbers in the next row is a header, with a note; `--column 2024` names the column when 2024 is too big to be a position. Numbers over numbers stay data (`du`). | `Number_like_headers_are_headers`, `Numbers_over_numbers_are_data`, smoke |
| R5-AERO-1 | aero | `derivative "sin(100000*x)"` was wrong by 3e-4 at 9 of 60 points (printed to 7 digits), and falsely refused at 23. | Fixed by the derivative rework: Ridders with power-of-two steps, candidates corroborated by at least two step families, a flatness test for kinks, jump and cusp tests. 120 random high-frequency points: 0 wrong, 0 refused. | `High_frequency_derivatives_are_right` |
| R5-AERO-2 | aero | Small simple roots from a far guess came out wrong or 0: `root "x^2 - 1e-40" 1` gave 2e-16, and 1e-60 to 1e-300 gave 0. The bracket `0 1` gave 0 for 1e-100. | Fixed. Newton stops only on relative convergence (the halving phase looked like a multiple root). Brent's iteration cap allows the ~2,100 halvings a 1e-300 root needs. | `Small_roots_are_found`, smoke |
| R5-CLI-1 (+ R5-PU-4, R5-PHARMA-8) | CLI, power user, pharma | An argument with several statements printed only the last result: `calcx "sqrt(4); sqrt(9)"` gave 3, and that was round 4's own suggested remedy. | Fixed. Every expression statement prints its result, in arguments, scripts and the interactive mode. | `Every_statement_prints_its_result`, smoke |
| R5-CLI-2 (+ R5-AERO-3, R5-PU-5) | CLI, aero, power user | A leading `-` didn't continue a line (`100⏎+ 20⏎- 5` gave −5). Scripts and stdin didn't continue at all: `a = 1⏎+ 2` silently left a at 1, and `25600 +⏎96570` stopped the script. | Fixed. A line ending mid-expression continues everywhere. In one argument a leading operator continues; a sign needs a space (`- 5`), since `-5` alone is a number. A script refuses a leading operator rather than guess. The interactive mode applies it to `ans`. | `Continuation_in_an_argument`, `Continuation_in_scripts`, `Interactive_continuation_and_ans`, smoke |
| R5-SEC-1 | security | Exact `idiv`/`floor`/`ceil`/`trunc` division was charged nothing, and `mod` only by size: one calculation could run about 15 h. | Fixed. Division-like work is charged the product of the sizes plus a pass over each. The attack stops at the step limit in 2.1 s. | `Big_integer_division_is_charged` |
| R5-SEC-2 | security | `pchisq` at huge df ran up to 10⁸ series terms per call (`pchisq(1e15, 1e15)` 0.13 s each) and was wrong when cut off (0.499996 against R's 0.5000000059). | Fixed. From a = 10⁴, Temme's uniform expansion with three terms, in constant time. Its coefficients were checked against mpmath to 2e-16, and 326 cases agree with an 80-digit reference to 5e-14. At df 10¹⁵, R itself is off by 2e-8. | `Chi_square_at_large_df`, `Chi_square_at_huge_df_is_constant_time`, smoke |
| R5-SEC-4 | security | The CSV unnamed-column check was quadratic: a header of `a` plus 60,000 commas over 200,000 one-cell rows took 58 s for `sum`, and `map` passed 60 s. | Fixed. The header's last name is found once. `map` reuses the plan for a shared names list, instead of joining and hashing 60,000 names per record. 0.12 s and 0.13 s. | `Wide_headers_with_short_rows_are_linear` |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R5-AERO-4 | aero | Even-multiplicity roots weren't found: `(x-2)^4` from 1, `(x-1.5)^6`. The 6e-6·x slope step overestimated f′ near the root and Newton stalled. | Fixed. The slope step follows Newton's last step, and widens where f is too flat to differ. | `Even_multiplicity_roots_are_found` |
| R5-AERO-5 | aero | Multiple roots at 0 printed noise: `x^3` gave 7e-16, `x^4` 9e-82, `1 - cos(x)` 8.8e-9, `x - sin(x)` −4.3e-9. | Fixed. Where f is exactly 0 the answer is the middle of that zero interval, with its half-width as the error. Where f is too flat to measure, a steady linear rate bounds the remaining steps. An exact 0 is no longer taken as a sign change in the bracket search. | `Multiple_roots_at_zero_are_zero` |
| R5-AERO-6 | aero | The derivative of a constant was refused ("can't be told from 0"): `5`, `floor(x)` at 7.3, `sign(x)` at 2. | Fixed. A short value that is exactly constant at probes out to 1% of the scale has slope 0. A full-precision value that only looks constant (atan near 1e15) is still refused. | `Constant_functions_have_slope_zero`, `A_slope_hidden_by_rounding_is_still_refused` |
| R5-AERO-7 | aero | At tiny x, `derivative "x^2"` printed 0 (1e-170), or refused with a false bound (1e-160). | Fixed. Refused when f's values beside x are subnormal: they have lost their digits. | `Underflowing_f_is_refused`, `Tiny_x_above_underflow_works` |
| R5-PHARMA-2 | pharma | `erf` was 0 below about 1e-154, because x² underflowed in P(½, x²). | Fixed. A Maclaurin series below 0.5; within 2e-16 of mpmath. | `Special_functions_at_extremes` |
| R5-PHARMA-3 | pharma | Where the quantile overflows, `qt` at df ≤ 0.1 returned a capped finite value (±1.27e307 at df 0.005), which its own `pt` contradicted. | Fixed. When the tail's power law puts the quantile beyond the double range, it is an overflow error, as at df 0.3. | `Overflowing_t_quantiles_are_errors`, `Representable_t_quantiles_at_tiny_df` |
| R4-PHARMA-11 | pharma | `-p 2 '4e15/3'` printed 1333333333333333.00, digits the quotient doesn't have. | Fixed. From 1e15, a value that isn't whole at 15 digits uses exponent form. | `Precision_above_1e15` |
| R5-CLI-3 (+ R5-PU-2) | CLI, power user | `abs`, `floor`, `ceil`, `trunc`, `round` and `clamp` as operations rounded integers from 2^53 up, while the expression forms were exact. | Fixed, per-number streams too. | `Operation_forms_stay_exact`, `Streamed_big_integers_stay_exact`, smoke |
| R5-CLI-4 | CLI | Text input with `--column 1,2` pooled both columns for `mean`; CSV refused. | Fixed: refused the same way. | `Text_columns_are_not_pooled` |
| R5-CLI-5 (+ R5-PU-7) | CLI, power user | A column or `--field` that doesn't exist gave 0 with exit 0 (a note, which `-q` hides). | Fixed: an error naming the column or field. | `Missing_columns_and_fields_are_errors` |
| R5-CLI-6 (+ R5-PU-3) | CLI, power user | Per-number operations dropped lines under `--skip-invalid`, and dropped blank lines always: 5 lines in, 2 out. | Fixed. NA in place, as `map` does, quietly with `--skip-invalid`. Blank and comment lines give NA too. | `Per_number_operations_give_na_in_place`, smoke |
| R5-PU-1 | power user | Whitespace text with a header row (`ps`, `df`) failed on the header. | Fixed. The same header rule applies, and `--column` can name a column (`--column RSS`). | `Text_headers_from_ps_and_df` |
| R5-ENG-2 | eng | Semicolon CSV, tab-separated `.csv` and Excel's `sep=;` were read as one column; `sum --skip-invalid` printed 0. | Fixed. A first row without commas is read with `;` or tabs (with a note), and `sep=` is honoured. | `Csv_separators_are_detected` |
| R5-ENG-3 | eng | A units row under the header (`,gpm,ft,%`, `[-],[gpm]`) broke every operation. | Fixed. An all-text row 2 over numbers is left out, with a note. | `Units_rows_and_comment_rows_are_skipped` |
| R5-SEC-3 | security | Big hex literals were re-parsed at every evaluation: 1.5 ms per step. | Fixed. Parsed once per node (0.03 s). | — |
| R5-SEC-5 | security | Blank or comment lines banked per-record allowance that heavy lines could spend later (40 KB of blanks let 13 whole budgets run). | Fixed. Unused allowance is capped at ten budgets. | — (checked by hand: the padded script stops at the run total) |
| R5-SEC-6 | security | Operations in scripts (`nextprime 2^2047`) weren't charged to the run total: weeks for a 64 MiB script. | Fixed. Charged by running time (20 steps per µs). 40 `nextprime` lines stop at the run total. | — (by hand) |
| R5-PHARMA-4 | pharma | `#N/A` in text input was taken as a comment, and a quoted empty cell in a one-column CSV vanished: NMISS undercounted. | Fixed. Both are missing values. | `Missing_spellings_are_counted` |
| R5-PHARMA-5 | pharma | `map` over CSV dropped blank lines, but gave NA for `#` lines. | Fixed. NA for both. | `Csv_map_keeps_blank_rows_in_place` |

### Low

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R5-AERO-8 | aero | `derivative atan -919.27…` printed 8 significant digits, not 10. | Not a defect: the digits shown are the ones its error estimate supports. | — |
| R5-AERO-9 | aero | `stats 1 2 3 4 1e300` failed outright on overflow. | Fixed. A field beyond the double range is NA with a note; here only gcv. | `Stats_with_an_overflowing_field` |
| R5-AERO-10 | aero | `floor(x)` at 2 gave meaningless slopes; `integrate x 0 1e-310` said f was 0. | Fixed. "f jumps at 2"; the integral's note says it underflows. | `A_slope_hidden_by_rounding_is_still_refused`, `An_underflowing_integral_says_why` |
| R5-AERO (capability) | aero | `limit` couldn't go to infinity. | Added: `inf` and `(-inf)`, as the limit of f(±1/t) as t → 0⁺. | `Limits_at_infinity`, `Limits_at_infinity_that_dont_exist_are_refused` |
| R5-PHARMA-6 | pharma | `pt` deep tails at df ≥ 10⁶ were off by up to 1e-4 (normal approximation). | Fixed. Hill's expansion (ACM 395) above df 4×10⁵; within 2.3e-13 of mpmath. | `Student_t_tails_at_large_df` |
| R5-PHARMA-7 | pharma | `lgamma(1)` gave −8.9e-16; `erfc(26)` was 7e-14 off. | Fixed. A ζ series about 1 for lgamma on [0.5, 3.5); a continued fraction with a split exponent for erfc from 2. Grid within 1.5e-15. | `Lgamma_is_zero_at_one_and_two`, `Special_functions_at_extremes` |
| R5-CLI-7 | CLI | Messages: `--column 0` in text; "joined they would multiply" where they wouldn't; no pointer to `convert` for `5 km to mi`, or to `--field` for JSON read as text. | Fixed. | `Hints_point_to_the_right_tool`, `Missing_columns_and_fields_are_errors` |
| R5-CLI-8 | CLI | No continuation prompt in the interactive mode, and `+ 2` meant 2. Wording differed from amr-cli. | Fixed. A `...>` prompt, `+ 2` is `ans + 2`, and "Unrecognized option '…'". (`completion powershell` already worked; it is now in completion too.) | `Interactive_continuation_and_ans` |
| R5-PU-6 | power user | `calcx 5 -3` subtracted silently (`calcx $a $b` with a negative b). | Fixed: refused, with the spaced form. | `A_value_and_a_signed_number_are_refused` |
| R5-PU-8 | power user | `seq 100 \| calcx percentile - 95` printed 95 a hundred times. | Fixed: refused, showing `percentile 95 -`. | `A_placeholder_in_the_p_slot_is_refused` |
| R5-ENG-1 | eng | Up to 1e-9 K below absolute zero got through (−1e-9 R printed). | Fixed. Decided exactly in decimal. | `Below_absolute_zero_is_refused`, `Absolute_zero_converts` |
| R5-ENG-4 | eng | A `#` comment row after the header was read as data. | Fixed. Skipped (NA in `map`). | `Units_rows_and_comment_rows_are_skipped` |
| R5-ENG-5 | eng | The decimal-comma hint led nowhere. | Fixed: the hint gives the conversion. Reading decimal commas is in the ROADMAP. | `Decimal_commas_get_a_useful_hint` |
| R5-ENG-6 | eng | `N.m`, `kN.m`, `N⋅m`, `lb·ft` were unknown. | Fixed. `ft·lb` stays energy and `ft-lb` torque, as documented. | `Unit_spellings` |
| R5-ENG-7 | eng | `N/mm²`, `m³/h` unknown; all-caps prefix rule uneven. | Superscripts fixed, and `psia` added. The all-caps rule is deferred (no wrong values). | `Unit_spellings` |
| R5-ENG-8 | eng | Column-name rules in `help map` didn't match; duplicates listed as "(none)". | Fixed. The help describes the actual rule, and duplicates are listed. | `Duplicate_column_names_are_listed` |
| R5-SEC-7 | security | The `map` parse cache thrashed past 64 widths, and parsing was uncharged. | Fixed. Each parse is charged by the program's length. | — |
| R5-SEC-8 | security | `ncr(1020,510)` cost one step; `lcm(A, 3)` was charged 1/6 of its cost. | Fixed. `ncr`/`npr` are charged per factor; division-like work adds a linear term (lcm attack 5.7 s, against a 3.2 s baseline budget). | `Big_integer_division_is_charged` |
| R5-SEC-9 | security | One 60 MB line used about 650 MB to sniff. | Fixed. Sniffing reads at most 1 MB. | — |

Deferred and missing capabilities are listed in [ROADMAP.md](../../ROADMAP.md): mass-flow units, decimal commas,
the all-caps prefix rule, leading-operator continuation in streamed scripts, and `map` names from text headers.

## Native AOT

The smoke test found one defect that the JIT test suite couldn't: `root "1 - cos(x)" 0.5` worked under JIT but
gave "No root found" in the native binary.

- **Cause:** a trace showed several of `root`'s doubles corrupted right after its slope helper returned. The
  helper fell back to `derivative`, whose refusals are exceptions, caught through `FpGuard.Try`. This is the
  .NET 10 AOT bug in `eng/qa/aot-fp-repro`: callee-saved FP registers aren't restored after a caught exception.
  FpGuard's workaround didn't cover a caller with this many live doubles.
- **Fix:** the slope no longer falls back to `derivative`. It widens its step instead, so the loop has no
  exception path.
- **Checks:**
  - `FpGuard`'s remarks record the limit.
  - A JIT-versus-AOT diff of 269 calculus cases, including undefined regions and poles, shows no differences.
  - The smoke test gained 10 round 5 checks; all 52 pass.

## Performance (Native AOT, osx-arm64)

**Regressions vs baseline: none.**

| Workload | Round 1 baseline (p50) | Round 4 (p50) | Round 5 (p50) |
|---|---:|---:|---:|
| Start-up (`--version`) | 5.2 ms | 6.2 ms | 5.1 ms |
| `stats` over 1,000,000 numbers | 709 ms | 734 ms | 687 ms |
| Sum of 1,000,000 numbers | 440 ms | 390 ms | 371 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 586 ms | 580 ms |
| JSON field mean, 250,000 objects | 134 ms | 143 ms | 141 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 175 ms | 169 ms |
| Script, 100,000 statement lines | 280 ms | 367 ms | 358 ms |

The first round 5 build ran scripts 75% slower than round 4. Two changes caused it:
- every line was tokenized a second time to check for continuation; a character pre-check now settles most lines;
- literal values were cached in a `ConditionalWeakTable`; they now live on the node.

The binary is 3.99 MB.

## Sign-off

- No open critical or high findings. Every medium finding is fixed.
- `dotnet test`: 1,056 tests pass (947 before this round).
- `eng/smoke-test.sh`: 52 checks pass on osx-arm64.
- JIT-versus-AOT calculus diff: 0 differences in 269 cases.
- Benchmark: no regressions.

Round 6 re-runs every persona.
