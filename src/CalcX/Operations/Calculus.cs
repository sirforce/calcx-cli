using CalcX.Core;
using CalcX.Expressions;

namespace CalcX.Operations;

/// <summary>
/// Numerical calculus. Every method estimates its own error and reports only the digits that estimate
/// supports; when it can't reach a trustworthy answer it says so instead of printing a plausible number.
/// </summary>
internal static class Calculus
{
    /// <summary>A value rounded to the significant digits an absolute error estimate supports (at most max).</summary>
    public static double Trusted(double value, double error, int max)
    {
        if (value == 0 || !double.IsFinite(value))
        {
            return value;
        }
        if (Math.Abs(value) <= error)
        {
            return 0; // no digit is trustworthy: zero to the precision available (root "x^2" 1 gave 2e-16)
        }
        var digits = error <= 0 ? max : (int)Math.Floor(Math.Log10(Math.Abs(value) / error));
        return Format.Significant(value, Math.Clamp(digits, 1, max));
    }

    private static double Eval(Func<double, double> f, double x, string what)
    {
        var y = FpGuard.Eval(f, x, out var e);
        if (e is not null)
        {
            throw e.ExitCode == ExitCodes.CalculationError
                ? CalcException.Calculation($"f({Format.Shortest(x)}) is undefined ({LowerFirst(e.Message)}){what}")
                : e;
        }
        return double.IsFinite(y) ? y : throw CalcException.Calculation($"f({Format.Shortest(x)}) is not finite{what}");
    }

    /// <summary>A positive bound rounded up to 2 significant digits, so the printed bound is still a bound.</summary>
    private static double RoundUp(double bound)
    {
        if (!(bound > 0) || !double.IsFinite(bound))
        {
            return bound;
        }
        var unit = Math.Pow(10, Math.Floor(Math.Log10(bound)) - 1);
        return unit > 0 && double.IsFinite(bound / unit) ? Math.Ceiling(bound / unit * (1 - 1e-15)) * unit : bound;
    }

    private static string LowerFirst(string s) => s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    // ------------------------------------------------------------ derivative

    /// <summary>Ridders' method (central differences with Richardson extrapolation) from one starting step.</summary>
    /// <summary>
    /// Ridders' method: central differences with Richardson extrapolation, from one starting step. Steps are powers
    /// of two that halve each row, so near a large x (where doubles are coarse: 0.125 apart at 1e15) x ± h stays
    /// exact and the extrapolation's assumption of a fixed step ratio holds.
    /// </summary>
    private static (double Value, double Error, double Step) Ridders(Func<double, double> f, double x, double h, double fNoise = 0, Func<double, double>? noiseAt = null)
    {
        var bestStep = h; // the largest step the best estimate used: the scale on which f looked smooth
        const int n = 14;
        var table = new double[n, n];
        var valid = new bool[n];
        var best = double.NaN;
        var error = double.PositiveInfinity;
        var noise = 0.0; // rounding error carried by the difference quotients, which extrapolation can't remove
        h = Math.Pow(2, Math.Round(Math.Log2(h)));
        for (var i = 0; i < n; i++, h /= 2)
        {
            var (xp, xm) = (x + h, x - h);
            var span = xp - xm; // the span actually taken (x ± h rounds when h is below the spacing of doubles)
            if (span <= 0 || span != 2 * h)
            {
                if (i == 0 && span > 0)
                {
                    continue; // the first step doesn't fit exactly; the next, smaller ones may
                }
                break;
            }
            var fp = FpGuard.Eval(f, xp, out var e1);
            var fm = e1 is null ? FpGuard.Eval(f, xm, out e1) : double.NaN;
            if (e1 is not null)
            {
                if (e1.ExitCode != ExitCodes.CalculationError)
                {
                    throw e1; // a limit, not an undefined point
                }
                continue; // undefined at this step (ln(x) with a step past 0); smaller steps may be fine
            }
            table[i, 0] = (fp - fm) / span;
            valid[i] = double.IsFinite(table[i, 0]);
            var scale = 8 * 2.2e-16 / span; // multiplied before |f|, so f near 1e308 doesn't overflow the estimate
            // (fNoise is f's measured noise, which can be far above eps·|f|: the argument's rounding at large x. And
            // the noise at x ± h itself, whose terms can be far bigger than at x: x − sin(x) at 1e-9 has terms of
            // 1e-9 there and of 5e-4 at a step of 5e-4, and claimed a slope of 1.1e-16 ± 4e-20; R8-AERO-9.)
            var rowNoise = noiseAt is null ? fNoise : Math.Max(fNoise, noiseAt(h));
            noise = Math.Max(noise, 4 * double.Epsilon + 8 * 2.2e-16 * Math.Abs(table[i, 0]) + scale * Math.Abs(fp) + scale * Math.Abs(fm) + 4 * rowNoise / span);
            if (!valid[i] || i == 0 || !valid[i - 1])
            {
                continue;
            }
            var factor = 4.0;
            for (var j = 1; j <= i && valid[i - j]; j++, factor *= 4)
            {
                // t + (t − t₀)/(4^j − 1): the same extrapolation, without overflowing near 1e308 (exp at 709).
                table[i, j] = table[i, j - 1] + (table[i, j - 1] - table[i - 1, j - 1]) / (factor - 1);
                var e = Math.Max(Math.Max(Math.Abs(table[i, j] - table[i, j - 1]), Math.Abs(table[i, j] - table[i - 1, j - 1])), noise);
                if (e <= error && double.IsFinite(table[i, j]))
                {
                    error = e;
                    best = table[i, j];
                    bestStep = h * Math.Pow(2, j);
                }
            }
            var top = Math.Min(i, Enumerable.Range(0, i + 1).TakeWhile(j => valid[i - j]).Count() - 1);
            if (top >= 1 && i > 1 && Math.Abs(table[i, top] - table[i - 1, Math.Min(top, i - 1)]) >= 2 * error)
            {
                break;
            }
        }
        return (best, error, bestStep);
    }

    private static readonly double[] ConstantProbes = [1e-6, 1e-4, 1e-2];
    private const double SmallestNormal = 2.2250738585072014e-308;


