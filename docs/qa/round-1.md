# QA round 1: aerospace, pharma and engineering personas

**Date:** 2026-12-02
**Binary:** calc 2.0.0 (Native AOT, osx-arm64), commit `3c0c157`
**References:** python3 standard library, bc, SciPy 1.18.1, NumPy 2.5.5, mpmath 1.4.1, statsmodels 0.15.0, R 4.6.2

Round 0 was the review of the TypeScript prototype by the security, CLI-expert and power-user personas. Its
findings were fixed in the .NET port, and the port commit message lists them; round 2 re-runs those personas.

**Severity counts.** Most findings were reported by more than one persona and are merged below.

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported | 2 | 9 | 14 | 9 |
| Fixed | 2 | 9 | 13 | 6 |
| Deferred / not a defect | 0 | 0 | 1 | 3 |

## Findings

Tests are in `tests/Calc.Tests/QaRound1Tests.cs` unless noted.

| ID | Sev. | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|---|
| R1-01 | Critical | aero, pharma | `integrate` returned ~0 with exit 0 for periodic integrands (`sin(8x)^2` on [0, π]), narrow peaks, and long PK curves (`10(e^-0.05x − e^-5x)` on [0, 5000] gave 1e-23). | Fixed. Global adaptive Gauss–Kronrod 7/15 over 256 starting panels, with a tanh-sinh fallback. Results rounded to the digits the error estimate supports; refuses when not converged. Adds infinite limits (`inf`, `(-inf)`). | `Integrate_is_robust`, `Integrate_reports_divergence` |
| R1-02 | Critical | eng, aero, pharma | Units matched case-insensitively, so prefixes collapsed: `1 Mg` = 1e-6 kg, `1 Mm` = 0.001 m, `1 NM` = 1e-9 m, `mb` meant megabytes while `kb` meant kilobits. | Fixed. Names of 3+ characters ignore case; shorter symbols must match exactly. Ambiguous symbols are refused with suggestions. NM (nautical mile) and Mg (megagram) added. | `Units_match_scipy_constants`, `Ambiguous_symbols_are_refused` |
| R1-03 | High | aero, eng | `root` reported poles as roots (`tan(x)` on [1, 2], `1/(x−1.3)`). | Fixed. Brent's method plus a check that \|f\| is small at the answer; undefined points inside the bracket are refused. | `Root_refuses_poles` |
| R1-04 | High | aero | `derivative` used a fixed starting step: `sin(1000x)` at 0 gave 16.7. It returned numbers at singular points (`1/x` at 0 gave 296) and kinks (`abs(x)` at 0 gave 0). | Fixed. Ridders' method over seven step scales. Refuses points where f is undefined, non-converging cases, and kinks (left and right slopes differ). Reports only digits supported by the error estimate. | `Derivative_adapts_its_step`, `Derivative_refuses_where_none_exists` |
| R1-05 | High | all three | `-p` rounded half to even (`-p 0 2.5` → 2), but `round()` rounded half away from zero; neither was documented. | Fixed. `-p`, `--sig` and `round()` all round half away from zero on the decimal digits, as SAS ROUND and Excel do. Documented. | `Precision_rounds_half_away_from_zero_like_round` |
| R1-06 | High | eng, aero, pharma | `e`, `phi` and `tau` couldn't be assigned (roughness, LRFD factor, shear stress, eccentricity). The script continued with the constant, giving wrong results such as 809 instead of 450. | Fixed. Variables can shadow constants. A failed assignment in a script stops the script. | `Constants_can_be_reassigned_as_variables`, `A_failed_assignment_stops_the_script` |
| R1-07 | High | pharma | SD defaulted to population; SAS, R, MATLAB and Excel use sample. JSON didn't say which. | Fixed. Sample by default, `--population` for n. `stats` labels the field `sd` or `sd_pop`. | `Standard_deviation_is_sample_by_default_like_sas_and_r`, `Stats_labels_the_definition_and_reports_na` |
| R1-08 | High | pharma | `stats --sample` with n = 1 reported SD 0. | Fixed: NA (JSON `null`). | `Stats_labels_the_definition_and_reports_na` |
| R1-09 | High | pharma, eng | Empty CSV cells, short rows and JSON nulls were dropped silently; no NMISS. Per-row output fell out of line with input. | Fixed. Missing values are counted: a note on stderr, `missing` in `stats`. In per-number mode each missing or invalid value is a per-item error, so JSON stays aligned. | `Missing_values_are_counted_not_silently_dropped`, `InputTests.Csv_short_rows_count_as_missing` |
| R1-10 | High | aero | Scientific-notation literals were exact integers: `1e400*1e-300` overflowed, `ln(10^400)` overflowed, `1e20+1` printed 21 digits. | Fixed. Scientific notation means a double. Exact huge integers work in `ln`, `log*`, `sqrt` and `cbrt`. | `Scientific_notation_is_a_double_not_an_exact_integer` |
| R1-11 | High | pharma | No t, normal or chi-square quantiles or CDFs; no `erf` or `gamma`. | Fixed. Adds `pnorm`, `qnorm`, `pt`, `qt`, `pchisq`, `qchisq`, `erf`, `erfc`, `gamma`, `lgamma`, `expm1` and `log1p`, all within 1e-13 of SciPy. | `Distributions_match_scipy` |
| R1-12 | Medium | pharma | Percentiles were fixed to R type 7, so SAS output couldn't be reproduced. | Fixed. `--type 1..9` (R) and `--pctldef 1..5` (SAS) on `percentile` and `stats`. | `Percentile_types_match_r`, `Pctldef_matches_the_r_type` |
| R1-13 | Medium | eng, aero | Missing unit categories: power, flow, force, torque, density, frequency; Rankine; ΔT; MPa, GPa, ksi, inH2O, km/s, slug and more. | Fixed. 7 categories and about 80 units added, factors checked against `scipy.constants`. `calc units` shows each definition. | `Units_match_scipy_constants` |
| R1-14 | Medium | eng | Temperature conversion was absolute only: a ΔT of 10 °F became −12.2 °C. | Fixed. `dC`, `dF`, `dK` and `dR` difference units. Converting an absolute temperature to a difference is refused with a hint. | `Units_match_scipy_constants` |
| R1-15 | Medium | aero, eng | `root`, `integrate` and the other calculus operations needed the variable to be named x. | Fixed. Any single unknown name is the variable. | `Root_finds_hard_roots` |
| R1-16 | Medium | eng, aero | `1/2a` meant (1/2)·a. | Fixed. Implicit multiplication binds tighter than `*` and `/`, as written math does. | `Implicit_multiplication_binds_tighter_than_division` |
| R1-17 | Medium | eng | `5e` and `1.5e` were read as 5·e. | Fixed: an unfinished exponent is an error with a hint. | `ExpressionTests.Usage_errors` |
| R1-18 | Medium | aero | Trig snapped near-zero results inconsistently (`sin(pi+4e-16)` = 0, `sin(10π)` ≠ 0). Degree mode lost precision on huge angles. | Fixed. Snaps only when the angle is exactly k·π/2 as a double. Degrees are reduced mod 360 first. | `Trig_snaps_only_at_exact_multiples_of_half_pi` |
| R1-19 | Medium | eng, aero | `root` from a poor guess failed (Colebrook from 0.5). Precision was overstated for double roots. | Fixed. Multiplicative bracket search; precision from convergence. | `Root_finds_hard_roots` |
| R1-20 | Medium | pharma | No AUC from time/concentration data. | Fixed. `auc` (trapezoidal, `--logdown`), with pairs from `--column time,conc`. | `Auc_from_pairs_and_columns` |
| R1-21 | Medium | eng, aero, pharma | No user-defined functions, conditionals or interpolation. | Fixed. `f(x) = …`, `if(c, a, b)` (evaluates one branch only), `interp()` and the `interp` operation. | `User_functions_and_if` |
| R1-22 | Medium | eng | No per-row, multi-column CSV formulas. | Fixed. `--column a,b` with several `-` runs once per row. | `CliTests` |
| R1-23 | Medium | aero, eng | No significant-figures output; `-p 3 1.6e-19` printed 0.000. | Fixed. `--sig N` (keeps trailing zeros) and `--sci`. | `Precision_rounds_half_away_from_zero_like_round` |
| R1-24 | Medium | pharma | CSV and JSON data accepted `0x10` and `1_000`; `--column 9` on 4 columns said "no numbers"; duplicate header names were silently resolved. | Fixed. Data files take plain decimals only. Column errors are explicit. | `InputTests` |
| R1-25 | Medium | aero | Silent underflow to 0. | Partly fixed. A literal too small to represent is an error. Computed underflow stays IEEE gradual underflow to 0, which integrands such as e^(−x²) tails rely on. Documented. | `CliTests.Errors` |
| R1-26 | Low | eng, aero | torr was an alias of mmHg (1.4e-7 relative difference). | Fixed: a separate unit, 101325/760 Pa. | `Units_match_scipy_constants` |
| R1-27 | Low | eng, aero, pharma | `year` is Gregorian (365.2425 d) and that wasn't shown; engineers want 8760 h. | Fixed. `calc units` shows definitions; adds `commonyear` (365 d) and `julianyear`. | `Units_match_scipy_constants` |
| R1-28 | Low | eng | `convert 1 ft in in` failed. | Fixed. | `Units_match_scipy_constants` |
| R1-29 | Low | pharma | `stats -p 2` printed `count 2.00`. | Fixed: `-p` doesn't pad exact integers; `--sig` does (`2.000`). | `CliTests.Number_formatting` |
| R1-30 | Low | pharma | `stats 1e308 1e308` overflowed; `geomean` of 1e200s was off by 8e-14. | Fixed. Overflow-safe mean; geometric mean via mantissa and exponent. | `OperationTests` |
| R1-31 | Low | pharma | `area` said it read stdin but didn't. | Fixed for `area` and `perimeter`. | `ExampleTests` |
| R1-32 | Low | pharma | `--seed` hashes the seed as text (`1` ≠ `01`). | Not a defect: documented as intended, since seeds are labels. | — |
| R1-33 | Low | aero, eng | `root`, `integrate` and the like can't be used inside expressions; no unit arithmetic inside expressions (`5 km / 20 min`). | Deferred to ROADMAP (needs a typed expression engine). | — |
| R1-34 | Low | pharma | No by-group analysis; no shuffle or blocked randomisation. | Deferred to ROADMAP. | — |

