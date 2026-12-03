# QA process

CalcX is checked in **rounds**. Each round has expert persona reviews, triage, fixes with regression tests, and
performance metrics. A round is repeated in full after code changes, until it passes the sign-off criteria. The
results of each round are recorded in [`docs/qa/`](../../docs/qa).

## When to run a round

- Before every release.
- After any change to the expression language, numerical methods, units, input handling or output formats.
- After a round with fixes: rerun **every persona**, not only the ones that reported findings, to catch
  regressions across domains.

## Personas

Each brief in [`personas/`](personas) is used word for word every round, together with
[`personas/_common.md`](personas/_common.md). That way rounds can be compared.

| Persona | Brief | Focus |
|---|---|---|
| Aerospace / propulsion engineer | [aerospace.md](personas/aerospace.md) | Numerical correctness, calculus, magnitudes, units |
| Pharmaceutical biostatistician | [pharma.md](personas/pharma.md) | Statistical definitions vs SAS/R, data files, rounding, audit |
| Mechanical / HVAC / process engineer | [engineering.md](personas/engineering.md) | Engineering units, ΔT, sizing scripts, per-row formulas |
| Application security reviewer | [security.md](personas/security.md) | Bounded work, injection, files, release integrity |
| CLI design expert | [cli-expert.md](personas/cli-expert.md) | Conventions, parsing, output stability, amr-cli consistency |
| Programmer / power user | [power-user.md](personas/power-user.md) | Pipelines, scripting, adoption blockers |

## Setup

```sh
dotnet publish src/CalcX -c Release -r <rid> -o dist/bin     # the binary under review (Native AOT)
eng/smoke-test.sh dist/bin/calcx                            # must pass before reviewers start

# Independent reference implementations (open source):
python3 -m venv .venv-qa && .venv-qa/bin/pip install --only-binary=:all: -r eng/qa/requirements.txt
brew install r                                             # or the platform's R package
```

The reference tools are used only for checking calcx. They are not dependencies of calcx.

## Running a round

1. **Reviews:** give each persona its brief plus `_common.md`. From round 2 on, also give it the previous round's
   log. Personas work independently and read-only.
2. **Triage:** merge the reports into `docs/qa/round-<n>.md`. Give each finding an ID (`R<n>-<persona>-<k>`), a
   severity, the personas that reported it, and a resolution: *fixed*, *deferred* (with a ROADMAP entry and a
   reason) or *not a defect* (with the reason).
3. **Fix:** every *fixed* finding gets a regression test in `tests/CalcX.Tests/QaRound<n>Tests.cs`. The test names
   the finding and checks against a value from a reference tool, never from CalcX itself.
4. **Metrics:** run `python3 eng/qa/benchmark.py dist/bin/calcx --baseline eng/qa/baseline-<rid>.json` and record
   the summary in the round log.
5. **Repeat:** rebuild and run every persona again as round n+1.

## Severity

| Severity | Meaning |
|---|---|
| Critical | A plausible wrong answer with exit code 0 in a common use, or a security hole. |
| High | A wrong answer in a less common use, a crash, or work that is unbounded in time or memory. |
| Medium | A misleading result or message; a definition that differs from established tools without saying so. |
| Low | A cosmetic issue, a minor inconsistency, or a documentation gap. |

## Sign-off criteria

- No open critical or high findings.
- Every medium finding is fixed or deferred with a reason.
- `dotnet test` and `eng/smoke-test.sh` pass on every CI platform.
- No benchmark workload's p50 regressed more than 50% against the baseline on the same machine.

## Performance metrics

[`benchmark.py`](benchmark.py) uses only Python's standard library. For each workload it measures:
- wall-clock latency (min, p50, p95, p99, max over many runs)
- peak memory of each process (max RSS via `wait4`)
- throughput, for data workloads
- the binary's size

It also measures `bc`, `awk` and `python3` start-up on the same machine for context, and writes
`dist/qa/metrics-<version>-<rid>.json` and `.md`. With `--baseline`, it flags regressions and exits non-zero. CI
runs it with `--quick` on every platform and keeps the metrics as an artifact. Baselines are machine-specific, so
compare like with like.
