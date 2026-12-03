# QA round 6: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calcx 2.0.0 (Native AOT, osx-arm64), commit `423ddc1`
**References:** python3 (`math`, `decimal`), awk, SciPy, mpmath, R 4.6.2

## Round 5 findings re-checked

Every reviewer confirmed round 5's fixes, including:
- every statement printing its result, and continuation in scripts and the interactive mode;
- even-multiplicity and small roots, and high-frequency derivatives near unit scale;
- Temme's `pchisq` and the `qt` overflow errors;
- NA in place for per-number operations, text headers for `ps`, and exact operation forms;
- the security charges for division, `ncr`, literals and wide headers.

Partly open from round 5:
- **Memory for one huge line** (R5-SEC-9): bounded by the input cap but several times the line's size.
- **`map` parsing** (R5-SEC-7): still undercharged.
- **`x^3` from a guess of 0.5** (R5-AERO-5): printed 2e-108.
- **Small gaps:** `clamp` with a double bound (R5-CLI-3) and unquoted `5 km to mi` (R5-CLI-7).

Most of this round's findings came from round 5's own new rules:
- **Header rule:** "text over numbers is a header" swallowed real first rows of `du`, `uniq -c` and `wc` output (R6-PU-1).
- **Units rows:** real data rows such as `S001,BLQ` were dropped as units (R6-PHARMA-2).
- **Comment rows:** `#1,100` and `#DIV/0!` rows were dropped as comments (R6-ENG-1).
- **Continuation:** after a trailing `%`, a script line swallowed the next one (R6-ENG-2).
- **Failed operations:** they escaped the time charge (R6-SEC-1).
- **Joining continued lines:** it was cubic (R6-SEC-2).

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 0 | 9 | 16 | 22 |
| Fixed | 0 | 9 | 15 | 18 |
| Deferred or partly fixed | 0 | 0 | 1 | 4 |

## Findings

Tests are in `tests/CalcX.Tests/QaRound6Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh` on the native
binary.