## Performance (Native AOT, osx-arm64, Apple Silicon)

Two round-1 changes improved throughput:
- **List input is about 2× faster.** Numbers read from input are passed straight to the operation instead of being
  re-parsed.
- **Streaming and script output are 2–3× faster.** stdout is buffered when piped, and flushed at least every
  100 ms so results still stream. Every write is flushed on a terminal.

The baseline for future comparisons is `eng/qa/baseline-osx-arm64.json`.

| Workload | Before round 1 (p50) | After (p50) |
|---|---:|---:|
| Start-up (`--version`) | 5.0 ms | 5.2 ms |
| `stats` over 1,000,000 numbers | 1,272 ms | 709 ms |
| Sum of 1,000,000 numbers | 1,004 ms | 440 ms |
| CSV column sum, 1,000,000 rows | 843 ms | 517 ms |
| JSON field mean, 250,000 objects | 238 ms | 134 ms |
| Primes up to 10^7 piped to `count` | 793 ms | 496 ms |
| Per-number `sqrt`, 100,000 lines to a file | 414 ms | 148 ms |
| Script, 100,000 statement lines | 553 ms | 280 ms |

The binary grew from 3.58 MB to 3.73 MB, mainly from the distributions and new units. Peak memory at start-up is
about 9 MiB. The full table is in `dist/qa/metrics-2.0.0-osx-arm64.md`, from `eng/qa/benchmark.py`.