    /// <summary>
    /// A jump, or, where doubles are coarse (sin at 1e16, where they are 2 apart), a function too fast for them: the
    /// samples look the same, and "f jumps" was the wrong reason there (R3-AERO-8).
    /// </summary>
    private static CalcException Jump(double x)
    {
        var spacing = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
        return CalcException.Calculation(spacing >= 1e-3
            ? $"The derivative at {Format.Shortest(x)} can't be resolved: doubles near x are {Format.Shortest(spacing)} apart, so f jumps there or varies faster than they can follow"
            : $"f jumps at {Format.Shortest(x)}, so it has no derivative there");
    }
    public static double Derivative(Func<double, double> f, double x, double? h0)
    {
        var fx = Eval(f, x, ", so f has no derivative there");
        var scale = Math.Max(1, Math.Abs(x));
        // Try starting steps across many scales: sin(1000x) needs a small one, x³ at 1e8 a large one.
        // Near 0 (|x| < 1), steps relative to |x| too: x³ at 1e-10 varies on the scale of x, not of 1.
        double[] factors = [1, 0.1, 1e-2, 1e-3, 1e-4, 1e-5, 1e-6, 1e-7];
        double[] steps = h0 is { } h
            ? [h]
            // Steps relative to |x| (x³ at 1e8), absolute ones (sin(x) at 1e12 varies on the scale of 1, not of x),
            // and relative to |x| near 0 (x³ at 1e-10). The candidate with the smallest error estimate wins.
            : [.. factors.Select(k => k * scale), .. Math.Abs(x) > 1 ? factors : [], .. x != 0 && Math.Abs(x) < 1 ? factors.Select(k => k * Math.Abs(x)) : [],
                // and multiples of the spacing of doubles at x, so at 1e15 (spacing 0.125) there are enough exact rows
                // — only where doubles are coarse next to the smallest regular step; elsewhere such tiny steps are
                // just noise, and one became the reference for sin(1e5·x) at 1.249 (QA round 5).
                .. Math.Abs(x) > 1 && 1024 * (Math.BitIncrement(Math.Abs(x)) - Math.Abs(x)) > 1e-7
                    ? new[] { 1 << 10, 1 << 16, 1 << 20 }.Select(k => k * (Math.BitIncrement(Math.Abs(x)) - Math.Abs(x))) : []];
        // Candidates whose error estimate is acceptable. Steps far larger than f's features (sin(x) at 1e12 with
        // a step of 1e11) can agree with each other on a wrong value, so the smallest acceptable step is the
        // reference, and the answer is the most precise candidate that agrees with it.
        var candidates = new List<(double Value, double Error, double Step)>();
        var used = new Dictionary<double, double>(); // starting step → the step its best estimate used
        // f's own rounding noise at x, measured: a central difference over a step h can't be better than
        // noise / h, whatever Ridders' estimate says. At large x the argument's rounding dominates
        // (7000·cos(2πx/5400) at 3.15e7 is noisy at 3e-8), and the smallest step that looked acceptable had won
        // with 4 good digits (R6-AERO-1).
        // And from the size of f's terms (TermNoise): a staircase wider than any probe of x (exp(x) − 1 − x at 1e-12
        // is flat for 2.2e-16 at a time) looked noise-free, and its slope was read as −1 (R8-AERO-5).
        var termNoise = TermNoise(f, x);
        var noise = Math.Max(h0 is null ? Noise(f, x) : 0, termNoise);
        var noiseCache = new Dictionary<double, double>();
        double NoiseAt(double h)
        {
            if (!noiseCache.TryGetValue(h, out var n))
            {
                n = noiseCache[h] = Math.Max(TermNoise(f, x + h, 3), TermNoise(f, x - h, 3));
            }
            return n;
        }
        var runs = new List<(double Value, double Error, double Used)>();
        foreach (var step in steps)
        {
            var (value, e, usedStep) = Ridders(f, x, step, noise, NoiseAt);
            used[step] = usedStep;
            if (double.IsFinite(value) && double.IsFinite(e))
            {
                runs.Add((value, e, usedStep));
            }
            if (double.IsFinite(value) && double.IsFinite(e) && e <= 1e-6 * Math.Max(1, Math.Abs(value)))
            {
                candidates.Add((value, e, step));
            }
        }
        var (best, error, bestStep) = (double.NaN, double.PositiveInfinity, 0.0);
        if (candidates.Count > 0)
        {
            // A candidate counts when one from a different starting step (×2 or more) agrees with it within their
            // errors: each Ridders run shrinks its step 14 times, so agreement across starting steps is real
            // evidence, while a lone value may be noise its own estimate missed. The smallest acceptable step had
            // been the reference, and at large x its rounding noise (from f's argument) won: sin(x/1000) at 1e7
            // was refused and 7000·cos(2πx/5400) at 3.15e7 had 4 good digits (R6-AERO-1).
            bool Agree((double Value, double Error, double Step) p, (double Value, double Error, double Step) q) =>
                Math.Abs(p.Value - q.Value) <= 2 * (p.Error + q.Error) + 1e-12 * Math.Abs(p.Value);
            // The steps each estimate actually used must differ ×4 or more: starts of 1e-5 and 3.8e-6 round to
            // neighbouring powers of two, share 13 of 14 rows, and "agreed" on the same noise (off by 2e-4).
            bool Corroborates((double Value, double Error, double Step) p, (double Value, double Error, double Step) q) =>
                (used[q.Step] >= 4 * used[p.Step] || used[p.Step] >= 4 * used[q.Step]) && Agree(p, q);
            var corroborated = candidates.Where(c => candidates.Any(o => Corroborates(c, o))).ToList();
            if (corroborated.Count == 0)
            {
                // A kink (abs(x − 16.37)): one-sided slopes, each steady as the step shrinks, that differ.
                double Side(int side, double h) => side * (SafeEval(f, x + side * h) - fx) / h;
                var (h1, h2) = (1e-6 * scale, 1e-8 * scale);
                var (l1, l2, r1, r2) = (Side(-1, h1), Side(-1, h2), Side(1, h1), Side(1, h2));
                bool Steady(double a, double b) => double.IsFinite(a) && double.IsFinite(b) && Math.Abs(a - b) <= 1e-4 * Math.Max(Math.Abs(a), Math.Abs(b)) + 1e-12;
                if (Steady(l1, l2) && Steady(r1, r2) && Math.Abs(l2 - r2) > 1e-3 * Math.Max(1, Math.Max(Math.Abs(l2), Math.Abs(r2))))
                {
                    throw CalcException.Calculation(
                        $"f isn't differentiable at {Format.Shortest(x)}: the slopes from the left and the right differ ({Format.Shortest(Format.Significant(l2, 6))} vs {Format.Shortest(Format.Significant(r2, 6))})");
                }
                var gap = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
                throw CalcException.Calculation(gap > 1e-9
                    ? $"The derivative at {Format.Shortest(x)} can't be resolved: doubles near x are {Format.Shortest(gap)} apart, too coarse for f's features"
                    : $"f changes too steeply at {Format.Shortest(x)} for its derivative to be resolved");
            }
            // The most precise relative to its size: a near-zero average of sin over many periods has a tiny
            // absolute error but none of the slope's digits.
            // The most local agreeing group wins: values from steps far larger than f's features (averages of a
            // cosine over many periods) can agree with each other too, precisely and wrongly. Within that group,
            // the most precise relative to its size.
            // Among estimates with digits to spare (an error under 1e-6 of the value) when two such agree: one without
            // a digit (7.9e-7 ± 5e-7) agrees with everything, and let a wide average over many periods of a cosine
            // (1.131e-6 ± 1e-15) win next to the true 7.88e-7 (R8-AERO-6).
            static bool Precise((double Value, double Error, double Step) c) => c.Error <= 1e-6 * Math.Abs(c.Value);
            var precise = corroborated.Where(c => Precise(c) && corroborated.Any(o => Precise(o) && Corroborates(c, o))).ToList();
            var pool = precise.Count > 0 ? precise : corroborated;
            var mostLocal = pool.MinBy(c => used[c.Step]);
            var chosen = pool.Where(c => Agree(c, mostLocal)).MinBy(c => c.Error / Math.Max(Math.Abs(c.Value), double.Epsilon));
            // Cross-check: no estimate over a smaller step (×4 or more) may contradict the answer beyond both errors. A
            // kink just beside x (abs(x − 1000) at 999.999) or a feature narrower than the chosen step shows up there
            // first (R8-AERO-4).
            // (Every run counts, not only those precise enough to be candidates: beside a kink 2e-9 away, at 188.86, the
            // runs inside it are noisy but still a slope of 2x − 0.403, not the 2x averaged across it.)
            var contradiction = runs.FirstOrDefault(r => r.Used * 4 <= used[chosen.Step]
                && Math.Abs(r.Value - chosen.Value) > 4 * r.Error + 2 * chosen.Error + 1e-12 * Math.Abs(chosen.Value));
            // And central differences at the narrowest steps the noise allows (to 1e-4 of the slope), below every run:
            // a kink 2e-9 from x at 188.86 is inside all of them, and only there does the slope differ. Two neighbouring
            // steps must agree on the different slope, so one noisy difference can't refuse a good answer.
            var spacingAt = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
            var narrow = Math.Max(2 * noise / (1e-4 * Math.Max(Math.Abs(chosen.Value), chosen.Error)), 64 * spacingAt);
            narrow = double.IsFinite(narrow) && narrow > 0 ? Math.Pow(2, Math.Ceiling(Math.Log2(narrow))) : double.PositiveInfinity;
            (double Value, double Error) Central(double t)
            {
                var c = (SafeEval(f, x + t) - SafeEval(f, x - t)) / ((x + t) - (x - t));
                return (c, 4 * Math.Max(noise, NoiseAt(t)) / t + 8 * 2.2e-16 * Math.Abs(c));
            }
            bool Differs((double Value, double Error) c) =>
                double.IsFinite(c.Value) && Math.Abs(c.Value - chosen.Value) > 3 * c.Error + 2 * chosen.Error + 1e-12 * Math.Abs(chosen.Value);
            var previous = (Value: double.NaN, Error: 0.0);
            for (var t = narrow; contradiction.Used == 0 && t * 4 <= used[chosen.Step]; t *= 2)
            {
                var near = Central(t);
                if (Differs(near) && Differs(previous) && Math.Sign(near.Value - chosen.Value) == Math.Sign(previous.Value - chosen.Value)
                    && Math.Abs(near.Value - previous.Value) <= 2 * (near.Error + previous.Error))
                {
                    contradiction = (previous.Value, previous.Error, t / 2);
                }
                previous = near;
            }
            if (contradiction.Used != 0)
            {
                // (Where doubles near x are coarse next to the step, that is the reason: sin(x) at 1e15.)
                if (spacingAt > 1e-9)
                {
                    throw CalcException.Calculation(
                        $"The derivative at {Format.Shortest(x)} can't be resolved: doubles near x are {Format.Shortest(spacingAt)} apart, too coarse for f's features");
                }
                throw CalcException.Calculation(
                    $"The derivative at {Format.Shortest(x)} can't be resolved: estimates over different steps disagree ({Format.Shortest(Format.Significant(contradiction.Value, 6))} vs {Format.Shortest(Format.Significant(chosen.Value, 6))}), so f has a feature, kink or rounding staircase on the scale of the step",
                    "Check f near x (a nearby kink or jump), or give a step: calcx derivative \"f\" x <step>.");
            }
            // Left with only such averages (steps far coarser than f, as for sin at 1e15): a value that claims to be
            // non-zero but has no digit to 0.1% isn't a slope.
            if (Math.Abs(chosen.Value) > chosen.Error && chosen.Error > 1e-3 * Math.Abs(chosen.Value))
            {
                // Rounding noise, not coarse doubles: say how much is known (exp(x) − 1 − x at 1e-12 is 1e-12 ± 4e-14;
                // "changes too steeply" was wrong there; R8-AERO-5).
                var usedStep = used[chosen.Step];
                RequireNormal(usedStep);
                if (Math.Max(noise, NoiseAt(usedStep)) > 1e-6 * Math.Abs(chosen.Value) * usedStep)
                {
                    throw CalcException.Calculation(
                        $"The slope at {Format.Shortest(x)} is mostly lost in f's rounding noise: about {Format.Shortest(Format.Significant(chosen.Value, 2))} ± {Format.Shortest(Format.Significant(RoundUp(chosen.Error), 2))}, too few digits to report",
                        "Rewrite f so it doesn't subtract nearly equal values, e.g. exp(x) - 1 - x as expm1(x) - x.");
                }
                var gap = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
                throw CalcException.Calculation(gap > 1e-9
                    ? $"The derivative at {Format.Shortest(x)} can't be resolved: doubles near x are {Format.Shortest(gap)} apart, too coarse for f's features"
                    : $"f changes too steeply at {Format.Shortest(x)} for its derivative to be resolved");
            }
            (best, error) = (chosen.Value, chosen.Error);
            // The kink test needs the local scale: the smallest step that agrees with the answer.
            bestStep = corroborated.Where(c => Agree(c, chosen)).Min(c => used[c.Step]);
        }
        if (!double.IsFinite(best) || error > 1e-6 * Math.Max(1, Math.Abs(best)))
        {
            // A jump (floor at 2): f(x + t) − f(x − t) stays the same size as t shrinks a thousandfold. (Steps of
            // 1e-3 and 1e-6, not relative to a large x, where they would span many of f's features.)
            var t = 1e-3 * (x == 0 ? 1 : Math.Min(1, Math.Abs(x))); // inside a pole's neighbourhood at 1e-300 too
            var (wide, narrow) = (SafeEval(f, x + t) - SafeEval(f, x - t), SafeEval(f, x + t * 1e-3) - SafeEval(f, x - t * 1e-3));
            if (double.IsFinite(wide) && double.IsFinite(narrow) && narrow != 0 && Math.Abs(narrow) > 0.5 * Math.Abs(wide))
            {
                throw Jump(x);
            }
            // A slope beyond the double range (1/x at 1e-300 has slope −1e600), or f's rounding noise larger than
            // its change over every step tried (1e30 + x at 1): say which, not "isn't differentiable" (R6-AERO-6).
            var tiny = 1e-6 * (x == 0 ? 1 : Math.Abs(x));
            var (ahead, behind) = (SafeEval(f, x + tiny), SafeEval(f, x - tiny));
            if (double.IsFinite(ahead) && double.IsFinite(behind) && double.IsInfinity((ahead - behind) / (2 * tiny)))
            {
                throw CalcException.Calculation($"The slope at {Format.Shortest(x)} is beyond the range of a double (|slope| > 1.8e308)");
            }
            var widest = steps.Max();
            var change = Math.Abs(SafeEval(f, x + widest) - SafeEval(f, x - widest));
            if (termNoise >= SmallestNormal && double.IsFinite(change) && change <= 1e3 * termNoise)
            {
                throw CalcException.Calculation(
                    $"f's rounding noise at {Format.Shortest(x)} (about ±{Format.Shortest(Format.Significant(RoundUp(termNoise), 2))}, from terms much larger than f's changes there) hides its slope over every step tried",
                    "Rewrite f without the large terms that cancel, e.g. differentiate x rather than 1e30 + x.");
            }
            // Estimates with a digit or two, agreeing across steps ×4 apart, but too noisy for the 1e-6 a slope needs:
            // say how much is known (1.9e54·cos(x/1875) near 0 has slope −1.9e42 under noise of 2.6e38).
            var rough = runs.Where(r => r.Error < 0.5 * Math.Abs(r.Value)
                    && runs.Any(o => (o.Used >= 4 * r.Used || r.Used >= 4 * o.Used) && Math.Abs(o.Value - r.Value) <= 2 * (o.Error + r.Error)))
                .OrderBy(r => r.Error / Math.Abs(r.Value)).Take(1).ToList();
            if (rough.Count == 1 && Math.Max(noise, NoiseAt(rough[0].Used)) > 1e-6 * Math.Abs(rough[0].Value) * rough[0].Used)
            {
                throw CalcException.Calculation(
                    $"The slope at {Format.Shortest(x)} is mostly lost in f's rounding noise: about {Format.Shortest(Format.Significant(rough[0].Value, 2))} ± {Format.Shortest(Format.Significant(RoundUp(rough[0].Error), 2))}, too few digits to report",
                    "Rewrite f so its terms don't dwarf its changes near x.");
            }
            throw CalcException.Calculation($"f isn't differentiable at {Format.Shortest(x)}, or changes too steeply to tell");
        }
        // A kink (abs(x) at 0): the one-sided slopes differ by an amount that doesn't shrink with the step.
        // A kink (abs(x) at 0): (f(x+s) − 2f(x) + f(x−s))/s is the jump in slope, the same at every small s. For a
        // smooth f it shrinks with s; rounding noise grows as s shrinks (and can be far above eps·|f|: sin(1000x)
        // rounds 1000x first). So a kink is a bend that stays flat, within a factor of 2, over s, s/8 and s/64.
        // (A one-step noise model refused smooth points in rounds 4 and 5.)
        double Bend(double s) => (SafeEval(f, x + s) - 2 * fx + SafeEval(f, x - s)) / s;
        var spacing = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
        var s1 = Math.Max(bestStep * 1e-2, 512 * spacing);
        double[] bends = [Bend(s1), Bend(s1 / 8), Bend(s1 / 64)];
        var (bend1, bend2) = (bends[0], bends[1]);
        var flat = bends.All(double.IsFinite) && bends.All(b => Math.Sign(b) == Math.Sign(bends[0]) && b != 0)
            && bends.Max(Math.Abs) <= 2 * bends.Min(Math.Abs);
        // A jump (floor at 2): f(x+s) − f(x−s) doesn't shrink with s. A cusp (sqrt|x| at 0): the bend grows
        // steadily (≈ ×2.8 per ×8 step for a square root), unlike noise, whose growth is erratic.
        double Span(double t) => SafeEval(f, x + t) - SafeEval(f, x - t);
        var (span1, span3) = (Span(s1), Span(s1 / 64));
        // Only when the test steps are set by f (not by the spacing of doubles at x, which at 2e14 spans a fair
        // part of sin's period).
        var local = bestStep * 1e-2 >= 512 * spacing;
        if (local && double.IsFinite(span1) && double.IsFinite(span3) && Math.Abs(span1) > 1e-12 * Math.Max(1, Math.Abs(fx)) && Math.Abs(span3) > 0.5 * Math.Abs(span1))
        {
            throw Jump(x);
        }
        var (r12, r23) = (bends[1] / bends[0], bends[2] / bends[1]);
        if (local && bends.All(double.IsFinite) && r12 is > 1.5 and < 6 && r23 is > 1.5 and < 6 && Math.Max(r12, r23) / Math.Min(r12, r23) < 1.5
            && Math.Abs(bends[2]) > 1e-3 * Math.Max(1, Math.Abs(best)))
        {
            throw CalcException.Calculation($"f's slope at {Format.Shortest(x)} is infinite or undefined (it steepens without bound there)");
        }
        if (flat && Math.Abs(bend1) > 1e-6 * Math.Max(1, Math.Abs(best)))
        {
            throw CalcException.Calculation(
                spacing > 1e-6 * Math.Max(1, Math.Abs(best)) && 64 * spacing > 1e-3
                    ? $"The derivative at {Format.Shortest(x)} can't be resolved: doubles near x are {Format.Shortest(spacing)} apart, too coarse for f's features"
                    : $"f isn't differentiable at {Format.Shortest(x)}: the slopes from the left and the right differ ({Format.Shortest(Format.Significant(best - bend2 / 2, 6))} vs {Format.Shortest(Format.Significant(best + bend2 / 2, 6))})");
        }
        // f exactly constant around x, out to 1% of the scale (5, floor(x) at 7.3, sign(x) at 2): the slope is 0.
        // A full-precision value that only looks constant (atan near 1e15 is π/2 to every digit, its slope 1e-30)
        // is rounding hiding a slope, so that goes on to the noise test below.
        var reach = Math.Max(1, Math.Abs(x));
        var shortValue = Format.Shortest(fx).TrimStart('-').Replace(".", "").TrimStart('0').Split('e')[0].Length < 12;
        if (shortValue && ConstantProbes.All(k => SafeEval(f, x + k * reach) == fx && SafeEval(f, x - k * reach) == fx))
        {
            // Constant here, but is it a step function (floor, sign: a jump further out) or a smooth one that has
            // saturated (tanh at 20 is 1 to every digit, its slope 1.7e-17)? Look further out: the first change
            // is a jump for the one, and tiny for the other (R6-AERO-4).
            // ×1.25 steps, so a saturating approach isn't stepped over (tanh at 60 jumped from 1 straight to −1); and
            // only while x ± d is finite (a constant at 1e301 looped until the budget ran out; R7-SEC-3).
            for (var d = 0.04 * reach; d <= 1e8 * reach && double.IsFinite(x + d) && double.IsFinite(x - d); d *= 1.25)
            {
                var change = Math.Max(Delta(x + d), Delta(x - d));
                if (change > 0)
                {
                    // (Or at the level of f's terms' rounding: 1 − cos(x/9004000) at −0.0235 is exactly 0 until cos
                    // rounds below 1 further out, and its slope of −2.9e-16 had been printed as 0; R8-AERO-9.)
                    // (No bound is stated: f's changes are hidden by rounding out to here, and a slope can hide under
                    // them at any scale: 2.415e9 + 1.5e-6·sin(x/0.06445) has slope 1.1e-5, and round 7 said it was
                    // below 4.3e-8; R7-AERO-4.)
                    if (change <= 1e-3 * Math.Max(Math.Abs(fx), SmallestNormal) || change <= 100 * Math.Max(termNoise, TermNoise(f, x + d, 3)))
                    {
                        throw CalcException.Calculation(
                            $"The slope at {Format.Shortest(x)} is smaller than f's rounding noise there: f doesn't change, to rounding, from {Format.Shortest(Format.Significant(x - ConstantProbes[^1] * reach, 6))} to {Format.Shortest(Format.Significant(x + ConstantProbes[^1] * reach, 6))}, so its slope can't be told from 0",
                            "Rewrite f so it doesn't subtract nearly equal values, e.g. 1 - tanh(x) as 2/(exp(2x) + 1).");
                    }
                    break;
                }
            }
            return 0;
        }
        // f's values beside x below the normal double range (x² at 1e-160 is 1e-320) have lost their digits to
        // underflow: no difference of them means anything, whatever the error estimate says. (Exactly 0 because f's
        // terms cancel, as x − sin(x) at 1e-9 does, isn't underflow: their rounding noise is a normal number, and that
        // goes on to the noise tests; R8-AERO-9.)
        void RequireNormal(double step)
        {
            if (termNoise < SmallestNormal && new[] { x - step, x + step }.Any(at => Math.Abs(SafeEval(f, at)) < SmallestNormal))
            {
                throw CalcException.Calculation(
                    $"f's values near {Format.Shortest(x)} are too small for a double (they underflow below {Format.Shortest(Format.Significant(SmallestNormal, 3))}), so its slope there can't be measured",
                    "Rescale f, e.g. differentiate 1e300*f and divide the slope by 1e300.");
            }
        }
        double Delta(double at) => SafeEval(f, at) is var y && double.IsFinite(y) ? Math.Abs(y - fx) : 0;
        RequireNormal(bestStep);
        // A slope no bigger than its own error estimate is zero to the precision available when f itself is ~0
        // there (x³ at 0 gave 3e-32). Where f isn't ~0, the slope is just below f's rounding noise (tanh at 18,
        // atan at 1e15): say so rather than print a confident 0.
        // Exactly 0 only when the error isn't f's rounding noise: 1 − cos(x/9004000) is 0 near −0.0235 and its slope of
        // −2.9e-16 is lost in noise, not 0 (R8-AERO-9). No bound on the slope is stated, only f's measured noise: a
        // slope bound from steps wider than f's features is an average, and round 7's were up to 1e10 times too
        // small (1 − cos x at 1e-6 "below 2.4e-16", slope 1e-6; 2.415e9 + 1.5e-6·sin(x/0.06445) "below 4.3e-8",
        // slope 1.1e-5; R7-AERO-4).
        if (Math.Abs(best) <= error)
        {
            if (Math.Abs(fx) <= 1e3 * error * Math.Max(bestStep, double.Epsilon) && 2 * noise / Math.Max(bestStep, double.Epsilon) <= 0.25 * error)
            {
                return 0;
            }
            throw CalcException.Calculation(
                $"The slope at {Format.Shortest(x)} is smaller than f's rounding noise there (f is {Format.Shortest(Format.Significant(fx, 6))} ± {Format.Shortest(Format.Significant(RoundUp(Math.Max(noise, 2.2e-16 * Math.Abs(fx))), 2))} to rounding); it can't be told from 0",
                "Rewrite f so it doesn't subtract nearly equal values, e.g. 1 - tanh(x) as 2/(exp(2x) + 1).");
        }
        return Trusted(best, error, 10);
    }

