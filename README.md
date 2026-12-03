# CalcX

[![CI](https://github.com/sirforce/calcx-cli/actions/workflows/ci.yml/badge.svg)](https://github.com/sirforce/calcx-cli/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**CalcX** is a calculator for the command line, scripts and pipelines. Type an expression, name one of 122
operations, or pipe numbers in. It is a single native executable of about 4 MB with no runtime to install, and
it starts in a few milliseconds, so calling it in a loop is fine. It gives you:

- **Expressions that read like math:** `calcx "2pi * 3^2"`, `calcx "r = 3; pi * r^2"`, `calcx "5! / 3!"`.
  - 59 functions, including the normal, t and chi-square distributions, `erf` and `gamma`.
  - User-defined functions, `if()`, comparisons, bitwise operators and hex/binary/octal literals.
  - Physical constants: `g0`, `c0`, `mu_earth`, `Rgas` and more.
- **Exact integers at any size:** `calcx 2^128`, `calcx factorial 50`, `calcx isprime 2^89-1`,
  `calcx factor 2^64+1` and `calcx sum 9007199254740993 1` give every digit, not a rounded float.
- **Operations for real work:**
  - statistics with SAS/R-compatible definitions, including NMISS, p90/p95/p99 and percentile types
  - AUC from time/concentration data, table interpolation
  - percentages, loans and investments (pmt, npv, irr)
  - number theory, number bases (with two's complement), sequences, geometry
  - robust numerical calculus that refuses rather than guesses
  - seeded random numbers
- **198 units in 18 categories:** length, area, volume, mass, time, speed, flow, force, torque, pressure, energy,
  power, density, frequency, data, temperature, temperature difference and angle. For example
  `calcx convert 1000 cfm m3/h` and `calcx convert 10 dF dC`.
- **Units with case-sensitive symbols:** `Mm` is megametre and `mm` millimetre, `MPa` megapascal and `mPa`
  millipascal, so prefixes never collapse; `CFM`, `Btu` and `PSI` are fine in any case.
  Temperature *differences* have their own units.
- **Built for pipes:** `seq 100 | calcx sum`, `cut -d, -f3 data.csv | calcx stats`,
  `calcx mean -i data.csv --column price`, `tail -f latency.log | calcx convert - ms s`. Output is raw, text or
  JSON, results stream as input arrives, and exit codes are documented, so `calcx --check "$load > 4"` works in
  an `if`.
- **An interactive mode** with variables, `ans`, Tab completion and history.
- **Safe by design:** input is parsed, never executed, and every operation has limits, so no argument or input
  file can hang CalcX or exhaust memory. It has no dependencies, needs no network access and sends no telemetry.

```text
$ calcx "(1 + sqrt(5)) / 2"
1.61803398874989
$ calcx pmt 350000 0.065/12 360 -p 2
2212.24
$ calcx convert 72 F C
22.2222222222222
$ calcx 2^100
1267650600228229401496703205376
$ seq 1000 | calcx percentile 50,95,99 -
500.5, 950.05, 990.01
$ calcx --hex --bits 32 "(-1)"
0xffffffff
$ calcx
calcx 2.0.0 — type :help for help, Tab to complete, ↑/↓ for history, :quit to exit
calcx> rate = 0.07 / 12
calcx> pmt 25000 rate 60
495.029963508738
calcx> ans * 60 - 25000
4701.79781052431
```

## Contents

- [Install](#install)
- [Quick start](#quick-start)
- [Expressions](#expressions)
- [Operations](#operations)
- [Scripting and pipelines](#scripting-and-pipelines)
- [Interactive mode](#interactive-mode)
- [Shell completion](#shell-completion)
- [Precision](#precision)
- [Windows](#windows)
- [Configuration reference](#configuration-reference)
- [Upgrading from 1.x](#upgrading-from-1x)
- [Contributing, security and license](#contributing-security-and-license)

## Install

| Method | Command |
|---|---|
| Homebrew (macOS, Linux) | `brew install sirforce/tap/calcx-cli` |
| .NET tool (needs the .NET 10 runtime) | `dotnet tool install --global calcx-cli` (coming soon; the `.nupkg` is on each release now) |
| winget (Windows) | `winget install sirforce.calcx-cli` (coming soon) |
| Standalone binary | Download `calcx-<version>-<platform>` from [Releases](https://github.com/sirforce/calcx-cli/releases) and put `calcx` on your `PATH`. |
| From source | `git clone https://github.com/sirforce/calcx-cli && cd calcx-cli && dotnet run --project src/CalcX -- --help` |

The release binaries are Native AOT executables for Windows, macOS and Linux on x64 and arm64. Each is a
single file of about 4 MB that needs no .NET runtime. The macOS binaries are signed with a Developer ID and
notarized by Apple. The Windows binaries aren't code-signed yet, so SmartScreen may ask before the first run
(More info → Run anyway); check them against `SHA256SUMS.txt` or their attestation. Every release has `SHA256SUMS.txt` and
[build provenance attestations](https://docs.github.com/actions/security-guides/using-artifact-attestations):
run `gh attestation verify <file> --repo sirforce/calcx-cli`. That works for the Linux and Windows archives and
the `.nupkg`. The macOS archives are re-signed after CI, so check them against `SHA256SUMS.txt`; `CI-SHA256SUMS.txt`
lists the attested originals. The two checksum files themselves aren't attested.

> The command is `calcx`, not `calc`, so CalcX installs alongside Windows' Calculator (`calc.exe`), Homebrew's
> `calc` formula and the Debian/Ubuntu `calc` package (apcalc). If you'd like to type `calc`, add an alias:
> `alias calc=calcx`.

## Quick start

```sh
calcx "2 * (3 + 4)"                  # an expression (quote it so the shell leaves * ( ) alone)
calcx 2 + 2                          # unquoted works when the shell has nothing to interpret
calcx sqrt 2                         # an operation and its arguments
calcx mean 4 8 15 16 23 42
calcx convert 26.2 mi km
calcx -d sin 30                      # degrees
calcx --hex "0xff + 1"               # 0x100
calcx fib --sequence 10              # F(0) … F(10)
calcx help convert                   # help for one operation, with examples
calcx list                           # every operation
calcx                                # interactive mode
```

Arguments to operations are expressions too, so you can write the numbers the way you think of them:

```sh
calcx pmt 250000 0.065/12 "30*12"    # monthly rate and number of months
calcx distance 0 0 "sqrt(2)" "sqrt(2)"
calcx sin "(-pi/2)"                  # a negative expression goes in parentheses (or after --)
```

`%` is the remainder operator, not percent: write 6.5% as `0.065` or `6.5/100`. CalcX says so if you forget.

## Expressions

| | |
|---|---|
| Numbers | `42` `3.14` `.5` `6.02e23` `1_000_000` `0xff` `0b1010` `0o17` |
| Arithmetic | `+` `-` `*` `/` `%` (remainder) `^` or `**` (power, right-associative) `n!` |
| Implicit multiplication | Without a space (`2pi`, `3x^2`, `2(1 + 2)`) it binds tighter than `*` and `/`: `1/2a` is `1/(2a)`. With a space it's an ordinary `*`, as textbooks write: `1/2 rho v^2` is ρv²/2, `pi/4 D^2` is πD²/4. |
| Powers | `^` or `**`, right-associative; `-2^2` is −4; a signed exponent takes the product after it: `e^-2x` is `e^(-2x)` |
| `name(…)` | A call when `name` is a function, a product when it's a variable or constant: `a(n2/n1)^3` is a·(n2/n1)³ |
| Comparison and logic | `<` `<=` `>` `>=` `==` `!=` `&&` `\|\|` `!`, giving `true` or `false`. Comparisons don't chain (`a < b && b < c`), and an exact integer compares exactly with a double (`2^53 + 1 > 9007199254740992.0`). |
| Bitwise (integers) | `&` `\|` `~` `<<` `>>` and `xor(a, b)` (`^` is power, not xor) |
| Variables | `r = 3; pi * r^2`; a variable may reuse a constant's name (`e = 0.00015`); `ans` is the previous result |
| Functions you define | `f(x) = x^2`, `hyp(a, b) = sqrt(a^2 + b^2)`; `if(cond, a, b)` evaluates only the branch it picks. A name is a variable or a function, not both. Statements are separated by `;` or a newline, and each prints its result (`calcx "sqrt(4); sqrt(9)"` prints 2 and 3). |
| Integer division | `idiv(a, b)`, `floor(a / b)`, `ceil(a / b)`, `trunc(a / b)`: exact for integers of any size |
| Constants | `pi` / `π`, `tau`, `e`, `phi`, `g0`, `c0`, `grav`, `mu_earth`, `r_earth`, `mu_sun`, `au`, `N_A`, `kB`, `Rgas`, `sigma_sb`, `h_planck`, `qe`, `atm0` |

Functions: `abs sign sqrt cbrt nthroot(x, n) pow exp expm1 ln log(x[, base]) log1p log2 log10 hypot`,
`sin cos tan asin acos atan atan2(y, x) sinh cosh tanh asinh acosh atanh deg rad`,
`floor ceil trunc round(x[, digits]) clamp(x, lo, hi) interp(x, x0, y0, x1, y1) min max sum mean avg`,
`mod gcd lcm factorial ncr npr isprime xor`, `erf erfc gamma lgamma`,
`pnorm(x[, mean, sd]) qnorm(p[, mean, sd]) pt(t, df) qt(p, df) pchisq(x, df) qchisq(p, df)`.
Distributions give lower-tail probabilities, as in R: `calcx "qt(0.975, 11)"` → 2.20098516009164.
Run `calcx help expressions` for the full reference.

`-2^2` is `-4` and `2^3^2` is `2^9`, as in mathematics. Integer-only expressions are exact at any size.
Scientific notation (`6.02e23`) is a double, as a measured value should be.

## Operations

| Category | Operations |
|---|---|
| Arithmetic | `add` `subtract` `multiply` `divide` `idiv` `pow` `max` `min` `mod` |
| Math functions | `sqrt` `cbrt` `nthroot` `abs` `sign` `exp` `ln` `log` `log2` `log10` `sin` `cos` `tan` `asin` `acos` `atan` `atan2` `sinh` `cosh` `tanh` `asinh` `acosh` `atanh` `deg` `rad` `floor` `ceil` `trunc` `round` `hypot` `clamp` |
| Statistics | `mean` `median` `mode` `stddev` `variance` `range` `count` `geomean` `percentile` `stats` `auc` |
| Percentages | `whatpercent` `percentof` `percentchange` `addpercent` `subtractpercent` `reversepercent` |
| Finance | `fv` `pv` `pmt` `compound` `apr` `apy` `roi` `cagr` `npv` `irr` |
| Number theory | `isprime` `primefactors` `divisors` `nextprime` `prevprime` `primes` `totient` `gcd` `lcm` `modpow` `modinv` `congruent` `crt` |
| Combinatorics | `factorial` `combine` `permute` |
| Sequences & series | `fibonacci` `fibonaccisum` `arithmetic` `geometric` `sumarithmetic` `sumgeometric` `triangular` `series` `taylor` `harmonic` `zeta` |
| Number bases | `tobinary` `tooctal` `tohex` `frombinary` `fromoctal` `fromhex` `tobase` `frombase` |
| Geometry | `distance` `midpoint` `slope` `area` `perimeter` `circlearea` `circumference` `hypotenuse` `interp` |
| Units | `convert` (see `calcx units`) |
| Calculus | `derivative` `integrate` `root` `limit` `maximize` `minimize` |
| Random | `random` `randomint` `randomlist` |
| Expressions | `eval` |

Many operations have shorter aliases: `sum`, `avg`, `sd`, `factor`, `choose`, `fib`, `solve` and more.
`calcx help <operation>` shows the usage, options and examples. Every example in the help is run by the test
suite.

**Statistical definitions:**
- **SD and variance** are *sample* statistics (n − 1) by default, as in SAS, R, MATLAB and Excel; `--population`
  divides by n.
- **`stats` labels which one it used** in `sd_definition` (`sample` or `population`). Its fields are always the
  same: `n`, `missing` (NMISS), `invalid`, `sum`, `mean`, `sd`, `se`, `cv`, quartiles, `p90`/`p95`/`p99`,
  `min`/`max`, the geometric mean and the geometric CV, with `NA` (JSON `null`) where a statistic can't be
  computed. `se` always uses the sample SD (SAS STDERR); `cv` and `gcv` follow `--population`.
- **Percentiles** default to R type 7 (Excel PERCENTILE.INC). `--type 1..9` picks any of R's definitions and
  `--pctldef 1..5` any of SAS's (SAS's default is `--pctldef 5`).

```sh
calcx stats 3 1 4 1 5 9 2 6          # n, missing, mean, sd, se, cv, quartiles, p90/p95/p99, min/max, gmean, gcv
calcx stats --pctldef 5 -i pk.csv --column conc   # percentiles as PROC UNIVARIATE computes them
calcx auc --logdown -i pk.csv --column time,conc  # AUC, linear up / log down
calcx interp 2.5 1 10 2 20 3 25      # 22.5: linear interpolation in a table
calcx percentile 95 -i latency.txt   # the 95th percentile of a file of numbers
calcx irr -10000 3000 4200 6800      # 0.163405600688989 (a rate: 16.3%)
calcx factor 600851475143            # 71, 839, 1471, 6857
calcx modpow 4 13 497                # 445, exact for integers of any size
calcx --bin --bits 8 -- -3           # 0b11111101 (two's complement)
calcx convert 100 kph mph            # 62.1371192237334
calcx integrate "exp(-x^2)" -10 10   # 1.77245385091 (√π)
calcx root "cos(x) - x" 0 1          # 0.73908513321516
calcx limit "sin(x)/x" 0             # 1
calcx limit "(1 + 1/x)^x" inf        # 2.7182818
calcx --seed 42 randomlist 5 1 6 --int
```

## Scripting and pipelines

**Input.** Numbers come from arguments, piped stdin, or a file:

| | |
|---|---|
| `seq 100 \| calcx sum` | With no arguments, a list operation reads every number on stdin. |
| `seq 5 \| calcx sqrt` | With no arguments, a single-number operation runs once per number, one result per line. |
| `cat temps.txt \| calcx convert - F C` | `-` marks where each piped number goes. |
| `cat flows.txt \| calcx npv 0.08 -` | A `-` in the list position: the piped numbers are the list. |
| `printf '3 4\n6 8\n' \| calcx distance 0 0 - -` | Several `-`: each line supplies their values in order. |
| `calcx mean -i data.csv --column price` | `--input` reads a file: text, CSV, TSV, JSON or JSON Lines (by extension, or `--input-format`). CSV columns are chosen by header name or number (from 1). JSON values are chosen by `--field` (`a.b` for nested). |
| `printf 'x = 2\nx^10\n' \| calcx` | With no operation, each line of stdin is evaluated, so a file of calculations is a script. `#` starts a comment. `calcx -f file` does the same. |
| `seq 5 \| calcx map "x * 1.5"` | An expression per input line: `x` is the line's first value, and `x1`, `x2`, … are all of them (`--column` picks which). One output line per input line: `NA` where a record fails, and for blank and comment lines. Exact integers. `calcx help map` has the details. |
| `calcx map "qty * price * (1 - discount)" -i sales.csv` | An expression per CSV row, with the columns by header name (and `x1`, `x2`, … by position). JSON Lines records work too, by field name. Several statements run per record: `map "q = 0.5 * rho * v^2; q / 1000"`. |

Arguments and input are never silently mixed. Combining them needs a `-` to mark the input's place, which is
what lets a `while read` loop call CalcX safely. Text input is split on whitespace (`--delimiter` changes
that). Values are parsed strictly: `12abc` or `1,000` is an error that names the line and item, and
`--skip-invalid` passes over such values without an error (`NA` in their place for operations that give one
result per value, so `paste` stays aligned). Single-number results stream as input arrives. Summing or
counting no numbers gives 0.

**Data files:**
- **Missing values** (empty cells, short rows, JSON nulls) are left out and counted, as a note on stderr or as
  `missing` in `stats`. They are never silently dropped. `-q` turns the notes off.
- **A row longer than the header is an error:** an unquoted `1,5` or `1,234` would shift the columns.
- **`--column a,b` reads several columns:** pairs for `auc`, `area` or `interp`, which need exactly two
  (`calcx auc -i pk.csv --column time,conc`), or one call per row when there are several `-`. For example,
  `calcx multiply - - -i fans.csv --column cfm,sp` gives one result per fan. A single-sample statistic such as
  `mean` refuses several columns rather than pool them.
- **Input whose format isn't given is sniffed** (piped data, or a file without a known extension) when
  `--column`, `--field` or `map` needs to know: past any `#` comment lines, a tab means TSV, a comma (or the
  `--delimiter`) CSV, `[` a JSON array and `{` JSON Lines; otherwise whitespace-separated text, whose fields
  `--column 2` numbers. `--input-format` overrides.
- **The first row is a header** in CSV when every cell is a name. A first row of only numbers is data. A first
  row that mixes names with numbers (`subj,2023,2024`, `subject,0.5,1,2,4`, `AHU-1,TBD,1.5`) could be either,
  and no rule from the values gets every real file right, so calcx asks: **pass `--header` or `--no-header`**
  (or name the column with `--column`). Piped CSV is read exactly as the same file would be; the one exception is
  tab- or space-separated tool output that starts with a number and whose first two rows have the same shape
  (`du`'s `100⇥src`), which is data. A first row of only numbers that `--column` names (`--column 101` over
  `101,102,103`) is refused as ambiguous too. Lab values such as `BLQ` or `<LLOQ` are data, not names. In
  whitespace text (`ps`, `df`, `du`, `uniq -c`) only an all-text first line is a header, so
  `du -k | calcx sum --column 1` counts every line, and `--column` can name a column:
  `ps -axo pid,rss | calcx sum --column RSS`. When the rows have one item more than the header (`free`'s
  `Mem:` label), names are counted from the right. A numeric `--column 4` that is also another column's name
  is refused as ambiguous, and names are compared as numbers (`2` and `2.0` are the same name). A name with a
  comma in it is chosen quoted (`--column '"Time, h"'`) or by its expression name (`Time__h`).
- **A row of units under the header** (`,gpm,ft,%` or `[-],[gpm],[ft]`: brackets, `%` or unit names) is left
  out with a note. A row that is only a `#` comment is left out too, with a note, row 1 included (`NA` for
  per-number operations and `map`); a cell such as `#1` or Excel's `#DIV/0!` is data.
- **A CSV file whose first row has no commas** is read with `;` or tabs, with a note (European Excel exports,
  tab-separated data saved as `.csv`); Excel's `sep=;` first line works too. Decimal commas (`12,5`) and
  thousands separators (`1,234`) aren't read, and `--skip-invalid` doesn't pass over them: they're refused,
  because dropping them would change the result.
- **A column or `--field` that the data doesn't have is an error,** not a column of missing values summing to 0.
- **`NA`, `na`, `.`, `.A`–`.Z`, `N/A` and `#N/A` are missing values,** as R, SAS and Excel mean them, not
  invalid ones.
- **A value under a trailing column with no header name is an error,** like a long row: Excel pads exports with
  unnamed columns, so `2,1,5,` under `id,conc,,` is a shifted `1,5`. An unnamed first column is an index
  (R's `write.csv`, pandas) and is fine.
- **Failed lines keep their place:** in a script or a per-number operation (`calcx sqrt`), a line that fails
  prints `NA` in text and raw output (JSON puts the error object there), so output lines up with input. In
  per-number operations and `map`, a missing value (`NA`, `.`, an empty cell) gives `NA` with a note, so
  `calcx sqrt | calcx sqrt` works, and blank and `#` comment lines give `NA` too; a script skips them.
- **CSV and JSON values must be plain decimals.**

**Validated and regulated use: `--strict`.** Every rule above that decides something about the input's layout
(a header, a units row, a comment row, a delimiter found by looking) is a reasonable reading that comes with a
note, and `-q` hides notes. In a validated pipeline, use `--strict` instead: CalcX then guesses nothing. A CSV or
TSV needs `--header` or `--no-header` (text too, when `--column` is given), and every reading that would have been
a note is refused with the reason, so the input has to say what it is. In `map`, a missing value is an error
unless `--skip-invalid` asks for `NA`. Missing values in statistics are still counted and reported (`missing` in
`stats`), since they are data, not a guess.

```sh
calcx mean --strict --header -i pk.csv --column conc
```

[docs/known-limitations.md](docs/known-limitations.md) lists what CalcX doesn't decide for you, the accuracy of
each kind of calculation, and the known limits found in eight rounds of review.
- **In a script, a line that fails to assign a variable stops the script**, because later lines may depend on it.
- **A line that ends mid-expression continues** on the next one (after an operator or a comma, or inside
  parentheses), in an argument, a script and the interactive mode alike. In one argument a line may also
  start with an operator (`1⏎+ 2` is 3); a sign needs a space after it (`- 5`), since `-5` alone is a negative
  number. A script read line by line refuses such a line, as the line above has already run.

**Output.** stdout carries only results. Errors and hints go to stderr, prefixed with `calcx:`.

| `-o` | |
|---|---|
| `auto` | The default: `text` on a terminal, `raw` when piped. |
| `text` | For people: lists on one line (`2, 3, 5`), points as `(1, 2)`, records as aligned rows. `--group` adds thousands separators here only. |
| `raw` (or `--raw`) | For pipes: one list item per line, point coordinates separated by spaces, records as `key<TAB>value`. |
| `json` | One document per result: `{"result": …}`, carrying the exact double. Errors are `{"error": "…", "exitCode": n}` on stdout too, so output stays aligned with input. Integers beyond 2^53 − 1 are strings, so no digits are lost: `result` is a number or a string. |

**Exit codes.**

| Code | Meaning |
|---|---|
| 0 | Success. With `--check`: the result was true or non-zero. |
| 1 | The calculation failed (division by zero, outside a function's domain, no convergence). With `--check`: false or zero. |
| 2 | Invalid usage: unknown operation or option, wrong arguments, a file that doesn't exist. With `--check`, any error is 2 or more. |
| 3 | Input couldn't be parsed (malformed CSV or JSON, non-numeric data), or output couldn't be written (a full disk, a file-size limit). A reader that closes the pipe early (`calcx … \| head`) is a normal end. |
| 4 | A safety limit was reached: a result, input or amount of work too large. |
| 130 | Interrupted (Ctrl+C). |

When several lines or numbers are processed, CalcX reports each failure, keeps going, and exits with the most
severe code.

```sh
total=$(calcx sum -i invoice.csv --column amount -p 2)
if calcx --check "$used / $total > 0.9"; then echo "almost full"; fi     # floating-point tests in shell
for f in *.log; do wc -l < "$f"; done | calcx stats
calcx fib --sequence 20 | paste -sd+ - | calcx                           # build an expression, then evaluate it
du -sk * | cut -f1 | calcx sum | calcx convert - KiB GiB
calcx -o json stats -i data.json --field price.amount | jq .result.p95
```

## Interactive mode

Run `calcx` with no arguments on a terminal. Type expressions or operations. Variables last for the session, and
`ans` is the previous result. Tab completes operations, functions, constants and variables. ↑/↓ recall history,
filtered by what you've typed. History is saved between sessions, readable only by you.

| Command | Description |
|---|---|
| `:help [topic]` | Interactive help, or help for an operation or topic. `help`, `list` and `units` work without the colon. |
| `:vars`, `:reset` | List or forget variables. |
| `:clear` | Clear the screen. |
| `:degrees`, `:radians` | Angle unit for trigonometry. |
| `:precision <n\|off>` | Round results to n decimal places. |
| `:output auto\|text\|raw\|json` | Output format for the session. |
| `:history [n]` | The last n lines. |
| `:quit` | Exit (also `:q`, `exit`, `quit`, or Ctrl+D). Ctrl+C clears the line. |

## Shell completion

```sh
eval "$(calcx completion bash)"                         # ~/.bashrc
eval "$(calcx completion zsh)"                          # ~/.zshrc
calcx completion fish | source                          # ~/.config/fish/config.fish
calcx completion pwsh | Out-String | Invoke-Expression  # $PROFILE
```

Homebrew installs the bash, zsh and fish completions for you. Completion covers operations, options, option
values, unit names and help topics. It asks the installed `calcx` for candidates, so it always matches your
version.

## Precision

- Numbers are IEEE-754 doubles, about 15–16 significant digits. Text output shows **15 significant digits**,
  which hides binary rounding noise: `0.1 + 0.2` prints `0.3`. `--full-precision` prints every digit
  (`0.30000000000000004`), as JSON always does. Comparisons use the exact values, so `0.1 + 0.2 == 0.3` is
  `false`.
- **Integers are exact at any size wherever that makes sense:**
  - integer-only expressions (`2^200`, `30!`, `0xffffffffffffffff + 1`), including inside functions you define,
    `if()`, `floor`/`round`, and comparisons (`2^64 + 1 > 2^64` is `true`)
  - integer arguments to `add`, `subtract`, `multiply`, `min`, `max`, `range`, `mean` (when the mean is an
    integer), `idiv`, `mod` and `pow`
  - integers read from files
  - the number-theory and combinatorics operations
  - base conversions
- **A double from 2^53 up isn't an exact integer,** so it prints in exponent form (`calcx 2^64/3` →
  `6.14891469123652e18`) rather than as made-up zero-padded digits.
- `-p 2` rounds to 2 decimal places and `--sig 3` to 3 significant figures (keeping trailing zeros: `2.50`,
  positional from 1e-6 to 1e15: `1500`, `123000`). Both round half away from zero on the decimal digits, like
  `round()`, SAS ROUND and Excel: `-p 0 2.5` is 3, and `-p 2 1.005` and `--sig 3 1.005` are both 1.01. Exact
  integers, such as counts, are never padded. `--sci` uses exponent notation for every number. `-p` with `--sig`,
  or either with `--full-precision`, is an error rather than a silent choice.
- `--group` adds thousands separators to text output. `--base 16` (or `--hex`, `--bin`, `--oct`) prints
  integers in another base, and `--bits n` prints them as n-bit two's complement.
- `sin(pi)` is exactly 0, because an angle that is exactly k·π/2 as a double is taken as that multiple. Any other
  angle is computed as given. In degree mode, angles are reduced modulo 360 first.
- Computed results below 5e-324 become 0, as in IEEE arithmetic. A literal too small or too large to represent
  is an error.
- **Calculus estimates its own error** and prints only the digits it can trust, capped at 13 for roots, 12 for
  integrals and 10 for derivatives:
  - **`integrate`:** adaptive Gauss–Kronrod over 256 starting panels with a tanh-sinh fallback. It handles
    periodic and peaky integrands, `inf` / `(-inf)` limits, and singularities at a lower limit near 0. A
    singular upper limit is refused with the substitution that moves it to 0, and an integrand that was 0 at
    every sample is refused rather than reported as 0.
  - **`derivative`:** Ridders' method across absolute and relative step scales, so tiny x works too.
  - **`root`:** Brent's method with a pole check, and any variable name. A function you defined can be named
    directly: `root kep 1` after `kep(E) = E - ecc sin(E) - M`.

  When a method can't reach a trustworthy answer (a pole, a kink, a divergent integral, an oscillating limit), CalcX
  says so and exits 1 rather than printing a guess. Calculus sees a function only at sample points, in 64-bit
  floating point, so some functions can't be handled by any such method;
  [docs/known-limitations.md](docs/known-limitations.md) says which, and what CalcX does then.
- `sum`, `mean` and the other statistics use compensated summation, so adding 100,000 copies of 0.1 gives
  exactly 10000.

## Windows

- **Quoting:**
  - In **PowerShell**, quote expressions with single quotes: `calcx '2^64'`, `calcx '(1 + 2) * 3'`.
  - In **cmd.exe**, `^` is the escape character, so `calcx 2^64` receives `264`. Write `calcx "2^64"` or
    `calcx 2**64`. In `.bat` files, write `%` as `%%`.
- **The name:** the command is `calcx`, so it never collides with Windows' own `calc.exe` (the Calculator app).

## Configuration reference

| Option | Description |
|---|---|
| `-o, --output <mode>`, `--raw` | `auto`, `text`, `raw` or `json`. [env: `CALCX_OUTPUT`] |
| `-p, --precision <digits>` | Round results to this many decimal places (0–100). `-p2` works too. [env: `CALCX_PRECISION`] |
| `--sig <digits>`, `--sci` | Round to significant figures (keeping trailing zeros); exponent notation throughout. |
| `--full-precision` | Print every digit of the double instead of 15 significant digits. |
| `--group` | Thousands separators in text output: `1,234,567.89`. |
| `--base <n>`, `--hex`, `--bin`, `--oct` | Print integer results in base 2–36. |
| `--bits <n>` | With a base: two's complement in n bits, zero-padded. |
| `-d, --degrees`, `--radians` | Angle unit for trigonometry. [env: `CALCX_ANGLE=deg` or `degrees`] |
| `--seed <value>` | Make random operations reproducible. |
| `--check` | Print nothing. Exit 0 if the result is true or non-zero, 1 if false or zero, 2 or more on error. |
| `-f, --file <path>` | Evaluate the lines of a file (`-` for stdin). |
| `-i, --input <path>` | Read the operation's numbers from a file (`-` for stdin). |
| `--input-format <format>` | `text`, `csv`, `tsv`, `json` or `jsonl`. |
| `--column <name\|n>`, `--field <name>`, `--delimiter <char>` | Which values to read from CSV/TSV, JSON or text input. |
| `--skip-invalid` | Ignore input values that aren't numbers. |
| `--header`, `--no-header` | The input's first row is a header, or data, instead of calcx deciding. |
| `--no-color` | No color on stderr (also `NO_COLOR`). |
| `-q, --quiet` | Only results and errors: no notes on stderr. |
| `--no-history` | Don't read or save interactive history (also `CALCX_HISTORY=0`). |
| `-h, --help`, `-V, --version` | Help and version. |

Options can go anywhere on the line, and `--` ends options. Negative numbers such as `-5` are values. Anything
else that starts with `-` is an option, so a negative expression goes in parentheses (`"(-pi)"`) or after `--`.
A value followed by a signed number (`calcx 5 -3`, or `calcx $a $b` with a negative `$b`) is refused rather than
subtracted: write `calcx '5 - 3'`.

Interactive history is stored in `~/.local/state/calcx/history` (`$XDG_STATE_HOME` is honoured), or in
`%LOCALAPPDATA%\calcx\history` on Windows. Set `CALCX_HOME` to use another folder.

## Upgrading from 1.x

CalcX 2.0 replaces the `cli-tool-example` 1.x tool. Most operation names you know still work. The changes:

- **Output is the bare result** (`18`, not `Add Math Result: 18`), so it can be used directly in scripts.
- **Lists print one item per line when piped** and comma-separated on a terminal. Choose with `-o raw` or
  `-o text`.
- **Renamed or replaced:**
  - `seed` is now the global `--seed` option.
  - `percent` is `whatpercent`, to avoid confusion with `percentof`.
  - `apr` returns the nominal annual rate; the effective rate is `apy`.
- **`batch` still works**, but CSV column numbers now start at 1, like `cut` and `awk`. The modern form is
  `calcx <operation> --input <file>`.
- **Non-numeric values in input are errors** unless you pass `--skip-invalid`.
- **Predicates print `true`/`false`**, hex output is lowercase, and `pow` takes exactly two numbers.
- **`stddev` and `variance` are sample statistics** by default; `--population` gives the 1.x behaviour.
- **Fixed:**
  - `geometric` keeps the sign of terms with a negative ratio.
  - `riemann` (now also `zeta`) is computed rather than looked up.
  - Functions containing the letter x, such as `calcx derivative "exp(x)" 1`, now work.

A TypeScript implementation of CalcX 2.0 is preserved on the
[`typescript`](https://github.com/sirforce/calcx-cli/tree/typescript) branch.

## Contributing, security and license

- Contributions are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the [roadmap](ROADMAP.md).
- Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).
- [MIT licensed](LICENSE): free to use, change and share, with no warranty. Fork it and make it yours.
- Release notes are in [CHANGELOG.md](CHANGELOG.md) and [docs/release-notes](docs/release-notes).
- What CalcX refuses or can't resolve, and why: [docs/known-limitations.md](docs/known-limitations.md). How it
  was reviewed (six reviewer personas, eight rounds) and what is still open: [docs/qa](docs/qa).
