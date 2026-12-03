# QA round 2: all six personas

**Date:** 2026-12-02
**Binary reviewed:** calc 2.0.0 (Native AOT, osx-arm64), commit `b2475ed`
**References:** python3 standard library (`fractions`, `decimal`, `statistics`), bc, SciPy 1.18.1, NumPy 2.5.5,
mpmath 1.4.1, pandas 3.1.2, R 4.6.2

Every persona from rounds 0 and 1 reviewed the same build independently: aerospace, pharma, engineering,
security, CLI expert and power user. Each had its brief from `eng/qa/personas/` and the round 1 log. They
re-checked the earlier findings and looked for new ones, especially in round 1's new code.

## Earlier findings re-checked

- **Round 0** (security, CLI expert, power user): every item is fixed, deliberately kept, or deferred, with three
  exceptions.
  - Partly regressed: input memory, calculus work bounds, and deep recursion. User-defined functions undid the
    bounds (R2-SEC-1 to R2-SEC-3). Fixed.
  - The Windows command name is still a decision for the maintainer (R2-CLI-9).
- **Round 1:** these held.
  - Integration, poles, kinks, units, rounding (except `--sig`), sample SD, NA, missing-value counting, R and SAS
    percentile definitions (zero mismatches against R across 9 types × 8 datasets × 21 percentiles), distributions
    in the usual range, AUC, user functions, and data-file strictness.
- **Round 1:** these were only partly fixed and are now done.
  - `--sig` rounding (R1-05 → R2-PHARMA-3).
  - Three-letter unit prefixes (R1-02 → R2-ENG-2).
  - Colebrook roots (R1-19 → R2-ENG-3, caused by R2-AOT-1).
  - `stats` near 1e308 (R1-30).

## Severity counts

| | Critical | High | Medium | Low |
|---|---:|---:|---:|---:|
| Reported (merged) | 1 | 14 | 22 | 30 |
| Fixed | 1 | 14 | 19 | 17 |
| Deferred, decision pending, or not a defect | 0 | 0 | 3 | 13 |

## Findings

Tests are in `tests/Calc.Tests/QaRound2Tests.cs` unless noted. "Smoke" means `eng/smoke-test.sh`, which runs
against the native binary on every CI platform.

### Critical and high

