# Native AOT floating-point register corruption (reproduction)

Found in QA round 2 (see `docs/qa/round-2.md`, R2-AOT-1). With .NET 10.0.14 on osx-arm64, a Native AOT build
doesn't restore the callee-saved floating-point registers d8–d15 when a caught exception unwinds, so a double that
a caller keeps in one of them comes back holding a value from the frame that threw. The JIT build is unaffected,
which is why `dotnet test` didn't catch it in calcx.

```sh
dotnet run -c Release                                         # JIT: expected values, exit 0
dotnet publish -c Release -r osx-arm64 -o out && ./out/aot-fp-repro   # AOT: wrong values, exit 1
```

In CalcX it made `root "1/sqrt(x) - 5" -0.5 0.5` report "f is undefined at 1", and lost Colebrook roots that the
JIT build found. The workaround is `src/CalcX/Core/FpGuard.cs`: every catch after which numerical code continues
happens in an inner method, called from an outer method that has no exception handling and keeps eight doubles
live across the call, so its own prologue and epilogue save and restore d8–d15. `eng/smoke-test.sh` checks the
symptom on every CI platform's native binary. Rerun this program after each .NET update; once it passes on every
platform, FpGuard can go.