    /// <summary>
    /// The rounding noise of f near x, from sixth differences at the spacing of doubles: they cancel any smooth
    /// f to about spacing⁶·f⁽⁶⁾, so what is left is noise, √924 times its size (C(12, 6) = 924). A quadratic fit
    /// over more points took sin's own curvature at 1e14 for noise.
    /// </summary>
    private static double Noise(Func<double, double> f, double x)
    {
        // At 1, 3 and 9 times the spacing. Rounding of a computed argument (x/1000 at 1e7) drifts like a slow
        // sawtooth that 17 neighbouring doubles don't show, but that is about the same size at 3 and 9 spacings;
        // f's own curvature (sin at 1e14, where 9 spacings is 0.14) grows 729-fold from 3 to 9 and isn't noise.
        var spacing = Math.BitIncrement(Math.Abs(x)) - Math.Abs(x);
        var noise = 0.0;
        // (Round 7 also probed at 1e-11 to 1e-7 of |x|, for cancellation whose staircase is wider than a few
        // spacings; TermNoise measures that directly now. Those wider probes reached a kink 1e-3 away from 999.999,
        // took it for noise, and let an average across the kink win; R8-AERO-4.)
        var (n1, n3, n9) = (SixthDifferences(f, x, spacing), SixthDifferences(f, x, 3 * spacing), SixthDifferences(f, x, 9 * spacing));
        // Growth far beyond noise's from 3 to 9 units (729-fold for a smooth f) is curvature, which says nothing
        // about noise (sin(2πx/175) at 2e8 was refused; round 7).
        noise = n9 <= 10 * Math.Max(n3, double.Epsilon * double.Epsilon) ? Math.Max(Math.Max(n1, n3), n9) : Math.Max(n1, n3);
        return noise;
    }

