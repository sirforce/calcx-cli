# Roadmap

This is where calc is headed. It's a plan, not a promise. Ideas and pull requests are welcome; open an issue to
discuss larger changes first.

## Before the first public release

- [ ] Rename the repository to `sirforce/calc-cli` and make `main` the default branch.
- [ ] Publish 2.0.0: GitHub release, Homebrew formula in `sirforce/homebrew-tap`, npm package with trusted
  publishing, first winget submission.
- [ ] Move macOS signing into CI (certificate and notary key as secrets) instead of the maintainer's Mac.
- [ ] Authenticode signing for the Windows binaries.

## Later

- `amortize`: a loan schedule as a table (text, CSV and JSON).
- Exact rational and decimal arithmetic as an option (`--exact`), so 0.1 + 0.2 == 0.3.
- Units inside expressions (`5 km / 20 min in mph`), and currency conversion from a rates file.
- `if(cond, a, b)` and user-defined functions (`f(x) = x^2` in the REPL).
- Correlation and linear regression over pairs of columns.
- Vectors and matrices.
- A smaller binary (the Node.js runtime dominates its size).