| ID | Sev. | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|---|
| R2-AERO-1 | Critical | aero | `root kep 1`, `derivative kep 1`, `integrate kep 0 1` treated a user function's name as the variable, solving f(x) = x: 0, 1 and 0.5 with exit 0. `root foo 1` did the same for a misspelled name. | Fixed. A user function's name is f; a bare unknown name is refused. | `Calculus_calls_user_functions_by_name` |
| R2-AOT-1 | High | eng, aero (found in triage) | Native AOT only (.NET 10.0.14, osx-arm64): a caught exception left callee-saved floating-point registers corrupted, so callers' doubles came back wrong. Colebrook `root` failed from 0.1–2 in the release binary but not under `dotnet test`. `root "1/sqrt(x) - 5" -0.5 0.5` said "undefined at 1". Reproduced in a 40-line program with no calc code. | Fixed by `FpGuard`: every catch after which numerical code continues happens in an inner method, called from an outer one that saves and restores d8–d15 itself. The reproduction is in `eng/qa/aot-fp-repro`. | Smoke; `Colebrook_converges_from_any_reasonable_guess` |
| R2-ENG-3 | High | eng (R1-19) | Colebrook `root` from ordinary guesses failed with "a pole or a jump". | Fixed: the symptom of R2-AOT-1. | as above |
| R2-ENG-2, R2-AERO-2 | High | eng, aero (R1-02) | Names of 3+ letters ignored case, so `mpa`/`mPa` → MPa, `mhz` → MHz, `mWh` → MWh, `Mbar` → mbar (×10⁹). The suggestions were off by 10⁹ too (`mW` → "did you mean MW"). | Fixed. Folding never changes a prefix letter whose cases are both prefixes (m/M, p/P, z/Z, y/Y); the message names the right spelling. Adds mPa, mW, mN, mJ and GW. | `Prefix_case_is_never_folded`, `Units_added_in_round_two` |
| R2-ENG-1 | High | eng | `a (n2/n1)^3` read as (a·n2/n1)³: the fan law came out 100× too big. `pi(2)^2` = 39.5, `-a(2)^2` = −36. | Fixed. `name(…)` is a call for a function and a product for a variable, constant or parameter, decided while parsing. | `A_name_before_parentheses_is_a_product_unless_a_function` |
| R2-ENG-4, R2-AERO-6 | High | eng, aero | Implicit multiplication bound tighter than `/` even across a space: `1/2 rho v^2` = 1/(2ρv²), `pi/4 D^2` = π/(4D²), and the gas-dynamics `(γ−1)/2 M^2`. | Fixed. Without a space it still binds tightly (`1/2a` = 1/(2a)); with a space it's an ordinary `*`, as textbooks write. | `Spaces_end_tight_implicit_multiplication` |
| R2-AERO-4 | High | aero | `e^-2x` parsed as e⁻²·x, which changed the round-1 PK command to 1.18e8. | Fixed. A signed exponent takes the tight product after it. | `A_signed_exponent_takes_the_product`, `Round_one_pk_integral_reads_as_written` |
| R2-AERO-3 | High | aero | `integrate` returned 0 with exit 0 when every sample missed the feature (`exp(-x^2)` on ±1e6, a peak at 3000 on [0, ∞)). | Fixed: an integrand that was 0 at every sample is refused with a hint to narrow the range. | `Integrals_that_saw_only_zeros_are_refused` |
| R2-AERO-5 | High | aero | `derivative "x^3"` at 1e-10 was 18% off (shown to 10 digits), at 1e-12 it was 0, and at 1e-15 it was 2e9× too big. | Fixed. Steps relative to x as well, and the error estimate includes rounding noise, so it no longer claims false precision. | `Derivatives_at_small_x`, `Results_show_only_trusted_digits` |
| R2-PHARMA-1 | High | pharma | A CSV row longer than its header was read silently: `1,5` (decimal comma) read as 1, and `1,1,234` shifted columns. | Fixed: an error naming the row, with a hint about unquoted commas. | `Long_csv_rows_are_errors`, `InputTests` |
| R2-PHARMA-2 | High | pharma | `--column time,conc` pooled both columns for `stats`/`mean`; `auc --column conc` paired consecutive values. | Fixed. Single-sample statistics refuse several columns; pair operations need exactly two. | `Column_counts_must_fit_the_operation` |
| R2-PU-1 | High | power user | Exact integers became doubles inside user functions, `if()`, `floor`, `round` and comparisons: `mask(60)` was 1.15e18; `2^64+1 == 2^64` was true. | Fixed. The exact evaluator handles user functions, `if()` (exact conditions), `floor/ceil/trunc/round/sign/clamp/sum`; comparisons beyond 2^53 are exact. | `Integers_stay_exact_through_functions_and_comparisons` |
| R2-SEC-1 | High | security | A user function nested inside 150 levels of `sin(…)`, called 63 deep, crashed calc with a stack overflow (SIGSEGV), losing buffered output. | Fixed. Every evaluation step checks the remaining stack (exit 4). | `Nesting_through_user_functions_is_bounded` |
| R2-SEC-2 | High | security | `f(x) = if(x<1, 1, f(x-1) + f(x-1)); f(60)` ran forever; user functions bypassed the calculus budget. | Fixed. One 10⁸-step budget per calculation, charged per node in both evaluators, inside user functions too. | `Work_in_user_functions_is_bounded` |
| R2-SEC-3 | High | security | Text input split a whole line before counting: a 66 MB single line used 5.2 GB. A 66 MB JSON array used 2 GB. | Fixed. Tokens are counted before allocation, locations are built only for errors, and large JSON arrays stream: 516 MB and 962 MB, refused at the value limit. | `Input_limits_apply_before_allocation` |

### Medium