    /// <summary>
    /// How far a root's position is uncertain beyond Newton's or Brent's own estimate: the width of any plateau
    /// f sits on beside it (cosh x − 1 − 1e-20 is −1e-20 all the way from −1e-8 to 1.5e-8, and the root was
    /// placed at the plateau's edge with 13 digits), and f's noise divided by its slope ((1 + x)³ − 1 − 3x − 3x²
    /// rounds to noise near 0) (R7-AERO-7).
    /// </summary>
    private static double RootUncertainty(Func<double, double> f, double x)
    {
        var spacing = Math.Max(Math.BitIncrement(Math.Abs(x)) - Math.Abs(x), double.Epsilon);
        double Plateau(int direction)
        {
            var first = SafeEval(f, x + direction * spacing);
            var reach = spacing;
            for (var k = 0; k < 1100 && double.IsFinite(reach) && SafeEval(f, x + direction * 2 * reach) == first; k++)
            {
                reach *= 2;
            }
            return reach > 4 * spacing ? 2 * reach : 0; // (f stays at that value for reach, but not for 2·reach)
        }
        var plateau = Math.Max(Plateau(-1), Plateau(1));
        // (Noise from the size of f's terms too: 1 + x − 1.000000001 is exactly 0 over 2e-16 around its root, and
        // the root was printed with 12 digits; R8-AERO-7.)
        var noise = Math.Max(Noise(f, x), TermNoise(f, x));
        if (noise == 0)
        {
            return plateau;
        }
        // How far |f| stays within four times its noise of 0 on each side: the root can be anywhere in there. (Round 7
        // divided the noise by the slope over the smallest step clear of the noise, which near cosh(x) − 1 − 1e-20's
        // root is far steeper than at the root itself, and kept a digit the noise had erased; R7-AERO-7.)
        var top = Math.Max(Math.Abs(x), 4 * plateau);
        double Reach(int direction)
        {
            for (var (d, k) = (spacing, 0); k < 1100 && d <= top; k++, d *= 2)
            {
                var y = SafeEval(f, x + direction * d);
                if (!double.IsFinite(y) || Math.Abs(y) > 4 * noise)
                {
                    return d;
                }
            }
            return top;
        }
        return Math.Max(plateau, Math.Max(Reach(-1), Reach(1)));
    }

