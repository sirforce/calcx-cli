# Contributing

Thanks for helping improve CalcX! Bug reports, feature ideas and pull requests are all welcome. A wrong answer
is always a bug, so please report it.

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). Building a Native AOT binary also needs the
platform's C toolchain: Xcode command-line tools on macOS, `clang` and `zlib1g-dev` on Linux, or the Visual
Studio C++ workload on Windows.

```sh
dotnet build                                  # warnings are errors
dotnet test                                   # unit and integration tests (xUnit v3)
dotnet test -- --coverage --coverage-output-format cobertura   # coverage report in TestResults/
dotnet run --project src/CalcX -- "2 + 2"      # run from source
dotnet publish src/CalcX -c Release -r osx-arm64 -o dist/bin    # a Native AOT binary (use your RID)
eng/smoke-test.sh dist/bin/calcx               # end-to-end checks of a built binary
```

## Project layout

| Path | Contents |
|---|---|
| `src/CalcX/Core` | Errors and exit codes, limits, values and formatting, exact integer algorithms, statistics, randomness |
| `src/CalcX/Expressions` | The expression language: lexer, parser, evaluator, exact-integer evaluator, functions |
| `src/CalcX/Operations` | Operations, one file per area, each a declarative table of parameters, examples and a `Run` function |
| `src/CalcX/Input` | Streaming readers for text, CSV/TSV, JSON and JSON Lines |
| `src/CalcX/Cli` | Arguments, the session (modes, stdin, output), help, completion, interactive mode and line editor |
| `src/CalcX/Units.cs` | Unit definitions |
| `tests/CalcX.Tests` | xUnit tests. `ExampleTests` runs every example shown in `calcx help` |
| `eng/` | Smoke test and release scripts |
| `packaging/` | Homebrew formula and winget manifest templates |
| `docs/specs` | The original 1.x feature specifications |

## Adding an operation

Add an entry to the table in the right `src/CalcX/Operations/*.cs` file:

```csharp
new()
{
    Name = "hypotenuse", Category = Category.Geometry, Summary = "Hypotenuse of a right triangle from its two legs",
    Params = [Num("a"), Num("b")], Stdin = StdinMode.None,
    Examples = [("calcx hypotenuse 5 12", "13")],
    Run = i => Statistics.Hypot([i.Args.D(0), i.Args.D(1)]),
},
```

The parameter kinds (`Num`, `Int` for exact integers, `Cnt`, `Txt`) handle parsing, argument counts and usage
messages. `Stdin` says how piped numbers feed the operation. Help, `calcx list`, completion and the examples test
pick the operation up automatically. Throw `CalcException.Calculation` for undefined math, `.Usage` for bad
arguments and `.Limit` before any work that could grow without bound.

## Guidelines

- Keep stdout for results only. Status, hints and errors go to stderr.
- Exit codes and output formats are a public interface: don't change them without a major version.
- Never evaluate input as code, and parse input without regular expressions that can backtrack.
- Every loop or allocation that depends on input must be bounded (see `Limits` in `src/CalcX/Core/Errors.cs`).
- Keep the code Native AOT compatible: no reflection-based serialization or dynamic loading. The build flags it.
- Add or update tests with every behavior change, and check numerical results against an independent source.
- No runtime package dependencies.
- Releases are cut by pushing a `vX.Y.Z` tag and then running `eng/finish-release.sh` on the signing Mac. See
  [RELEASING.md](RELEASING.md).