| ID | Persona(s) | Finding | Resolution | Test |
|---|---|---|---|---|
| R2-PHARMA-3, R2-ENG-6, R2-AERO-7 | pharma, eng, aero (R1-05) | `--sig` rounded the binary value (`--sig 3 1.005` = 1.00, `--sig 2 0.125` = 0.12), unlike `-p` and `round()` and contrary to the help. | Fixed: half away from zero on the decimal digits, in text and JSON. | `Significant_figures_round_like_round` |
| R2-PHARMA-4 | pharma | `qchisq` stopped at about 6e-16 in the lower tail (`qchisq(1e-10, 0.5)` should be 1.35e-40). | Fixed. A relative stopping test and a series starting point. | `Distribution_tails_match_r` |
| R2-PHARMA-5 | pharma | `qt`/`qchisq` lost digits as p → 1 (7th digit); `pt` at df ≥ 10⁹ was off by 1e-8. | Fixed. Solved in the tail that keeps its digits; R's large-df form for `pt`. Within 1e-12 of R, and of mpmath where R itself is 2e-8 off (`qt(1e-300, 3)`). | `Distribution_tails_match_r` |
| R2-ENG-5, R2-PU-3 | eng, power user | Temperature conversions via kelvin printed noise: `0 C F` = 31.9999999999999. | Fixed: direct formulas for the common pairs. | `Temperatures_convert_without_noise` |
| R2-AERO-8 | aero | An integrand singular at the upper limit was refused (`1/sqrt(1-x)` on [0, 1]); the lower limit works. | Not a calc defect: doubles near 1 are 1.1e-16 apart, so f can't be sampled closer. Clamping gave wrong digits and made `1/(1-x)` look finite. The refusal now names the cause and the substitution that moves the end to 0. | `A_singular_upper_limit_explains_the_substitution` |
| R2-AERO-9 | aero | Digits reported by `root` depended on how it was called (10 from a guess, 13 from a range). | Fixed. An exact zero at a simple root is full precision. | `Results_show_only_trusted_digits` |
| R2-PU-2 | power user | SD of integers above 2^53 was wrong (`stddev 9007199254740993 9007199254740995` = 2), and `stats` printed the mean with 16 digits. | Fixed. Spread is computed from exact differences; `stats` uses the exact mean and median. | `Spread_of_large_integers_is_exact`, `Stats_fields_are_stable` |
| R1-30 (still open) | pharma | `stats 1e308 1e308` and `stddev` failed with "undefined". | Fixed. Scaled variance, an overflow-safe SD, and an overflow-safe median midpoint. | `Spread_and_median_near_the_double_limit` |
| R2-SEC-4 | security | `modpow` with 10⁵-digit numbers ran over 60 s. `frombase` on 900,000 digits printed 270,000 digits in 22 s. Factoring a 4,096-bit number, and `prevprime 2^4095`, ran 46–60+ s. | Fixed. modpow ≤ 16,384 bits; frombase capped at the digit limit and chunked; Pollard–Brent charged by operand size (0.3 s); next/prevprime sieve to 2^2048 (3.5 s worst). | `Number_theory_is_bounded`, `Frombase_is_capped_and_messages_are_short` |
| R2-SEC-5 | security | A write error (EFBIG, ENOSPC) crashed calc (exit 134) or was taken for a closed pipe (exit 0, truncated output). | Fixed. .NET already ignores EPIPE, so any other write failure is reported on stderr with exit 3. On Unix, a closed pipe also stops calc early (`primes 1e7 \| head` in 0.18 s). | Smoke |
| R2-CLI-1, R2-ENG-7 | CLI, eng | `--sci` changed only numbers ≥ 100 and ignored `-p`. | Fixed: exponent notation for every number; `-p` sets the mantissa's decimals. | `Scientific_applies_to_every_number` |
| R2-CLI-2 | CLI | Contradictory options were resolved silently (`--sig 3 -p 2`, `--population --sample`). | Fixed: errors. `CALC_PRECISION` is only a default, so `--sig` replaces it. | `Contradictory_format_options_are_refused`, `Stats_fields_are_stable` |
| R2-CLI-3, R2-PU-6 | CLI, power user | Notes on stderr couldn't be turned off (amr has `-q`). | Fixed: `-q/--quiet`; `--check` prints none. | `Quiet_suppresses_notes` |
| R2-CLI-4 | CLI (round 0 #12) | `--column` without input data was ignored; piped CSV with `--column` was read as text. | Fixed. An error when there's no input; piped data with `--column` is CSV and with `--field` JSON Lines. | `Column_options_need_input_data` |
| R2-CLI-5 | CLI | `calc --check` on a terminal opened interactive mode. | Fixed: a usage error. | `Bare_check_on_a_terminal_is_an_error` |
| R2-CLI-6 | CLI | Tab completed functions with a space; `:vars` didn't list functions. | Fixed for both. Interactive completion of units and option values is deferred. | `ReplTests` |
| R2-CLI-7 | CLI | `stats` renamed `sd` to `sd_pop`, and `invalid` came and went, so scripts broke. | Fixed: fixed keys plus `sd_definition`. `calc units -o json` gains numeric `factor` and `base`. The other JSON shape points are deferred. | `Stats_fields_are_stable` |
| R2-CLI-8, R2-PU-9 | CLI, power user | `--sig` padded counts (`n 4.00`, `primes` → `2.0`). | Fixed: exact integers are never padded. | `Counts_are_not_padded` |
| R2-CLI-10 | CLI | Every terminal run wrote `ESC[?1h ESC=` (keypad mode) and never reset it. | Fixed. On Unix calc writes through file descriptors, not .NET's console streams; interactive mode resets keypad mode on exit. | Smoke |
| R2-PU-5, R2-CLI-11 (+ eng missing #1) | power user, CLI, eng | No expression per input line or CSV row. | Fixed: `calc map "<expression>"` (text: `x`, `x1…`; CSV: columns by name; JSON Lines: fields). | `Map_evaluates_an_expression_per_record` |
| R2-CLI-9 | CLI (round 0 #2) | On Windows, the `calc` command runs System32's Calculator first. | **Decision pending** (maintainer): keep `calc` with the documented alias, add a Windows-only name, or rename. | — |
| R2-PHARMA-10 | pharma | Under `--population`, `se` used sd_pop/√n and `gcv` stayed sample, undocumented. | Fixed. `se` always uses the sample SD (SAS STDERR); `cv` and `gcv` follow the definition. | `Stats_fields_are_stable` |

### Low

| ID | Persona(s) | Finding | Resolution |
|---|---|---|---|
| R2-PHARMA-6 | pharma | `qt(1e-300, 1)` = −1.3e154; `qnorm(0)` said "overflow". | Fixed: closed forms for df 1 and 2, and named infinities. `Distribution_tails_match_r`, `Infinite_quantiles_are_named` |
| R2-PHARMA-7 | pharma | Percentiles 1 ulp outside [min, max]. | Fixed. `Percentiles_stay_within_the_data` |
| R2-PHARMA-8 | pharma | `NA` was the Avogadro constant, while stats print NA for missing. | Fixed: the constant is `N_A`. `Avogadro_is_n_a_not_na` |
| R2-PHARMA-9 | pharma | `auc` accepted duplicate times and negative concentrations. | Fixed: errors. `Auc_rejects_data_errors` |
| R2-ENG-8 | eng | `--sig 3 1500` → `1.50e3`. | Fixed: positional up to 1e15. |
| R2-ENG-9 | eng | inHg wasn't mmHg × 25.4 (1.1e-7). | Fixed: both conventional. `Units_added_in_round_two` |
| R2-ENG-10, R2-CLI-12 | eng, CLI | `interp()` extrapolates while the `interp` operation refuses. | Not a defect: the function is the line through two points. Both help texts say so; percentile help and pair notes corrected. |
| R2-ENG-11, R2-PU-7, R2-AERO-12, R2-CLI-13 | several | `fact(n) = …` said "can't be assigned"; `fact` undocumented; `f(x, x)` accepted; `CALC_ANGLE=degrees` refused. | Fixed. `Function_definitions_are_checked`, `Calc_angle_accepts_full_words` |
| R2-PU-4 | power user | `percentile 99` printed `81.5203800000001`. | Fixed with R2-PHARMA-7's interpolation. |
| R2-SEC-6 | security | A FIFO at the history path hung interactive start-up. | Fixed: only non-empty files are opened; shared folders are skipped on load too. |
| R2-SEC-7 | security | Signing repackaged the local README/LICENSE; attestations weren't bound to the tag; extra draft assets weren't checked. | Fixed in `eng/finish-release.sh` and `eng/sign-macos.sh`. |
| R2-SEC-8 | security | Tests (third-party packages, unlocked) ran in the job that builds the shipped binary. | Fixed: a separate test job; `packages.lock.json` with locked-mode restore. |
| R2-SEC-9 | security | `mode` on 8M distinct values used 3.7 GB. | Fixed: sort and count runs. `Mode_counts_runs` |
| R2-SEC-10, R2-SEC-11 | security | `DOTNET_DbgEnableMiniDump` undocumented; attestation docs claimed too much. | Fixed in SECURITY.md and README. |
| R2-SEC-12 | security | JSON `1e999` read as ∞; errors echoed 44 KB of input. | Fixed: invalid value; messages shortened. U+2028/U+200B escaping is deferred. |
| R2-PU-11 | power user | Debian/Ubuntu `calc` (apcalc) clash not mentioned. | Fixed in README. |
| R2-AERO-10, R2-AERO-11 | aero | `root` diagnostics when f has no sign change; `limit` at ±∞. | Deferred (ROADMAP). Part of R2-AERO-10 was R2-AOT-1. |
| R2-PU-8 | power user | `interp` over a stream of x against a table file. | Deferred (ROADMAP). |
| R2-PU-10 | power user | No hint when a finance rate looks like a percent. | Deferred (ROADMAP). |
| R2-CLI-6/7/13 (rest) | CLI | Usage line naming the alias; option-scope messages; list/units JSON wrapper; unit and option completion. | Deferred (ROADMAP). |
| Missing capabilities | pharma, eng, aero, power user | NCA summary, `--by`, CIs, missing tokens; gauge pressures, viscosity, acceleration, data rates; unit-suffixed input. | Deferred (ROADMAP). |

Known residue: `derivative "x abs(x)" 0` prints 2e-9 (true value 0). The function isn't twice differentiable at
0, so Ridders' extrapolation can't remove the error. The result is within the reported precision but not 0.

## Performance (Native AOT, osx-arm64, Apple Silicon)

`python3 eng/qa/benchmark.py dist/bin/calc --baseline eng/qa/baseline-osx-arm64.json`: **regressions vs baseline:
none.**

| Workload | Round 1 (p50) | Round 2 (p50) |
|---|---:|---:|
| Start-up (`--version`) | 5.2 ms | 5.2 ms |
| `stats` over 1,000,000 numbers | 709 ms | 682 ms |
| Sum of 1,000,000 numbers | 440 ms | 362 ms |
| CSV column sum, 1,000,000 rows | 517 ms | 533 ms |
| JSON field mean, 250,000 objects | 134 ms | 138 ms |
| Per-number `sqrt`, 100,000 lines | 148 ms | 153 ms |
| Script, 100,000 statement lines | 280 ms | 323 ms |
| Primes up to 10^7 (sieve) | 496 ms | 426 ms |
| `calc primes 10000000 \| head -1` | runs to completion | 0.18 s (stops at the closed pipe) |

The script workload is 15% slower. Each statement now tries exact evaluation (R2-PU-1), and each node pays for
the step budget and stack check (R2-SEC-1/2). That's well within the 50% tolerance. The binary grew from 3.73 MB
to 3.84 MB. Memory at start-up is about 9 MiB. Peak memory on hostile input is now bounded, at roughly 100 bytes
per value up to the 10-million-value limit.

## Sign-off

- No open critical or high findings.
- Every medium finding is fixed, explained as not a defect (R2-AERO-8), or waiting on the maintainer's
  decision (R2-CLI-9).
- `dotnet test`: 822 tests pass (697 before this round). `eng/smoke-test.sh`: 35 checks pass on osx-arm64.
- Benchmark: no regressions.

Round 3 re-runs every persona against the fixed build, as `eng/qa/README.md` requires after a round with fixes.