    /// <summary>
    /// f's rounding noise at x from the size of its terms: the largest change in f(x) when every operation inside f
    /// is rounded one unit up or down at random (see <see cref="Evaluator.Jitter"/>). Unlike differences of f at
    /// nearby x, this sees cancellation whose staircase is wider than any probe: exp(x) − 1 − x at 1e-12 (R8-AERO-5),
    /// 1 + x − 1.000000001 at its root (R8-AERO-7), and (1 + 3/x)^(x/3) far out (R8-AERO-3).
    /// </summary>
    internal static double TermNoise(Func<double, double> f, double x, int seeds = 6)
    {
        var fx = SafeEval(f, x);
        if (!double.IsFinite(fx))
        {
            return 0;
        }
        var noise = 0.0;
        for (var seed = 1UL; seed <= (ulong)seeds; seed++)
        {
            double y;
            Evaluator.Jitter = seed * 0x9E3779B97F4A7C15UL;
            try
            {
                y = SafeEval(f, x);
            }
            finally
            {
                Evaluator.Jitter = 0;
            }
            if (double.IsFinite(y))
            {
                noise = Math.Max(noise, Math.Abs(y - fx));
            }
        }
        return noise;
    }

    private static readonly int[] Binomial6 = [1, -6, 15, -20, 15, -6, 1];

    private static double SixthDifferences(Func<double, double> f, double x, double u)
    {
        const int points = 17;
        var ys = new double[points];
        for (var k = 0; k < points; k++)
        {
            ys[k] = SafeEval(f, x + (k - points / 2) * u);
            if (!double.IsFinite(ys[k]))
            {
                return 0;
            }
        }
        double sum = 0;
        var count = 0;
        for (var start = 0; start + 6 < points; start++, count++)
        {
            double difference = 0;
            for (var j = 0; j <= 6; j++)
            {
                difference += Binomial6[j] * ys[start + j];
            }
            sum += difference * difference;
        }
        var rms = Math.Sqrt(sum / count / 924);
        return double.IsFinite(rms) ? rms : 0; // near overflow (exp at 709) the differences themselves overflow
    }

    // ------------------------------------------------------------ integrate

    // Gauss–Kronrod 7/15 nodes and weights on [−1, 1].
    private static readonly double[] KronrodNodes = [0.991455371120812639, 0.949107912342758525, 0.864864423359769073, 0.741531185599394440, 0.586087235467691130, 0.405845151377397167, 0.207784955007898468, 0.0];
    private static readonly double[] KronrodWeights = [0.022935322010529225, 0.063092092629978553, 0.104790010322250184, 0.140653259715525919, 0.169004726639267903, 0.190350578064785410, 0.204432940075298892, 0.209482141084727828];
    private static readonly double[] GaussWeights = [0.129484966168869693, 0.279705391489276668, 0.381830050505118945, 0.417959183673469388];

    private sealed record Panel(double A, double B, double Value, double Error, double Abs);

    private static Panel Kronrod(Func<double, double> g, double a, double b)
    {
        var center = (a + b) / 2;
        var half = (b - a) / 2;
        var fc = g(center);
        var kronrod = fc * KronrodWeights[7];
        var gauss = fc * GaussWeights[3];
        var abs = Math.Abs(fc) * KronrodWeights[7];
        for (var i = 0; i < 7; i++)
        {
            var dx = half * KronrodNodes[i];
            var f1 = g(center - dx);
            var f2 = g(center + dx);
            kronrod += (f1 + f2) * KronrodWeights[i];
            abs += (Math.Abs(f1) + Math.Abs(f2)) * KronrodWeights[i];
            if (i % 2 == 1)
            {
                gauss += (f1 + f2) * GaussWeights[i / 2];
            }
        }
        return new Panel(a, b, kronrod * half, Math.Abs((kronrod - gauss) * half), abs * Math.Abs(half));
    }

    /// <summary>Global adaptive Gauss–Kronrod: always refine the panel with the largest error.</summary>
    private static (double Value, double Error, double Abs) AdaptiveKronrod(Func<double, double> g, double a, double b)
    {
        const int initialPanels = 256;
        const int maxPanels = 20_000;
        var queue = new PriorityQueue<Panel, double>();
        double total = 0, error = 0, abs = 0;
        for (var i = 0; i < initialPanels; i++)
        {
            var p = Kronrod(g, a + (b - a) * i / initialPanels, a + (b - a) * (i + 1) / initialPanels);
            queue.Enqueue(p, -p.Error);
            total += p.Value;
            error += p.Error;
            abs += p.Abs;
        }
        for (var count = initialPanels; count < maxPanels; count++)
        {
            if (error <= Math.Max(1e-14 * Math.Abs(total), 1e-15 * abs))
            {
                break;
            }
            var worst = queue.Dequeue();
            var mid = (worst.A + worst.B) / 2;
            if (mid <= worst.A || mid >= worst.B)
            {
                break; // the panel can't be split further in double precision
            }
            var left = Kronrod(g, worst.A, mid);
            var right = Kronrod(g, mid, worst.B);
            total += left.Value + right.Value - worst.Value;
            error += left.Error + right.Error - worst.Error;
            abs += left.Abs + right.Abs - worst.Abs;
            queue.Enqueue(left, -left.Error);
            queue.Enqueue(right, -right.Error);
        }
        // Recompute the error sum from the panels to shed accumulated rounding.
        var exactError = queue.UnorderedItems.Sum(item => item.Element.Error);
        return (total, exactError, abs);
    }

    /// <summary>Tanh-sinh (double exponential) quadrature: robust for integrable endpoint singularities.</summary>
    private static (double Value, double Error) TanhSinh(Func<double, double> g, double a, double b)
    {
        var half = (b - a) / 2;
        var center = (a + b) / 2;
        double previous = double.NaN, estimate = double.NaN;
        var h = 1.0;
        var sum = g(center) * Math.PI / 2;
        for (var level = 0; level < 9; level++)
        {
            var start = level == 0 ? 1 : 1;
            var stepK = level == 0 ? 1 : 2;
            for (var k = start; ; k += stepK)
            {
                var t = k * h;
                var u = Math.PI / 2 * Math.Sinh(t);
                var cosh = Math.Cosh(u);
                var x = Math.Tanh(u);
                var w = Math.PI / 2 * Math.Cosh(t) / (cosh * cosh);
                if (w < 1e-300 || 1 - Math.Abs(x) == 0)
                {
                    break;
                }
                double term = 0;
                var xr = center + half * x;
                var xl = center - half * x;
                if (xr < b && xr > a)
                {
                    term += g(xr);
                }
                if (xl > a && xl < b)
                {
                    term += g(xl);
                }
                sum += w * term;
                if (k > 10_000)
                {
                    break;
                }
            }
            previous = estimate;
            estimate = sum * h * half;
            h /= 2;
        }
        return (estimate, double.IsNaN(previous) ? double.PositiveInfinity : Math.Abs(estimate - previous));
    }

    private static bool IsInfinite(string text, out int sign)
    {
        var t = text.Trim().ToLowerInvariant().Replace("(", "", StringComparison.Ordinal).Replace(")", "", StringComparison.Ordinal);
        sign = t.StartsWith('-') ? -1 : 1;
        return t.TrimStart('-', '+') is "inf" or "infinity" or "∞";
    }

    /// <summary>Parses an integration limit: a number, or inf / -inf.</summary>
    public static double Limit(string text, Context ctx) =>
        IsInfinite(text, out var sign) ? sign * double.PositiveInfinity : Binder.ParseNumber(text, ctx).Value;

