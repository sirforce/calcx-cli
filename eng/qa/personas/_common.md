# Common instructions for every persona review

- **Binary:** the Native AOT build at `dist/bin/calcx` (build it with
  `dotnet publish src/CalcX -c Release -r <rid> -o dist/bin`). Define `calcx() { <repo>/dist/bin/calcx "$@"; }`.
- **Start like a new user:** `calcx --help`, `calcx help expressions`, `calcx help scripting`, `calcx list`,
  `calcx units` and `README.md`.
- **Read-only:** don't modify anything in the repository. Keep scratch files in a per-round, per-persona folder
  outside it (for example `$TMPDIR/calcx-qa/round-<n>/<persona>/`). No network access and no package installs.
- **References:** verify every number independently. Use the reference tools from `eng/qa/README.md`: python3
  (standard library), `bc -l`, `.venv-qa/bin/python` (numpy, scipy, mpmath, statsmodels, pandas) and `Rscript`.
  Name the reference used for each check. Quote expressions containing `* ( ) [ ]` so the shell leaves them alone.
- **Report under ~1,500 words, prioritised:**
  1. Correctness defects: the exact command, CalcX's output, the correct value and how you got it, and a severity
     (critical, high, medium or low).
  2. Missing capabilities, ranked.
  3. Usability friction, with exact commands.
  4. What worked well.
  5. Performance observations.
  6. A one-line verdict.
- **In rounds after the first:** also re-check every finding from the previous round's log
  (`docs/qa/round-<n-1>.md`) and mark each one fixed, still open, or regressed.