### High

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R6-PU-1 | power user | Whitespace tool output lost its first row as a "header": `du -sk * \| calcx sum --column 1` gave 152, not 448, when one directory was named 2024; `uniq -c` and `wc -l` likewise. | Fixed. In whitespace text only an all-text first line is a header; "text over numbers" is for CSV. `--header` and `--no-header` (new) override the guess anywhere. | `Tool_output_keeps_its_first_row`, `Header_options_override_the_guess`, smoke |
| R6-PHARMA-1 (+ R6-ENG-3) | pharma, eng | Wide PK headers (`subject,0.5,1,2,4` over `S001,…`) and property tables (`fluid,20,40,60`) were read as data: `mean --column 3` gave 13.4, not 19.6. | Fixed. A CSV first row whose numbers rise, over a row of numbers that don't, with a name beside them, is a header (with a note). A mixed first row read as data gets a note pointing to `--header`. | `Rising_numeric_headers_are_headers`, `A_mixed_first_row_read_as_data_gets_a_note` |
| R6-PHARMA-2 (+ R6-ENG-4) | pharma, eng | Real data rows were dropped as units rows: `S001,BLQ`, `Predose,BLQ`, `10 gpm,100 ft`, `"1,000","2,000"`, `-,-`. `0,BLQ` over `0.5,12` became a header. | Fixed. A units row must look like units: brackets, `%` or unit names calcx knows. `BLQ`, `ND`, `<LLOQ` and the like count as data, not names. | `Data_rows_are_not_units_rows` |
| R6-ENG-1 | eng | Any CSV row whose first cell started with `#` was dropped silently: `#1,100` rows, and Excel's `#DIV/0!` (sum 400 for 600). | Fixed. A comment row is a `#` cell with nothing else in the row. Excel error values are values that aren't numbers. | `Hash_cells_are_data` |
| R6-ENG-2 | eng | A script line ending in `%` continued onto the next: `eta = 72%⏎0.9` set eta = 72 % 0.9, silently. | Fixed. `%` doesn't continue a line; the line gets the "remainder operator" hint. | `A_trailing_percent_doesnt_continue` |
| R6-AERO-1 | aero | Derivatives at large \|x\| relative to f's features were wrong or refused: `7000·cos(2πx/5400)` at 3.15e7 had 4 good digits; `sin(x/1000)` at 1e7 was refused. Random battery: 60/300 wrong, 70/300 refused. | Fixed. Candidates from different starting steps must corroborate each other: they must agree, and the steps they actually used must differ ×4 or more. The most local corroborated group wins, and within it the most precise relative to its size. f's rounding noise is measured from sixth differences at 1–9 double-spacings and floors each Ridders row's error. Batteries of 1,200 random cases: 0–1 wrong in the last printed digit, 0 refused. | `Derivatives_at_large_x`, smoke |
| R6-AERO-2 | aero | `limit` failed on continuous functions (`exp(20x)` at 0) and simple limits at infinity (`(3x + 2)/(x + 7)`, `ln(x)/x`, `x^(1/x)`, `sin(x)/x`). | Rewritten, in this order: continuity (f(a) itself); divergence; limits of 0 by a shrinking envelope or monotone decay; Richardson extrapolation over halving steps, cut where rounding noise starts. It also restarts after a pole between a and the larger steps, and takes one-sided domains (`x·ln x` at 0). | `Limits`, `Limits_of_zero`, `Limits_that_dont_exist`, smoke |
| R6-SEC-1 | security | Operations that failed weren't charged to the run (a factoring that gives up after 0.85 s): about 4 days for a 64 MiB script. | Fixed. Charged in a `finally`. | — (by hand: the 70-line script stops at the run total) |
| R6-SEC-2 | security | Joining continued script lines was cubic and uncharged: `(` and 3,300 lines of `1+` took 37 s; 100,000 blank lines inside a join, over 60 s. | Fixed. Each added line is checked on its own (its parentheses and last token). `Tokenize` keeps a running depth, the join stops at the expression length limit, and each line read is charged. 0.07 s for both. | `Joining_continued_lines_is_linear` |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R6-CLI-1 | CLI | Per-number operations printed NA but refused it as input: `calcx sqrt \| calcx sqrt` exited 3. | Fixed. A missing value gives NA, with a note. | `Na_passes_through_per_number_operations`, smoke |
| R6-CLI-2 | CLI | A comment line ended continuation in an argument: `1⏎# c⏎+ 2` printed 1 and 2. | Fixed. Comment lines are skipped when looking for the next line. | `Comments_dont_end_continuation` |
| R6-CLI-3 | CLI | The `-` in a scalar slot refusal blocked an `npv` rate sweep, and its hint was wrong for `npv`. | Fixed. It is refused only when the list is a single value. | `Placeholder_sweeps_with_a_full_list` |
| R6-CLI-4 | CLI | CSV per-number operations dropped comment and blank rows; `map` gave NA. | Fixed. NA in place. | `Csv_per_number_rows_stay_in_place` |
| R6-CLI-5 | CLI | `printf 'value\n4\n9\n' \| calcx sum` failed on the one-word header. | Fixed: `--header`, and the error on line 1 suggests it. | `Header_options_override_the_guess`, `Messages` |
| R6-CLI-6 (+ R6-ENG-7) | CLI, eng | The `calcx 5 -3` refusal was undocumented, `5 -(3)` subtracted silently, and hints echoed unquoted input. | Fixed. `-(` is refused the same way, suggestions are quoted, and the README documents it. `5 -pi` (parsed as `-p i`) is in the ROADMAP. | `Messages` |
| R6-PU-2 | power user | A short first line (`ls -l`'s `total 24`) stopped `--column` text input. | Fixed. Short lines are missing values; a column that no line has is an error at the end. | `Short_first_lines_are_missing_values` |
| R6-AERO-3 | aero | Closest approaches were reported as roots: `(x-3)^2 + 1e-30` gave 3, and `cosh(x) - 1 + 1e-20` gave 2e-8. | Fixed. f must reach 0 or change sign near the answer: sampling, then a golden-section search for the smallest \|f\|. Even multiplicities still pass. | `Near_misses_are_not_roots`, `Multiple_roots_still_found`, smoke |
| R6-AERO-4 | aero | The exact-constant rule gave 0 for saturated smooth functions: `tanh` at 20 (slope 1.7e-17), `1+exp(-x)` at 50. | Fixed. Probes further out tell a step function (a jump, above 1e-3 of f) from saturation (a tiny change, refused with its bound). | `Saturated_functions_are_refused`, `Step_functions_still_have_slope_zero` |
| R6-PHARMA-3 | pharma | `pt` lost accuracy for df 10³–4×10⁵ (1.5e-9 at 4×10⁵). | Fixed. Hill's expansion from df 10⁴, within 2.5e-13 of mpmath. | `Distributions_and_functions` |
| R6-PHARMA-4 | pharma | Percentiles between ±1e308 overflowed (the median gave 1e308). | Fixed. | `Percentiles_dont_overflow` |
| R6-PHARMA-5 | pharma | `qchisq` above df 10⁷ used Wilson–Hilferty, off by 3.5e-4 in p. | Fixed. Solved through Temme's `pchisq` at any df; agrees with R. | `Distributions_and_functions`, smoke |
| R6-PHARMA-6 | pharma | `-p` printed wrong final digits from 1e13 to 1e15. | Fixed. Rounded and written in `System.Decimal`. | `Precision_rounds_in_decimal` |
| R6-SEC-3 (+ R5-SEC-7) | security | `map` parses were undercharged, especially for programs with many newlines. | Fixed. Charged by the time they take. | — |
| R6-SEC-4 | security | A 60 MB script line used 1.4–2 GB before the length check. | Fixed. Refused before splitting. | `Long_script_lines_are_refused` |
| R5-SEC-9 | security | One huge line uses several times its size in memory. | Partly fixed: the CSV separator sniffer reads at most 1 MB. The readers' copies are in the ROADMAP (bounded by the 64 MiB cap). | — |

### Low

| ID | Finding | Resolution |
|---|---|---|
| R6-CLI-7 | The rules for statements that fail part-way weren't documented. | Documented in help. |
| R6-CLI-8 | The script-mode refusal had wrong wording after a blank line, and the `-5` hint appeared for `*`. | Fixed. |
| R6-CLI-9 | A `#` line in the interactive mode was an error. | Fixed (`Interactive_comments_are_ignored`). |
| R6-CLI-10 | `df`'s two-word "Mounted on" shifted columns silently. | Fixed: a note when a row's width differs from the header's. |
| R6-PU-3 | `echo 2.5 \| calcx round` didn't read stdin. | Fixed (`Round_reads_stdin`). |
| R6-PU-4 | `pmt` gave NaN when (1+r)ⁿ overflowed. | Fixed (`Payments_on_long_terms`). |
| R6-PU-5 | `--column` on text waited for line 2. | Fixed: whitespace text decides from line 1. |
| R6-PU-6 | A misleading column list for all-text first lines. | Fixed: the message says line 1 was read as a header and how to override it. |
| R6-AERO-5, R5-AERO-5 | `x^3` from 0.5 printed 2e-108. | Fixed: where f is subnormal the root is 0 to within \|x\|. |
| R6-AERO-6 | Refusal reasons for `1e30 + x` and `1/x` at 1e-300 are generic. | Deferred (they are refusals, not wrong values). |
| R6-AERO-7 | Root digits beyond the function's conditioning, with no note. | Deferred (ROADMAP). |
| R6-PHARMA-7 | A one-column CSV whose first value was missing was refused. | Fixed (`One_column_with_a_missing_first_value`). |
| R6-PHARMA-8, R6-SEC-6 | `lgamma` near negative integers and at tiny x; overflow at 1e308 was called "undefined". | Fixed. |
| R6-PHARMA-9 | `erfc` from 1 to 1.5 was up to 2.8e-15 off. | Partly: the continued fraction from 1 brings it to 2.4e-15, the floor of computing e^(−x²). |
| R6-PHARMA-10 | `sep=` followed by a tab was ignored. | Fixed. |
| R6-ENG-5 | A one-column file with `;` in its header got a phantom column. | Fixed: `;` and tab detection checks the second line. |
| R6-ENG-6 | The absolute-zero check used the parsed double, not the typed decimal. | Deferred (ROADMAP). |
| R6-ENG-8 | `psig` was suggested as psi; Greek μ was refused. | Fixed: gauge pressures say what to do, and μ is accepted. |
| R6-SEC-5 | Operations were charged 20 steps/µs against evaluation's 35. | Fixed: 35. |
| R6-SEC-6 | `qt(0.5+1e-16, 1e300)` gave 1.57e-12. | Fixed (2.78e-16). |
| R5-CLI-3 gap | `clamp` with a double bound wasn't exact. | Fixed. |
| R5-CLI-7 gap | Unquoted `5 km to mi` got a generic hint. | Fixed: it points to `convert`. |

## Native AOT

- **Diff:** a JIT-versus-AOT comparison of 347 calculus cases (roots, derivatives, integrals, limits, undefined regions and the new refusals) shows no differences.
- **Smoke test:** 58 checks pass on osx-arm64, 6 of them new this round.

## Performance (Native AOT, osx-arm64)

**Regressions vs baseline: none.**

| Workload | Round 1 baseline (p50) | Round 5 (p50) | Round 6 (p50) |
|---|---:|---:|---:|
| Start-up (`--version`) | 5.2 ms | 5.1 ms | 5.3 ms |
| `stats` over 1,000,000 numbers | 709 ms | 687 ms | 697 ms |
| Sum of 1,000,000 numbers | 440 ms | 371 ms | 376 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 580 ms | 571 ms |
| JSON field mean, 250,000 objects | 134 ms | 141 ms | 140 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 169 ms | 168 ms |
| Script, 100,000 statement lines | 280 ms | 358 ms | 361 ms |

The binary is 4.06 MB.

## Sign-off

- No open critical or high findings.
- Every medium finding is fixed, except that memory for one huge line is only partly fixed (R5-SEC-9, bounded by the input cap).
- `dotnet test`: 1,139 tests pass (1,056 before this round).
- `eng/smoke-test.sh`: 58 checks pass.
- JIT-versus-AOT calculus diff: no differences in 347 cases.
- Benchmark: no regressions.

Round 7 re-runs every persona.