    public static double Integrate(Func<double, double> f, double a, double b, long? intervals, Action<string>? note = null)
    {
        if (a == b)
        {
            return 0;
        }
        if (a > b)
        {
            return -Integrate(f, b, a, intervals, note);
        }
        // Infinite limits: substitute x = a + t/(1−t) on [0, 1), or x = t/(1−t²) on (−1, 1).
        Func<double, double> g;
        double lo, hi;
        if (double.IsInfinity(a) && double.IsInfinity(b))
        {
            g = t => Eval(f, t / (1 - t * t), "") * (1 + t * t) / ((1 - t * t) * (1 - t * t));
            (lo, hi) = (-1, 1);
        }
        else if (double.IsInfinity(b))
        {
            g = t => Eval(f, a + t / (1 - t), "") / ((1 - t) * (1 - t));
            (lo, hi) = (0, 1);
        }
        else if (double.IsInfinity(a))
        {
            g = t => Eval(f, b - (1 - t) / t, "") / (t * t);
            (lo, hi) = (0, 1);
        }
        else
        {
            // Subdividing toward a singular end makes nodes round onto it. Doubles crowd near 0 (1/sqrt(x) on
            // [0, 1] works), but near 1 they're 1.1e-16 apart, too coarse to integrate 1/sqrt(1-x) accurately.
            // Clamping the nodes inside gave wrong digits and made 1/(1-x) look finite, so refuse and explain.
            g = x =>
            {
                if (x != b || b == 0)
                {
                    return Eval(f, x, ": the integral may diverge");
                }
                var y = FpGuard.Eval(f, x, out var e);
                return e is null && double.IsFinite(y)
                    ? y
                    : e is { ExitCode: not ExitCodes.CalculationError }
                        ? throw e
                        : throw CalcException.Calculation(
                            $"f({Format.Shortest(b)}) is undefined, and samples can't get closer to {Format.Shortest(b)} than double precision allows: the integral may diverge",
                            $"If f is singular only at the upper limit, move that end to 0 by substituting x = {Format.Shortest(b)} - t, e.g. integrate \"1/sqrt(1-x)\" 0 1 as integrate \"1/sqrt(t)\" 0 1.");
            };
            (lo, hi) = (a, b);
        }

        if (intervals is { } count)
        {
            // Composite Simpson's rule with a fixed (even) number of intervals, as asked.
            var m = count + count % 2;
            if (m < 2)
            {
                throw CalcException.Usage("Use at least 2 intervals");
            }
            if (m > Limits.Iterations)
            {
                throw CalcException.Limit($"intervals is limited to {Limits.Show(Limits.Iterations)}");
            }
            var step = (hi - lo) / m;
            var sum = g(lo) + g(hi);
            for (long i = 1; i < m; i++)
            {
                sum += g(lo + i * step) * (i % 2 == 1 ? 4 : 2);
            }
            return sum * step / 3;
        }

        var (value, error, abs) = AdaptiveKronrod(g, lo, hi);
        if (!double.IsFinite(value) || !double.IsFinite(error))
        {
            throw CalcException.Calculation("The integral diverges (it grows without bound)");
        }
        if (abs == 0)
        {
            // Every sample was exactly 0. Over an infinite range that's almost certainly a feature far out that the
            // samples missed (exp(-(x-3000)^2) on [0, inf)), so refuse. Over a finite range the integral is often
            // really 0 (a coast phase, max(0, x - 5) on [0, 5]), so give 0 and say what to check.
            if (double.IsInfinity(a) || double.IsInfinity(b))
            {
                throw CalcException.Calculation(
                    "f was 0 at every point sampled, so a narrow peak or a feature far from the ends may have been missed",
                    "Integrate over a finite range around where f isn't zero, e.g. calcx integrate \"exp(-x^2)\" -10 10.");
            }
            // f non-zero but tiny over a tiny range (x on [0, 1e-310]): the integral underflows, f wasn't 0.
            var middle = SafeEval(f, a / 2 + b / 2);
            note?.Invoke(middle != 0 && double.IsFinite(middle) && Math.Abs(middle) * Math.Abs(b - a) < 1e-290
                ? "the integral is below the smallest double, so it rounds to 0 (f isn't 0, but f × the range underflows)"
                : "f was 0 at every point sampled; if it has a peak narrower than the range / 4000, integrate over a range around it");
            return 0;
        }
        if (error > 1e-10 * Math.Max(Math.Abs(value), 1e-300))
        {
            // Not converged (an endpoint singularity, say): try tanh-sinh and keep the better estimate.
            // tanh-sinh evaluates closer to the endpoints; if f is undefined there, keep the Kronrod result.
            var (ts, tsError) = FpGuard.Try(() => TanhSinh(g, lo, hi), _ => (double.NaN, double.PositiveInfinity), e => e.ExitCode == ExitCodes.CalculationError);
            if (double.IsFinite(ts) && tsError < error)
            {
                (value, error) = (ts, tsError);
            }
        }
        // Cancellation: a result smaller than the rounding noise of the integrand's own size is zero.
        if (Math.Abs(value) <= Math.Max(error, 1e-15 * abs) * 10 && error <= 1e-10 * abs)
        {
            return 0;
        }
        if (error > 1e-4 * Math.Abs(value))
        {
            throw CalcException.Calculation(
                $"The integral didn't converge (estimate {Format.Shortest(Format.Significant(value, 6))} ± {Format.Shortest(Format.Significant(error, 2))}): f may be singular, oscillate too fast, or the integral may diverge",
                "Split the interval at problem points, or give a number of intervals.");
        }
        return Trusted(value, Math.Max(error, 1e-15 * abs), 12);
    }

    // ------------------------------------------------------------ root

    /// <summary>Brent's method on a bracket where f changes sign: guaranteed, and fast near the root.</summary>
    private static (double Root, double Error) Brent(Func<double, double> f, double a, double b, double fa, double fb)
    {
        double c = a, fc = fa, d = b - a, e = d;
        // Bisection alone can need ~2100 halvings to pin a root at 1e-300 inside [0, 1]: 200 left x² − 1e-100 at 0.
        for (var i = 0; i < 2500; i++)
        {
            if (Math.Sign(fb) == Math.Sign(fc))
            {
                (c, fc) = (a, fa);
                d = e = b - a;
            }
            if (Math.Abs(fc) < Math.Abs(fb))
            {
                (a, b, c) = (b, c, b);
                (fa, fb, fc) = (fb, fc, fb);
            }
            var tol = 2 * double.Epsilon + 2e-16 * Math.Abs(b);
            var m = (c - b) / 2;
            if (fb == 0)
            {
                return (b, 0); // landed exactly on the root
            }
            if (Math.Abs(m) <= tol)
            {
                return (b, Math.Abs(m));
            }
            if (Math.Abs(e) >= tol && Math.Abs(fa) > Math.Abs(fb))
            {
                double p, q;
                var s = fb / fa;
                if (a == c)
                {
                    p = 2 * m * s;
                    q = 1 - s;
                }
                else
                {
                    var qq = fa / fc;
                    var r = fb / fc;
                    p = s * (2 * m * qq * (qq - r) - (b - a) * (r - 1));
                    q = (qq - 1) * (r - 1) * (s - 1);
                }
                if (p > 0)
                {
                    q = -q;
                }
                p = Math.Abs(p);
                if (2 * p < Math.Min(3 * m * q - Math.Abs(tol * q), Math.Abs(e * q)))
                {
                    e = d;
                    d = p / q;
                }
                else
                {
                    d = m;
                    e = m;
                }
            }
            else
            {
                d = m;
                e = m;
            }
            (a, fa) = (b, fb);
            b += Math.Abs(d) > tol ? d : (m > 0 ? tol : -tol);
            fb = f(b);
        }
        return (b, Math.Abs(c - b));
    }

    /// <summary>
    /// An exact zero of f that's only underflow or cancellation (exp(-x) at 755, 1 − 1/(1 + e^−x) at 45) is not a
    /// root: there f is ~0 on both sides with no sign change. A true root (x − 3e-20) changes sign nearby, and a
    /// double root (x²) is clearly non-zero nearby.
    /// </summary>
    private static void RequireSignChange(Func<double, double> f, double x)
    {
        var d = 1e-6 * Math.Max(Math.Abs(x), 1);
        var (left, right) = (SafeEval(f, x - d), SafeEval(f, x + d));
        var signChange = Math.Sign(left) * Math.Sign(right) < 0;
        var tinyBothSides = Math.Abs(left) < 1e-300 && Math.Abs(right) < 1e-300 && Math.Abs(SafeEval(f, x)) < 1e-300;
        if (!signChange && tinyBothSides)
        {
            throw CalcException.Calculation(
                $"f is 0 at {Format.Shortest(Format.Significant(x, 12))} only because it underflows or cancels there; it doesn't change sign, so this isn't a root",
                "Rewrite f to avoid the cancellation, or look for a root elsewhere.");
        }
    }

