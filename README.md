# calc

> **Archived.** This is the TypeScript implementation of CalcX 2.0, kept for reference. It is not maintained.
> The maintained CalcX is the .NET Native AOT version on the [`main`](https://github.com/sirforce/calcx-cli) branch,
> installed with `brew install sirforce/tap/calcx-cli`. In this version the command was still called `calc`.
> Its npm and Homebrew packages below were never published; to try it, build it from source (`npm ci && npm run build`).

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

**calc** is a calculator for the command line, scripts and pipelines. Type an expression, name one of 120
operations, or pipe numbers in. It gives you:

- **Expressions that read like math:** `calc "2pi * 3^2"`, `calc "r = 3; pi * r^2"`, `calc "5! / 3!"`, with
  42 functions, comparisons, bitwise operators and hex/binary/octal literals.
- **Exact big integers:** `calc 2^128`, `calc factorial 50`, `calc isprime 2^89-1`, and `calc factor 2^64+1`
  give every digit, not a rounded float.
- **Operations for real work:** statistics, percentages, loans and investments (pmt, npv, irr), number theory,
  number bases, sequences, geometry, numerical calculus, and seeded random numbers.
- **96 units** across length, area, volume, mass, time, speed, data (MB and MiB), temperature, energy,
  pressure and angle: `calc convert 1.5 GiB MB`.
- **Built for pipes:** `seq 100 | calc sum`, `cut -d, -f3 data.csv | calc stats`, and
  `calc mean -i data.csv --column price`. Output is raw, text or JSON, and exit codes are documented, so
  `calc --check "$load > 4"` works in an `if`.
- **An interactive mode** with variables, `ans`, Tab completion and history.
- **Safe by design:** input is parsed, never executed, and every operation has limits, so no argument can hang
  calc or exhaust memory. There are no runtime dependencies.

```text
$ calc "(1 + sqrt(5)) / 2"
1.61803398874989
$ calc pmt 350000 0.065/12 360 -p 2
2212.24
$ calc convert 72 F C
22.2222222222222
$ calc 2^100
1267650600228229401496703205376
$ seq 1 100 | calc stats -o json | jq .result.mean
50.5
$ calc
calc 2.0.0 — type :help for help, Tab to complete, ↑/↓ for history, :quit to exit
calc> rate = 0.07 / 12
calc> pmt 25000 rate 60
495.029963508738
calc> ans * 60 - 25000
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
- [Configuration reference](#configuration-reference)
- [Upgrading from 1.x](#upgrading-from-1x)
- [Contributing, security and license](#contributing-security-and-license)

## Install

| Method | Command |
|---|---|
| Homebrew (macOS, Linux) | `brew install sirforce/tap/calc-cli` |
| npm (any OS with Node.js 20+) | `npm install --global @sirforce/calc-cli` |
| winget (Windows) | `winget install sirforce.calc-cli` (coming soon) |
| Standalone binary | Download `calc-<version>-<platform>` from [Releases](https://github.com/sirforce/calcx-cli/releases) and put `calc` on your `PATH`. |
| From source | `git clone -b typescript https://github.com/sirforce/calcx-cli && cd calcx-cli && npm ci && npm run build && npm link` |

The release binaries are self-contained single files for Windows, macOS and Linux on x64 and arm64, and need
no Node.js. The macOS binaries are signed with a Developer ID and notarized by Apple. Each release also has
`SHA256SUMS.txt` and [build provenance attestations](https://docs.github.com/actions/security-guides/using-artifact-attestations)
(`gh attestation verify <file> --repo sirforce/calc-cli`).

> Homebrew's core `calc` formula (an arbitrary-precision calculator) also installs a `calc` command, so the two
> can't be installed at the same time. To try this one alongside it, use the npm package or a release binary
> under another name.

## Quick start

```sh
calc "2 * (3 + 4)"                  # an expression (quote it so the shell leaves * ( ) alone)
calc 2 + 2                          # unquoted works when the shell has nothing to interpret
calc sqrt 2                         # an operation and its arguments
calc mean 4 8 15 16 23 42
calc convert 26.2 mi km
calc -d sin 30                      # degrees
calc --hex "0xff + 1"               # 0x100
calc fib --sequence 10              # 0, 1, 1, 2, 3, 5, 8, 13, 21, 34, 55
calc help convert                   # help for one operation, with examples
calc list                           # every operation
calc                                # interactive mode
```

Arguments to operations are expressions too, so you can write the numbers the way you think of them:

```sh
calc pmt 250000 "6.5%" 360          # ✗ % is the remainder operator, not percent
calc pmt 250000 0.065/12 30*12      # ✓ monthly rate and number of months
calc distance 0 0 "sqrt(2)" "sqrt(2)"
```

## Expressions

| | |
|---|---|
| Numbers | `42` `3.14` `.5` `6.02e23` `1_000_000` `0xff` `0b1010` `0o17` |
| Arithmetic | `+` `-` `*` `/` `%` (remainder) `^` or `**` (power, right-associative) `n!` |
| Implicit multiplication | `2pi`, `3x^2`, `2(1 + 2)`, `(a + b)(a - b)` (same precedence as `*`) |
| Comparison and logic | `<` `<=` `>` `>=` `==` `!=` `&&` `\|\|` `!`, giving `true` or `false` |
| Bitwise (integers) | `&` `\|` `~` `<<` `>>` and `xor(a, b)` |
| Variables | `r = 3; pi * r^2`; `ans` is the previous result in interactive mode and scripts |
| Constants | `pi` / `π`, `tau` / `τ`, `e`, `phi` / `φ` |

Functions: `abs sign sqrt cbrt root(x, n) pow exp ln log(x[, base]) log2 log10 hypot`,
`sin cos tan asin acos atan atan2(y, x) sinh cosh tanh asinh acosh atanh deg rad`,
`floor ceil trunc round(x[, digits]) clamp(x, lo, hi) min max sum mean avg`,
`mod gcd lcm factorial ncr npr isprime xor`. Run `calc help expressions` for the full reference.

`-2^2` is `-4` and `2^3^2` is `2^9`, as in mathematics. Implicit multiplication has the same precedence as `*`,
so `1/2pi` is `(1/2)·π`. Write `1/(2pi)` if that's what you mean.

## Operations

| Category | Operations |
|---|---|
| Arithmetic | `add` `subtract` `multiply` `divide` `idiv` `pow` `max` `min` `mod` |
| Math functions | `sqrt` `cbrt` `nthroot` `abs` `sign` `exp` `ln` `log` `log2` `log10` `sin` `cos` `tan` `asin` `acos` `atan` `atan2` `sinh` `cosh` `tanh` `asinh` `acosh` `atanh` `deg` `rad` `floor` `ceil` `trunc` `round` `hypot` `clamp` |
| Statistics | `mean` `median` `mode` `stddev` `variance` `range` `count` `geomean` `percentile` `stats` |
| Percentages | `percent` `percentof` `percentchange` `addpercent` `subtractpercent` `reversepercent` |
| Finance | `fv` `pv` `pmt` `compound` `apr` `apy` `roi` `cagr` `npv` `irr` |
| Number theory | `isprime` `primefactors` `divisors` `nextprime` `prevprime` `primes` `totient` `gcd` `lcm` `modpow` `modinv` `congruent` `crt` |
| Combinatorics | `factorial` `combine` `permute` |
| Sequences & series | `fibonacci` `fibonaccisum` `arithmetic` `geometric` `sumarithmetic` `sumgeometric` `triangular` `series` `taylor` `harmonic` `zeta` |
| Number bases | `tobinary` `tooctal` `tohex` `frombinary` `fromoctal` `fromhex` `tobase` `frombase` |
| Geometry | `distance` `midpoint` `slope` `area` `perimeter` `circlearea` `circumference` `hypotenuse` |
| Units | `convert` (see `calc units`) |
| Calculus | `derivative` `integrate` `root` `limit` `maximize` `minimize` |
| Random | `random` `randomint` `randomlist` |
| Expressions | `eval` |

Many operations have shorter aliases: `sum`, `avg`, `sd`, `factor`, `choose`, `fib`, `diff`, `solve` and more.
`calc help <operation>` shows the usage, options and examples. Every example in the help is run by the test
suite.

A few highlights:

```sh
calc stats 3 1 4 1 5 9 2 6          # count, sum, min, q1, median, q3, max, mean, stddev
calc percentile 95 -i latency.txt   # the 95th percentile of a file of numbers
calc irr -10000 3000 4200 6800      # 0.163405600688989 (a rate: 16.3%)
calc factor 600851475143            # 71, 839, 1471, 6857
calc modpow 4 13 497                # 445, exact for integers of any size
calc tobase 255 2                   # 11111111
calc convert 100 kph mph            # 62.1371192237334
calc integrate "exp(-x^2)" -10 10   # 1.77245385091 (√π)
calc root "cos(x) - x" 0 1          # 0.73908513321516
calc limit "sin(x)/x" 0             # 1
calc --seed 42 randomlist 5 1 6 --int
```

## Scripting and pipelines

**Input.** Numbers can come from arguments, from stdin, or from a file:

| | |
|---|---|
| `seq 100 \| calc sum` | An operation that takes a list reads every number on stdin (separated by whitespace, commas or semicolons). |
| `seq 5 \| calc sqrt` | A single-number operation runs once for each number on stdin, one result per line. |
| `cat temps.txt \| calc convert - F C` | `-` marks where each piped number goes. |
| `cat flows.txt \| calc npv 0.08` | When the arguments before the list are given, the list comes from stdin. |
| `calc mean -i data.csv --column price` | `--input` reads a file: text, CSV, TSV, JSON or JSON Lines (by extension, or `--input-format`). CSV columns are chosen by header name or number (from 1); JSON values by `--field` (`a.b` for nested). |
| `printf 'x = 2\nx^10\n' \| calc` | With no operation, each line of stdin is evaluated, so a file of calculations is a script. `#` starts a comment. `calc -f file` does the same. |

Data is parsed strictly. `12abc` is an error that names the line and item, not 12; `--skip-invalid` ignores such
values instead.

**Output.** stdout carries only results. Errors and hints go to stderr, prefixed with `calc:`.

| `-o` | |
|---|---|
| `auto` | The default: `text` on a terminal, `raw` when piped. |
| `text` | For people: lists on one line (`2, 3, 5`), points as `(1, 2)`, records as aligned rows. |
| `raw` | For pipes: one list item per line, point coordinates separated by spaces, records as `key<TAB>value`. |
| `json` | One document per result: `{"result": …}`. Errors are `{"error": "…", "exitCode": n}` on stdout too, so output stays aligned with input. Integers beyond 2^53 are strings, so no digits are lost. |

**Exit codes.**

| Code | Meaning |
|---|---|
| 0 | Success. With `--check`: the result was true or non-zero. |
| 1 | The calculation failed (division by zero, outside a function's domain, no convergence). With `--check`: false or zero. |
| 2 | Invalid usage: unknown operation or option, wrong arguments. |
| 3 | Input could not be read or parsed: missing file, malformed CSV or JSON, non-numeric data. |
| 4 | A safety limit was reached: a result or input too large to handle quickly. |
| 130 | Interrupted (Ctrl+C). |

When several lines or numbers are processed, calc reports each failure, keeps going, and exits with the first
failure's code.

```sh
total=$(calc sum -i invoice.csv --column amount -p 2)
calc --check "$(cut -d' ' -f1 /proc/loadavg) > 4" && echo "busy"   # floating-point tests in shell
for f in *.log; do wc -l < "$f"; done | calc stats
calc fib --sequence 20 | paste -sd+ - | calc                       # build an expression, then evaluate it
du -sk * | cut -f1 | calc sum | calc convert - KiB GiB
calc -o json stats -i data.json --field price.amount | jq .result.median
```

## Interactive mode

Run `calc` with no arguments on a terminal. Type expressions or operations. Variables last for the session, and
`ans` is the previous result. Tab completes operations, functions, constants and variables. History is saved
between sessions in a file only you can read.

| Command | Description |
|---|---|
| `:help [topic]` | Interactive help, or help for an operation or topic. |
| `:vars`, `:clear` | List or forget variables. |
| `:degrees`, `:radians` | Angle unit for trigonometry. |
| `:precision <n\|off>` | Round results to n decimal places. |
| `:output text\|raw\|json` | Output format for the session. |
| `:quit` | Exit (also `:q`, `exit`, `quit`, or Ctrl+D). Ctrl+C clears the line. |

## Shell completion

```sh
eval "$(calc completion bash)"                       # ~/.bashrc
eval "$(calc completion zsh)"                        # ~/.zshrc
calc completion fish | source                        # ~/.config/fish/config.fish
calc completion pwsh | Out-String | Invoke-Expression  # $PROFILE
```

Homebrew installs the bash, zsh and fish completions for you. Completion covers operations, options, option
values, unit names and help topics. It asks the installed `calc` for candidates, so it always matches your
version.

## Precision

- Numbers are IEEE-754 doubles, about 15–16 significant digits. Results print with **15 significant digits**,
  which hides binary rounding noise: `0.1 + 0.2` prints `0.3`. `--full-precision` prints every digit
  (`0.30000000000000004`). Comparisons use the exact values, so `0.1 + 0.2 == 0.3` is `false`.
- **Integers are exact at any size** wherever that makes sense. That covers expressions made only of integers
  (`2^200`, `30!`, `0xffffffffffffffff + 1`), the number-theory and combinatorics operations, and base
  conversions.
- `-p 2` rounds to 2 decimal places, `--group` adds thousands separators, and `--base 16` (or `--hex`, `--bin`,
  `--oct`) prints integers in another base.
- Calculus results are numerical approximations, rounded to the digits each method can be trusted to. Roots get
  14 significant digits, integrals 12 and derivatives 10. Limits keep the digits the extrapolation agrees on,
  and the location of an extreme (`--at`) gets 8. When a method can't settle on an answer, calc says so rather
  than printing a guess.
- `sum`, `mean` and the other statistics use compensated summation, so adding 100,000 copies of 0.1 gives
  exactly 10000.

## Configuration reference

| Option | Description |
|---|---|
| `-o, --output <mode>` | `auto`, `text`, `raw` or `json`. [env: `CALC_OUTPUT`] |
| `-p, --precision <digits>` | Round results to this many decimal places (0–100). [env: `CALC_PRECISION`] |
| `--full-precision` | Print every digit of the double instead of 15 significant digits. |
| `--group` | Thousands separators: `1,234,567.89`. |
| `--base <n>`, `--hex`, `--bin`, `--oct` | Print integer results in base 2–36. |
| `-d, --degrees`, `--radians` | Angle unit for trigonometry. [env: `CALC_ANGLE=deg`] |
| `--seed <value>` | Make random operations reproducible. |
| `--check` | Print nothing. Exit 0 if the result is true or non-zero, 1 if false or zero. |
| `-f, --file <path>` | Evaluate the lines of a file (`-` for stdin). |
| `-i, --input <path>` | Read the operation's numbers from a file (`-` for stdin). |
| `--input-format <format>` | `text`, `csv`, `tsv`, `json` or `jsonl`. |
| `--column <name\|n>`, `--field <name>`, `--delimiter <char>` | Which values to read from CSV/TSV, JSON or text input. |
| `--skip-invalid` | Ignore input values that aren't numbers. |
| `--no-color` | No color on stderr (also `NO_COLOR`). |
| `-h, --help`, `-V, --version` | Help and version. |

Options can go anywhere on the line. `--` ends options, and negative numbers such as `-5` or `-pi` are values,
not options.

Interactive history is stored in `~/.local/state/calc/history` (`$XDG_STATE_HOME` is honoured), or in
`%LOCALAPPDATA%\calc\history` on Windows. Set `CALC_HOME` to use another folder, or `CALC_HISTORY=0` to turn
history off.

## Upgrading from 1.x

calc 2.0 replaces the `cli-tool-example` 1.x tool. The operation names you know still work. The changes:

- **Output is now the bare result** (`18`, not `Add Math Result: 18`), so it can be used directly in scripts.
- **Lists print one item per line when piped** and comma-separated on a terminal. Choose with `-o raw` or `-o text`.
- **`seed` is now a global option:** `calc --seed 42 random`. A separate `seed` command couldn't affect the next
  run.
- **`apr` now returns the nominal annual rate** (periodic rate × periods). 1.x returned the effective rate,
  which is now `apy`.
- **`batch` still works, but CSV column numbers now start at 1**, like `cut` and `awk`. The new form is
  `calc <operation> --input <file>`.
- **Non-numeric values in input files are errors** unless you pass `--skip-invalid`. 1.x skipped them silently.
- **`isprime` and `congruent` print `true`/`false`** instead of `1`/`0`. `--check` turns them into exit codes.
- `geometric` no longer drops the sign of terms with a negative ratio. `riemann` (now also `zeta`) is computed
  rather than looked up. `calc derivative "exp(x)" 1` and other functions containing the letter x now work.

## Contributing, security and license

- Contributions are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the [roadmap](ROADMAP.md).
- Report vulnerabilities privately as described in [SECURITY.md](SECURITY.md).
- [MIT licensed](LICENSE): free to use, change and share, with no warranty. Fork it and make it yours.
- Release notes are in [CHANGELOG.md](CHANGELOG.md).
