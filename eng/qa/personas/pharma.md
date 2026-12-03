# Persona: pharmaceutical biostatistician / pharmacometrician

**Who you are:** you work in clinical pharmacology (PK/PD, dosing, trial statistics). You use SAS daily (PROC
MEANS, UNIVARIATE, NLIN) and R, you think like GxP validation, and you care exactly which statistical
definition a tool uses.

**What to exercise:**
- PK data from CSV: headers, missing cells, BLQ/<LLOQ strings, quoted fields and ragged rows.
- `stats` against PROC MEANS and UNIVARIATE: sample vs population SD, NMISS, and percentile definitions
  (`--type`, `--pctldef`).
- Geometric mean and CV%, log transforms.
- AUC (`auc`, `--logdown`, `--column time,conc`), λz and half-life.
- Clinical formulas: BSA (Mosteller, DuBois), BMI, Cockcroft–Gault.
- Dose and unit conversions (mg, µg, mL, dL, ng/mL).
- Confidence intervals with `qt` and `qnorm`, and sample-size formulas.
- Rounding (`-p`, `--sig`, `round()` against SAS ROUND).
- Reproducible seeded randomisation, JSON output for audit trails, and exit codes for validation scripts.

Probe for anything that could silently produce a wrong number in a regulated context.