    /// <summary>
    /// f is 0, or has the other sign, somewhere within radius of x: a closest approach that stays above 0
    /// ((x − 3)² + 1e-30, cosh x − 1 + 1e-20) isn't a root, and was reported as one (R6-AERO-3).
    /// </summary>
    private static void RequireReachesZero(Func<double, double> f, double x, Action<string>? note, double radius, double value)
    {
        var smallest = Math.Abs(value);
        bool Reached(double at)
        {
            var y = SafeEval(f, at);
            return y == 0 || (double.IsFinite(y) && Math.Sign(y) != Math.Sign(value));
        }
        for (var k = -32; k <= 32; k++)
        {
            if (Reached(x + k * radius / 32))
            {
                return;
            }
        }
        // An even-multiplicity root ((x − 2)⁴) is 0 at one double only: find the smallest |f| in the range and
        // look there.
        double lo = x - radius, hi = x + radius, closest = x;
        const double golden = 0.6180339887498949;
        for (var i = 0; i < 200 && hi > lo; i++)
        {
            var (m1, m2) = (hi - golden * (hi - lo), lo + golden * (hi - lo));
            if (m1 >= m2 || m1 <= lo || m2 >= hi)
            {
                break;
            }
            var (y1, y2) = (Math.Abs(SafeEval(f, m1)), Math.Abs(SafeEval(f, m2)));
            if (y1 < smallest)
            {
                (smallest, closest) = (y1, m1);
            }
            if (y2 < smallest)
            {
                (smallest, closest) = (y2, m2);
            }
            if (y1 <= y2)
            {
                hi = m2;
            }
            else
            {
                lo = m1;
            }
        }
        for (double at = lo, k = 0; k < 64 && at <= hi; k++, at = Math.BitIncrement(at))
        {
            if (Reached(at))
            {
                return;
            }
        }
        // Within rounding of 0: a double root of g² can't reach 0 when no double makes g exactly 0 ((x² − 2)² comes
        // within 2.4e-30), and is accepted, with a note saying how close f came (R7-AERO-6). "Within rounding" is
        // f's own rounding noise there, in f's units: round 7's 1e3·ε²·x² refused 1e6·(x² − 2)² and accepted
        // (x − 1e6)² + 1e-19, whose closest approach is a hundred times its noise (R8-AERO-8).
        // But not a flat minimum: cosh(x) − 1 + 1e-20 is exactly 1e-20 over a run of doubles around 0, a constant
        // offset that rounding can't remove, so that is a near miss whatever its noise elsewhere (R6-AERO-3); g² near
        // its root changes from one double to the next.
        var step = Math.Max(Math.BitIncrement(Math.Abs(closest)) - Math.Abs(closest), double.Epsilon);
        var level = SafeEval(f, closest);
        var flat = Enumerable.Range(1, 8).All(k => SafeEval(f, closest + k * step) == level && SafeEval(f, closest - k * step) == level);
        if (!flat && smallest <= 10 * TermNoise(f, closest))
        {
            note?.Invoke($"f comes within {Format.Shortest(Format.Significant(smallest, 2))} of 0 near the root, not to 0: a double root to within rounding, or a closest approach that small");
            return;
        }
        throw CalcException.Calculation(
            $"f comes within {Format.Shortest(Format.Significant(Math.Abs(value), 3))} of 0 near {Format.Shortest(Format.Significant(x, 12))} but doesn't reach it: no root there",
            "A closest approach isn't a root; minimize f to find it.");
    }

    /// <summary>A sign change where |f| isn't small is a pole or a jump, not a root.</summary>
    private static double CheckRoot(Func<double, double> f, double root, double scale)
    {
        var fr = SafeEval(f, root);
        if (double.IsFinite(fr) && Math.Abs(fr) > 1e-6 * Math.Max(1, scale))
        {
            // |f| isn't small in absolute terms, but f may simply be large (G·M·m/r² − F is 1e20 at its scale).
            // A root is where f is tiny next to its values a little way off; at a pole or jump it isn't.
            var d = 1e-6 * Math.Max(Math.Abs(root), double.Epsilon);
            var near = Math.Min(Math.Abs(SafeEval(f, root - d)), Math.Abs(SafeEval(f, root + d)));
            if (double.IsFinite(near) && Math.Abs(fr) <= 1e-3 * near)
            {
                return fr;
            }
        }
        if (!double.IsFinite(fr) || Math.Abs(fr) > 1e-6 * Math.Max(1, scale))
        {
            throw CalcException.Calculation(
                $"f changes sign at {Format.Shortest(Format.Significant(root, 12))} but isn't zero there: a pole or a jump, not a root",
                "Choose a range or starting point away from the discontinuity.");
        }
        return fr;
    }

    /// <summary>f(x), or NaN where f is undefined or not finite (see <see cref="FpGuard"/>).</summary>
    private static double SafeEval(Func<double, double> f, double x)
    {
        var y = FpGuard.Eval(f, x, out var e);
        if (e is { ExitCode: not ExitCodes.CalculationError })
        {
            throw e; // a limit, not an undefined point
        }
        return double.IsFinite(y) ? y : double.NaN;
    }

    private static (double Root, double Error) Bracketed(Func<double, double> f, double lo, double hi, double flo, double fhi)
    {
        double Strict(double x)
        {
            var y = SafeEval(f, x);
            return double.IsNaN(y)
                ? throw CalcException.Calculation($"f is undefined at {Format.Shortest(x)} inside the range: a pole or gap, not a root")
                : y;
        }
        var (root, error) = Brent(Strict, lo, hi, flo, fhi);
        CheckRoot(f, root, Math.Max(Math.Abs(flo), Math.Abs(fhi)));
        RequireSignChange(f, root);
        if (SafeEval(f, root) == 0)
        {
            // Brent stops wherever f first rounds to 0 (x³ at −4e-109, by underflow): the root is anywhere f is 0.
            var (middle, halfWidth) = ZeroInterval(f, root);
            return (middle, Math.Max(error, halfWidth));
        }
        return (root, Math.Max(error, RootUncertainty(f, root)));
    }

    /// <summary>
    /// The interval around x where f is exactly 0 (x⁴ near 0 underflows, 1 − cos x near 0 cancels): at a multiple
    /// root the root is anywhere in it, so its middle and half-width are the answer and its error.
    /// </summary>
    private static (double Middle, double HalfWidth) ZeroInterval(Func<double, double> f, double at)
    {
        double Edge(double direction)
        {
            var reach = Math.Max(1e-16 * Math.Abs(at), double.Epsilon);
            for (var k = 0; k < 2200 && double.IsFinite(reach) && SafeEval(f, at + direction * 2 * reach) == 0; k++)
            {
                reach *= 2;
            }
            return at + direction * 2 * reach; // (f is 0 out to reach, but not out to 2·reach: the outer bound)
        }
        // The outer bounds, so the half-width covers the whole interval: with the inner ones, 12250·(1 + x/814000) −
        // 12250·(1 + 8.01736e-9/814000), 0 from 7.86e-9 to 8.04e-9, printed 7.9e-9 (R8-AERO-7).
        var (left, right) = (Edge(-1), Edge(1));
        return (left / 2 + right / 2, (right - left) / 2);
    }

    /// <summary>
    /// A root rounded to the digits its error supports. When the error reaches past 0 and f(0) isn't 0, no digit is
    /// known, and 0 would be a wrong answer: cosh(x) − 1 − 1e-20 is −1e-20 to rounding from −1.5e-8 to 1.5e-8, and its
    /// root at 1.41e-10 was printed as 2e-8 or 0 (R7-AERO-7).
    /// </summary>
    private static double Located(Func<double, double> f, double root, double error)
    {
        if (Math.Abs(root) <= error && SafeEval(f, 0) is var at0 && at0 != 0)
        {
            throw CalcException.Calculation(
                $"f is within its rounding noise of 0 from {Format.Shortest(Format.Significant(root - error, 2))} to {Format.Shortest(Format.Significant(root + error, 2))}, so its root there can't be placed more closely",
                "Rewrite f to avoid the cancellation, e.g. cosh(x) - 1 as 2*sinh(x/2)^2.");
        }
        return Trusted(root, error, 13);
    }

