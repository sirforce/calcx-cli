# Contributing

Thanks for helping improve calc! Bug reports, feature ideas and pull requests are all welcome. A wrong answer
is always a bug, so please report it.

## Build and test

You need [Node.js](https://nodejs.org) 20 or later (24 LTS recommended).

```sh
npm ci
npm run check                 # everything CI runs: types, lint, formatting, tests, build, smoke tests
npm test                      # unit and integration tests (Vitest)
npm run test:coverage         # with a coverage report in coverage/
npm run dev -- "2 + 2"        # build and run from source
npm run build:binary          # a standalone executable in dist/bin (needs the official Node.js build;
                              # Homebrew's node has single-executable support turned off)
```

## Project layout

| Path | Contents |
|---|---|
| `src/core` | Errors and exit codes, limits, values and formatting, exact integer algorithms, randomness |
| `src/expr` | The expression language: lexer, parser, evaluator, exact-integer evaluator, functions |
| `src/ops` | Operations, one file per area, each a declarative table of parameters, examples and a `run` function |
| `src/input` | Reading numbers from text, CSV/TSV, JSON and JSON Lines |
| `src/cli` | Arguments, modes (one-shot, pipes, scripts), output, help, completion, interactive mode |
| `src/units.ts` | Unit definitions |
| `tests/` | Vitest tests. `examples.test.ts` runs every example shown in `calc help` |
| `eng/` | Build, binary, smoke-test and release scripts |
| `packaging/` | Homebrew formula and winget manifest templates, macOS entitlements |
| `docs/specs` | The original 1.x feature specifications |

## Adding an operation

Add an entry to the table in the right `src/ops/*.ts` file:

```ts
{
  name: 'hypotenuse', category: 'Geometry', summary: 'Hypotenuse of a right triangle from its two legs',
  params: [num('a'), num('b')], stdin: 'none',
  examples: [['calc hypotenuse 5 12', '13']],
  run: ({ args: [a, b] }) => Math.hypot(a as number, b as number),
},
```

The parameter kinds (`number`, `integer` for exact bigints, `count`, `text`) handle parsing, argument counts and
usage messages. `stdin` says how piped numbers feed the operation. Help, `calc list`, completion and the
examples test pick the operation up automatically. Throw `calcError` for undefined math, `usageError` for bad
arguments and `limitError` before any work that could grow without bound.

## Guidelines

- Keep stdout for results only. Status, hints and errors go to stderr.
- Exit codes and output formats are a public interface: don't change them without a major version.
- Never evaluate input as code (no `eval`, `new Function` or dynamic `require`). ESLint enforces this.
- Every loop or allocation that depends on input must be bounded (see `Limits` in `src/core/errors.ts`).
- Add or update tests with every behavior change, and check numerical results against an independent source.
- No runtime dependencies. Development tools only in `devDependencies`.
- Releases are cut by pushing a `vX.Y.Z` tag and then running `eng/finish-release.sh` on the signing Mac. See
  [RELEASING.md](RELEASING.md).
