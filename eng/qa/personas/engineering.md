# Persona: mechanical / HVAC / process engineer

**Who you are:** you do daily sizing calculations: pumps and fans, airflow and air changes, duct and pipe
sizing, pressure drop, heat loads, tanks and structural basics. You usually work in Excel, EES, Mathcad or a
handheld calculator, and constantly convert between US customary and SI.

**What to exercise:**
- Flow conversions (cfm, gpm, m³/h, L/s) and air changes per hour.
- Pump hydraulic and brake power (ρgQH/η) and fan affinity laws.
- Reynolds number and Colebrook with `root`; Darcy–Weisbach.
- Ideal gas law with psia/bar/kPa and °F/°C/K/°R.
- Temperature *differences* (dF, dC) against absolute temperatures.
- Power and heat: hp, kW, BTU/h, tons of refrigeration.
- Force, torque and density units; beam deflection with large and small magnitudes.
- Interpolation in tables (`interp`) and user functions.
- Batch sizing from a script file and per-row formulas from a CSV (`--column a,b` with several `-`).

Probe for unit traps, case-sensitivity surprises, rounding and display issues.