    public static double FindRoot(Func<double, double> f, double guess, double? other, Action<string>? note = null)
    {
        double? Safe(double x) => SafeEval(f, x) is var y && double.IsNaN(y) ? null : y;
        (double, double) Bracketed(double lo, double hi, double flo, double fhi) => Calculus.Bracketed(f, lo, hi, flo, fhi);

        if (other is { } b)
        {
            var (lo, hi) = guess < b ? (guess, b) : (b, guess);
            var flo = Safe(lo) ?? throw CalcException.Calculation($"f is undefined at {Format.Shortest(lo)}");
            var fhi = Safe(hi) ?? throw CalcException.Calculation($"f is undefined at {Format.Shortest(hi)}");
            if (flo == 0)
            {
                RequireSignChange(f, lo);
                return lo;
            }
            if (fhi == 0)
            {
                RequireSignChange(f, hi);
                return hi;
            }
            if (Math.Sign(flo) == Math.Sign(fhi))
            {
                throw CalcException.Calculation($"f has the same sign at {Format.Shortest(lo)} and {Format.Shortest(hi)}; give a range where it changes sign");
            }
            var (root, error) = Bracketed(lo, hi, flo, fhi);
            return Located(f, root, Math.Max(error, 1e-16 * Math.Abs(root)));
        }

        // Newton's method from the guess; any step that leaves f's domain falls back to a bracket search.
        // The slope is a central difference scaled to x (6e-6·|x|), which works near roots of any multiplicity
        // and size; the strict derivative refused near (x − 2)⁴'s root, where f' is tiny.
        // The step shrinks with Newton's last step, so near a multiple root ((x − 2)⁴, where a step of 6e-6·|x|
        // overestimates f' and stalls) it stays below the distance to the root; it widens again where f is too
        // flat or too coarsely rounded to differ across it (1 − cos x, x⁴ near underflow).
        double Slope(double at, double previous)
        {
            var scale = at == 0 ? 1 : Math.Abs(at); // at exactly 0 there is no relative scale: use 1
            var h = Math.Max(Math.Min(6e-6 * scale, previous / 8), 1e-13 * scale);
            for (var k = 0; k < 60 && h <= 0.25 * scale; k++, h *= 4)
            {
                var (up, down) = (SafeEval(f, at + h), SafeEval(f, at - h));
                var central = (up - down) / ((at + h) - (at - h));
                if (double.IsNaN(central))
                {
                    break;
                }
                if (double.IsFinite(central) && central != 0)
                {
                    return central;
                }
            }
            // No fallback to Derivative here: its refusals are exceptions, and in the Native AOT build catching one
            // (even through FpGuard) left FindRoot's doubles corrupted, so 1 − cos x lost its root (QA round 5).
            return double.NaN;
        }
        var x = guess;
        var fx = Safe(x);
        var fx0 = fx;
        var lastStep = double.PositiveInfinity;
        var (steady, steadyStep, linearRun) = (0.0, 0.0, 0);
        var previousRatio = 1.0;
        var ratio = 0.0; // last step / the one before: ~0 for quadratic convergence, near a constant for a multiple root
        for (var i = 0; i < 2000 && fx is { } value; i++)
        {
            if (value == 0)
            {
                RequireSignChange(f, x);
                // Exactly zero. At a simple root (f' clearly non-zero) x is as good as a double gets; at a multiple
                // root the band where f is 0 bounds the error.
                var slope = Slope(x, lastStep);
                // Compare f' with f's average slope from the guess, so the test doesn't depend on f's units
                // (1e-6·(x − 2) has slope 1e-6 everywhere: simple).
                var secant = fx0 is { } start && x != guess ? Math.Abs(start / (x - guess)) : 1;
                var simple = Math.Abs(slope) > 1e-6 * secant && ratio < 0.1;
                if (simple)
                {
                    // (Still as uncertain as the plateau of zeros or the noise around it: R8-AERO-7.)
                    return Located(f, x, Math.Max(1e-16 * Math.Abs(x), RootUncertainty(f, x)));
                }
                var (middle, halfWidth) = ZeroInterval(f, x);
                return Located(f, middle, Math.Max(halfWidth, 1e-16 * Math.Abs(middle)));
            }
            var d = Slope(x, lastStep);
            if (d == 0 || double.IsNaN(d))
            {
                // f is too flat to measure a slope (1 − cos x near 0 is a few rounding steps above 0, and the last
                // steps are noise). If Newton had been closing in linearly, as at a multiple root, the root lies
                // within the geometric tail of those steps.
                if (steady > 0 && fx0 is { } first && Math.Abs(value) <= 1e-12 * Math.Max(Math.Abs(first), double.Epsilon))
                {
                    RequireSignChange(f, x);
                    var tail = Math.Max(lastStep, steadyStep) / (1 - steady);
                    // f must actually reach 0 (or change sign) near x: (x − 3)² + 1e-30 comes within 1e-30 of it and
                    // stops, and was reported as a root at 3 (R6-AERO-3).
                    RequireReachesZero(f, x, note, Math.Max(2 * tail, 0.5 * Math.Abs(x)), value);
                    // Where f is subnormal it has no digits left to place the root by: it is 0 to within |x| (x³
                    // from 0.5 stopped at 2e-108 and printed it; R6-AERO-5).
                    if (Math.Abs(value) < SmallestNormal)
                    {
                        tail = Math.Max(tail, Math.Abs(x));
                    }
                    // (And the plateau f sits on, or its noise: cosh(x) − 1 − 1e-20 stops at the plateau's edge, 1.5e-8,
                    // and printed 2e-8 for a root at 1.41e-10; R7-AERO-7.)
                    return Located(f, x, Math.Max(Math.Max(tail, RootUncertainty(f, x)), 1e-16 * Math.Abs(x)));
                }
                break;
            }
            var next = x - value / d;
            var fnext = Safe(next);
            if (fnext is null)
            {
                break;
            }
            var step = Math.Abs(next - x);
            ratio = double.IsFinite(lastStep) && lastStep > 0 ? step / lastStep : 0;
            lastStep = step;
            x = next;
            // Several steps in a row shrinking by a steady factor: linear convergence, as at a multiple root.
            linearRun = ratio is > 0.1 and < 0.99 ? linearRun + 1 : ratio < 0.1 ? 0 : linearRun;
            // Converging quadratically (two such steps running; one can be noise near a flat root): an earlier linear
            // run says nothing about the error (sin(x) from 2e6 printed 2000000; R7-AERO-2).
            if (ratio is < 0.1 and > 0 && previousRatio is < 0.1 and > 0)
            {
                (steady, steadyStep) = (0, 0);
            }
            previousRatio = ratio;
            if (linearRun >= 3 && ratio is > 0.1 and < 0.99)
            {
                (steady, steadyStep) = (ratio, step);
            }
            fx = fnext;
            // Converged to a relative 4e-16 (so a root at 1e-20 isn't cut off at 1e-16), or stuck (the step no longer
            // moves x). Far from a root Newton can look linear (x² − c halves x), so linear convergence alone isn't a
            // stop: a multiple root ends when f reaches exactly 0, in the branch above.
            if (lastStep <= 4e-16 * Math.Abs(x) || lastStep == 0)
            {
                CheckRoot(f, x, 1);
                RequireSignChange(f, x);
                if (fnext.Value != 0)
                {
                    // How far the root may still be: the geometric tail of the steps, or of the last steady linear run
                    // when Newton stalled at the end ((x − 2)⁴ stops with a step of 0, 3e-14 short).
                    var remaining = Math.Max(ratio is > 0.1 and < 0.99 ? lastStep * ratio / (1 - ratio) : lastStep,
                        (lastStep == 0 || ratio >= 0.1) && steady > 0 ? steadyStep / (1 - steady) : 0);
                    // (At least 1e-12 of x: roots are reported to 13 digits, so a zero that close is the same root.)
                    RequireReachesZero(f, x, note, Math.Max(Math.Max(Math.Max(64 * lastStep, 4 * remaining), 16 * (Math.BitIncrement(Math.Abs(x)) - Math.Abs(x))), 1e-12 * Math.Abs(x)), fnext.Value);
                }
                var linear = ratio is > 0.1 and < 0.99;
                var nextStep = double.IsFinite(fnext.Value / d) ? Math.Abs(fnext.Value / d) : lastStep;
                // (At least the steady tail when Newton stalled: x³ from 0.5 stopped at 2e-108 and printed it; R6-AERO-5.)
                // The steady tail counts only when Newton stalled (no quadratic finish): sin(x) from 2e6 had a linear
                // run far from the root, and its tail rounded the answer to 2000000 (R7-AERO-2).
                var stalled = lastStep == 0 || ratio >= 0.1;
                var error = Math.Max(Math.Max(linear ? lastStep * ratio / (1 - ratio) : nextStep, stalled && steady > 0 ? steadyStep / (1 - steady) : 0),
                    RootUncertainty(f, x));
                return Located(f, x, Math.Max(error, 1e-16 * Math.Abs(x)));
            }
        }
        // Search outward from the guess for a sign change — additively, and multiplicatively toward zero and
        // infinity (so a guess of 0.5 finds a Colebrook friction factor of 0.0186) — then use Brent's method.
        var f0 = Safe(guess);
        var width = Math.Max(1, Math.Abs(guess)) / 10;
        for (var i = 0; i < 1500 && double.IsFinite(width); i++, width *= 1.6)
        {
            var factor = Math.Pow(1.6, i + 1);
            double[] edges = guess == 0 ? [guess + width, guess - width] : [guess + width, guess - width, guess / factor, guess * factor];
            foreach (var edge in edges)
            {
                // An exact 0 isn't a sign change (1 − cos x is 0 near 0 by cancellation, and never negative).
                if (Safe(edge) is { } fe && fe != 0 && f0 is { } f00 && Math.Sign(fe) != Math.Sign(f00))
                {
                    var (lo, hi, flo, fhi) = edge < guess ? (edge, guess, fe, f00) : (guess, edge, f00, fe);
                    var (root, error) = Bracketed(lo, hi, flo, fhi);
                    return Located(f, root, Math.Max(error, 1e-16 * Math.Abs(root)));
                }
            }
        }
        throw CalcException.Calculation($"No root found near {Format.Shortest(guess)}; try another starting point, or give a range: calcx root \"f\" <a> <b>");
    }
}
