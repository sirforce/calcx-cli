# Roadmap

This is where CalcX is headed. It's a plan, not a promise. Ideas and pull requests are welcome; open an issue to
discuss larger changes first.

## Before the first public release

- [x] Publish the repository as `sirforce/calcx-cli`, with `main` as the default branch and the TypeScript
  implementation kept on the `typescript` branch.
- [x] Settle the command name: `calcx` everywhere (no clash with Windows' `calc.exe`, Homebrew's `calc` or
  Debian's apcalc).
- [ ] Publish 2.0.0: GitHub release, Homebrew formula in `sirforce/homebrew-tap`, NuGet tool with trusted
  publishing, first winget submission.
- [ ] Move macOS signing into CI (certificate and notary key as secrets of the `release` environment).
- [ ] Authenticode signing for the Windows binaries.

## Later

- `root`, `integrate` and friends callable inside expressions, and unit arithmetic inside expressions
  (`5 km / 20 min in mph`), from QA round 1 (R1-33). Both need a typed expression engine.
- By-group statistics, and shuffle and blocked randomisation lists (R1-34).
- Numbers with unit suffixes in input (`12.5ms`, `4.2G`, `1,234.50` with `--thousands`) and human-readable
  output (`--human`: `1.2 GiB`).
- Durations: parse `1h30m`, print `HH:MM:SS`.
- F, binomial and Poisson distributions; upper-tail probabilities.
- `amortize`: a loan schedule as a table (text, CSV and JSON).
- Exact rational and decimal arithmetic as an option (`--exact`), so 0.1 + 0.2 == 0.3.
- Units inside expressions (`5 km / 20 min in mph`), and currency conversion from a rates file.
- Several CSV columns and group-by (`--column amount --by region`).
- Correlation and linear regression over pairs of columns.
- A `range` generator (`calcx seq 0 1 0.1`) and random hex, bytes and UUIDs for test data.

### From QA round 2 (deferred, low severity; see docs/qa/round-2.md)

- Pharmacokinetics: λz and terminal half-life, AUC0–∞, %AUCextrap, Cmax/Tmax (an NCA summary); per-subject
  `--by`; confidence intervals for the mean and geometric mean (`stats --alpha`); configurable missing-value
  tokens (`NA`, `.`, `BLQ`) counted as missing; `stats` on an all-missing column reporting n = 0 (R2-PHARMA).
- Engineering units: gauge and absolute pressure (psig/psia, barg/bara), `kBtu/h`, `L/h`, `rad/s`, `rps`; viscosity, thermal conductivity, heat-transfer
  coefficient and specific heat; acceleration, mass flow and impulse; `kft`; data rates (`Mbps`, `MB/s`)
  (R2-ENG, R2-AERO, R2-PU).
- Better `root` diagnostics when f has no sign change (R2-AERO-10; partly done by later rounds' specific
  refusals).
- `interp` reading a stream of x values against a table file (R2-PU-8).
- A hint when a finance rate looks like a percent (`fv 5 10 1000`) (R2-PU-10).
- CLI polish: the Usage line naming the alias typed; option-scope messages (`--type applies to percentile
  and stats`); `-help`/`-v` suggesting `--help`/`-V`; `calcx list -o json` and `calcx units -o json` wrapped in
  `{"result": …}`; a JSON form for function definitions; interactive completion of units and option values;
  shell completion of only the source unit's category (R2-CLI-6, R2-CLI-7, R2-CLI-13).

### From QA round 3 (deferred; see docs/qa/round-3.md)

- `map` over a JSON array streams element by element (today it parses the whole array, up to the 64 MiB limit)
  and turns a long line's tokens into numbers as they're read (R3-SEC-3, R3-SEC-6).
- `map` with string columns (`sex == "F"`), several results per record, and named outputs (R3-PHARMA).
- Short-option bundling (`-dq`, `-qp2`), and a `map "-x"` hint that shows `--` (R3-CLI-10, R3-CLI-11).
- Interactive mode: F1 for syntax help and Ctrl+Space for completion, as in amr-cli; `:vars` showing function
  bodies (R3-CLI-9).
- Built-in function names usable as variables (`gamma = 62.4`, the specific weight) (R3-ENG).
- A warning for `e^2x` (read as e²·x, while `e^-2x` is e^(−2x)) (R3-AERO-10).
- `--sig` wider than a calculus result's trusted digits (R3-AERO-11).
- Windows: stop early when the reader closes the pipe (the console stream hides it there) (R3-SEC informational).
- Pin the AOT toolchain (ILCompiler package hashes, an exact SDK) so the FpGuard workaround is checked against a
  known compiler (R3-SEC informational).

### From QA round 4 (deferred; see docs/qa/round-4.md)

- `root`, `integrate`, `derivative` and `convert` inside expressions and scripts (Kepler's equation in a
  trajectory script; unit conversions in a sizing script) (R4-AERO, R4-ENG).
- Gauge and absolute pressures (psig, psia, barg, bara) as distinct quantities, and inH2O at 60/68 °F for HVAC
  tables (today's inH2O is the 4 °C conventional value) (R4-ENG-5).
- Completion of operation aliases (`su` → `sum`); `:quit` and `:history` not saved to history; `a = 1 < 2`
  printing `true` (R4-CLI-11, R4-CLI-12).
- `map` with several results per record (R4-PU, R4-PHARMA).
- Subnormal integrals to full precision (`integrate 1e-320 0 1`) (R4-AERO-10).


### From QA round 5 (deferred; see docs/qa/round-5.md)

- Mass flow (kg/h, lb/h, kg/s), `m3/d`, `gpd`, `MLD`, `l/h`, `mm3`, `dm3`, `^` exponents in unit names (`m^3/h`),
  `MMBtu/h`, `kBtu`, `bhp`, `kcal/hr`, `mg/L`, `kgf/mm2`, `N/cm2` (R5-ENG missing capabilities). `psia` is
  plain psi for now; gauge pressures stay deferred.
- Reading decimal commas (`36,6`) as an option for European exports (R5-ENG-5; the hint now says how to convert).
- The all-caps prefix rule (`MMHG` accepted, `MBAR` refused; two-letter `HP`, `KW`) (R5-ENG-7); `ft·lb` is energy
  while `ft-lb` is torque, as documented (R5-ENG-6).
- Leading-operator continuation in scripts read line by line: refused today, since it would delay each result
  by a line (R5-CLI-2, R5-PU-5).

### From QA round 6 (deferred; see docs/qa/round-6.md)

- A note when a root's digits exceed the function's conditioning (near-parabolic Kepler), and an `expm1` hint for
  `exp(x) − 1` roots (R6-AERO-7).
- The absolute-zero check on the typed decimal rather than the parsed double (`-459.67000000000001 F`) (R6-ENG-6).
- Memory for single lines of tens of megabytes in the text readers (R5-SEC-9, bounded by the 64 MiB input cap).
- `calcx 5 -pi`: `-pi` is parsed as `-p i`; quote negative expressions (R6-CLI-6, R6-PU-6).
- Concentration units (`mg/dL`, `ug/L`, `ng/L`) and upper-tail `pchisq`/`pt` (R's `lower.tail = FALSE`) (R6-PHARMA).
- `root` from a guess where f overflows (`sinh(x − r)` more than 710 away).

### From QA round 7 (deferred; see docs/qa/round-7.md)

- Refusal reasons for `1e30 + x` and `1/x` at 1e-300 (generic today) and a conditioning note for roots
  (R6-AERO-6/7, still open).
- `pt`/`qt` between df 5×10³ and 10⁴ are within 1e-11 (the continued fraction); `erfc` from 1 to 1.5 within
  2.4e-15 (R7-PHARMA-3, R6-PHARMA-9).
- A note when piped stdin is ignored because the operation was given its arguments (`seq 3 | calcx log 2`)
  (R7-PU-6); it would misfire in `while read` loops, whose stdin is the loop's.
- Unit gaps: `µl`, `μin`, `kw`, short ton, mass flow, dynamic viscosity (R7-ENG-11).
- `-p` on values beyond 2⁵³ prints the shortest exponent form, not the requested places (R7-PHARMA-8).
- Whitespace text whose first line mixes names and numbers is read as data (`region 2023 2024`); `--header`
  settles it (R7-PU-7).

### From QA round 8 (deferred; see docs/qa/round-8.md)

- `isna()` in `map`, so steps such as imputing BLQ as LLOQ/2 can be written (R8-PHARMA).
- NONMEM-style exclusion records (`C` in the first column) as an option (`--comment-prefix`) (R8-PHARMA-8).
- A `"dropped_rows"` list in JSON output, so an audit trail survives `-q` (R8-PHARMA; `--strict` covers the
  validated case today).

Known limits that aren't planned work are in [docs/known-limitations.md](docs/known-limitations.md).
