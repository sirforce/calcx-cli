using CalcX.Core;
using CalcX.Expressions;
using static CalcX.Operations.Param;

namespace CalcX.Operations;

/// <summary>Geometry, units, calculus, random numbers and expressions.</summary>
internal static class Misc
{
    // ------------------------------------------------------------ geometry

    private static List<(double X, double Y)> Points(double[] c, string op)
    {
        if (c.Length % 2 == 1)
        {
            throw CalcException.Usage($"{op} takes x y pairs, got an odd number of coordinates");
        }
        return [.. c.Chunk(2).Select(p => (p[0], p[1]))];
    }

    private static (double[] P, double[] Q) TwoPoints(double[] c, string op)
    {
        if (c.Length is not (4 or 6))
        {
            throw CalcException.Usage($"{op} takes 4 numbers (x1 y1 x2 y2) or 6 (x1 y1 z1 x2 y2 z2)");
        }
        var d = c.Length / 2;
        return (c[..d], c[d..]);
    }

    private static double NonNegative(double r, string what) => r < 0 ? throw CalcException.Usage($"The {what} must not be negative") : r;

    // ------------------------------------------------------------ calculus

    /// <summary>
    /// Numerical methods are only accurate to so many digits; rounding to those digits prints 12 rather than
    /// 11.9999999999999: roots to 14 significant digits, integrals to 12, derivatives to 10.
    /// </summary>
    private static double Significant(double x, int digits) => Format.Significant(x, digits);

    /// <summary>
    /// The limit of f at a (or at ±∞: f(±1/t) as t → 0⁺), from one side or both. In order:
    /// - f continuous at a: f(a) itself (exp(20x) at 0 had "doesn't settle");
    /// - steps that don't shrink, all one way: f grows without bound;
    /// - values whose size keeps shrinking, even with changing sign: 0 (sin(x)/x at ∞ was "oscillates");
    /// - otherwise Richardson extrapolation of f at halving steps, cut off where rounding noise starts
    ///   ((3x + 2)/(x + 7) at ∞ and (exp(30x) − 1)/x at 0 were refused; R6-AERO-2).
    /// </summary>
    private static double Limit(Func<double, double> f, double a, string? side, string? label = null)
    {
        var infinite = label is not null; // the caller passes f(±1/t) and a = 0
        var scale = Math.Max(1, Math.Abs(a));
        double Eval(double x)
        {
            var y = FpGuard.Eval(f, x, out var e);
            return e is { ExitCode: not ExitCodes.CalculationError } ? throw e : double.IsFinite(y) ? y : double.NaN;
        }
        (double Value, double Error) Approach(int dir)
        {
            var where = label ?? (Format.Shortest(a) + (side is null ? "" : $" from the {side}"));
            var ys = new List<double>();
            var xs = new List<double>();
            // h down to 1e-15 of the scale (at ∞, t down to 1e-19): past that a + h rounds or f only cancels.
            for (var k = 0; k <= (infinite ? 62 : 46); k++)
            {
                var h = 0.1 * scale * Math.Pow(2, -k);
                var x = a + dir * h;
                if (x == a)
                {
                    break;
                }
                var y = Eval(x);
                if (double.IsNaN(y))
                {
                    ys.Clear(); // a pole or gap between a and the larger steps (1/(1 + 20x) at −0.05): start after it
                    xs.Clear();
                    continue;
                }
                ys.Add(y);
                xs.Add(x);
            }
            if (ys.Count == 0)
            {
                return (double.NaN, 0); // f undefined on this side (x·ln x left of 0): the caller decides
            }
            if (ys.Count < 6)
            {
                throw CalcException.Calculation($"The limit at {where} does not exist or is infinite");
            }
            // f continuous at a: the values close in on f(a) (to 1e-4 of it: a square-root approach is slow, and
            // extrapolating it lost the last digits; R7-AERO-9).
            // The distances must keep shrinking to the end, or be down to rounding: a jump of 1e-5 (1 + 1e-5·sign(x)) or
            // floor(x·1e6)/1e6's step of 1e-6 at 0.5 stays the same size, and was taken for f(a) (R8-AERO-1,
            // R7-AERO-10).
            if (!infinite && Eval(a) is var at && !double.IsNaN(at))
            {
                var devs = ys.Select(y => Math.Abs(y - at)).ToList();
                var rounding = 4 * (Math.BitIncrement(Math.Abs(at)) - Math.Abs(at));
                if (devs[^1] <= 1e-4 * Math.Max(1, Math.Abs(at))
                    && devs.TakeLast(6).Zip(devs.TakeLast(6).Skip(1), (p, q) => q < p || q <= rounding).All(closer => closer))
                {
                    return (at, 0);
                }
            }
            // f's rounding noise at each sample, from the size of its terms (see Calculus.TermNoise): it tells real
            // changes in f from noise, where the size or pattern of the steps can't ((1 + 3/x)^(x/3) at ∞ ended in
            // noise that repeated values in pairs, and 2.8339 was printed for e; R8-AERO-3).
            var noises = xs.Select(x => Calculus.TermNoise(f, x, 3)).ToList();
            // A real change after the start (a plateau, then a drop: L + A·exp(−(x/s)²) at ∞, whose steps grow over the
            // drop) means f hadn't reached its approach yet: start again after it. Round 7 cut there as if it were
            // noise and returned the plateau, L + A (R8-AERO-2).
            for (var pass = 0; pass < 8; pass++)
            {
                var restart = Settle(ys, noises, out var result);
                if (restart <= 0 || ys.Count - restart < 6)
                {
                    return result ?? throw CalcException.Calculation(restart > 0
                        ? $"Couldn't find the limit at {where}: f is still changing at the smallest steps tried"
                        : $"Couldn't find the limit at {where}: f doesn't settle near it");
                }
                ys.RemoveRange(0, restart);
                noises.RemoveRange(0, restart);
            }
            throw CalcException.Calculation($"Couldn't find the limit at {where}: f doesn't settle near it");
        }

        // The limit of the samples ys (h halving), returning 0, or the index to start again from when f is still in a
        // transition there. It throws when it refuses.
        int Settle(List<double> ys, List<double> noises, out (double Value, double Error)? result)
        {
            result = null;
            var where = label ?? (Format.Shortest(a) + (side is null ? "" : $" from the {side}"));
            ys = [.. ys];
            noises = [.. noises];
            // The same value to within rounding at every step (x^(1/ln x) is e everywhere).
            var mean = ys.Average();
            if (ys.Max() - ys.Min() <= 1e-13 * Math.Abs(mean))
            {
                result = (ys.All(y => y == ys[0]) ? ys[0] : mean, 1e-13 * Math.Abs(mean));
                return 0;
            }
            // Values that end exactly constant: arrived at smoothly (tanh at ∞ reaches 1), that is the limit; arrived
            // at by a jump (1 + t rounding to 1 in (1 + t)^(1/t)), it is rounding, and the values stop before it
            // (tanh at ∞ was "doesn't settle"; R7-AERO-8).
            var tail = ys.Count - 1;
            while (tail > 0 && ys[tail - 1] == ys[^1])
            {
                tail--;
            }
            if (ys.Count - tail >= 4 && tail > 0)
            {
                // Smooth: the steps into it shrink (in envelope: 3 + sin(x)/x reaches 3 oscillating), and the last is
                // no bigger than four times the largest of the few before.
                var steps = ys.Take(tail + 1).Zip(ys.Take(tail + 1).Skip(1), (p, q) => Math.Abs(q - p)).ToList();
                var recent = steps.SkipLast(1).TakeLast(4).DefaultIfEmpty(double.PositiveInfinity).Max();
                var earlier = steps.SkipLast(5).TakeLast(4).DefaultIfEmpty(double.PositiveInfinity).Max();
                var smooth = steps.Count < 2 || (steps[^1] <= 4 * recent && recent <= 1.2 * earlier);
                // Or a real drop onto it: from the largest step on, every step goes the same way and shrinks, and that
                // step is far above f's rounding noise (L + A·exp(−(x/s)²) at ∞ falls off a plateau onto L, and round
                // 7 returned the plateau; R8-AERO-2). A jump out of noise ((1 + t)^(1/t) rounding to 1) is neither.
                var signed = ys.Take(tail + 1).Zip(ys.Take(tail + 1).Skip(1), (p, q) => q - p).ToList();
                var peak = Enumerable.Range(0, signed.Count).MaxBy(j => Math.Abs(signed[j]));
                var arrival = signed.Skip(peak).ToList();
                var drop = arrival.All(step => Math.Sign(step) == Math.Sign(arrival[0]) || step == 0)
                    && arrival.Zip(arrival.Skip(1), (p, q) => Math.Abs(q) <= Math.Abs(p)).All(shrinks => shrinks)
                    && Math.Abs(arrival[0]) > 100 * Math.Max(noises[peak], noises[peak + 1]);
                if (smooth || drop)
                {
                    result = (ys[^1], 0);
                    return 0;
                }
                ys.RemoveRange(tail, ys.Count - tail);
                noises.RemoveRange(tail, noises.Count - tail);
            }
            // The distance to the last value shrinking geometrically, whatever its sign: the limit is that value
            // (sin(x)/x at ∞ is 0, 5 + 1e9/x at ∞ is 5, and 5 + sin(x)/x is 5). Round 6 tested only for 0, and
            // returned 0 for 5 + 1e9/x (R7-AERO-1). Values that collapse to one number at the end are cancellation
            // (sqrt(x² + x) − x at ∞ drops to 0), not this.
            if (ys.Count >= 17 && ys.TakeLast(4).Distinct().Count() > 1)
            {
                var target = ys[^1];
                var distances = ys.SkipLast(1).TakeLast(16).Select(y => Math.Abs(y - target)).Chunk(4).Select(c => c.Max()).ToList();
                // (And clear of f's noise there: noise wandering round a value shrinks like this too.)
                if (distances[0] > 0 && distances.Zip(distances.Skip(1), (p, q) => q * 3 <= p).All(shrinks => shrinks)
                    && distances[0] > 100 * noises.TakeLast(17).Max())
                {
                    result = (target, Math.Max(10 * distances[^1], 2 * noises.TakeLast(4).Max()));
                    return 0;
                }
            }
            // |f| falling all the way to an exact 0 (exp(−1/x²) at 0 underflows): the limit is 0. A sudden drop from a
            // non-zero level is cancellation instead, and is left to the extrapolation below.
            if (ys[^1] == 0 && ys[0] != 0 && ys.Zip(ys.Skip(1), (p, q) => Math.Abs(q) <= 0.75 * Math.Abs(p) || q == 0).All(falls => falls))
            {
                result = (0, 0);
                return 0;
            }
            var all = ys.Zip(ys.Skip(1), (p, q) => q - p).ToList();
            // Steps that don't shrink (by 2% or more), all one way, while |f| grows over the whole sequence: f grows
            // without bound (1/x at 0, ln x at ∞). Cancellation noise grows too, but only after the values had
            // settled ((cos x − 1 + x²/2)/x⁴ at 0 was "infinite"; R7-AERO-5), and a slowly converging 1 + 1/ln x
            // has shrinking steps: too slow to call, not infinite.
            var lastSteps = all.TakeLast(8).ToList();
            var magnitudes = ys.Select(Math.Abs).ToList();
            if (lastSteps.Count >= 6 && magnitudes.Zip(magnitudes.Skip(1), (p, q) => q >= p).All(grows => grows)
                && lastSteps.All(x => x != 0 && Math.Sign(x) == Math.Sign(lastSteps[0]))
                && lastSteps.Zip(lastSteps.Skip(1), (p, q) => Math.Abs(q) >= 0.98 * Math.Abs(p)).All(grows => grows))
            {
                throw CalcException.Calculation($"The limit at {where} is infinite");
            }
            // Rounding noise, measured: from the first sample whose noise reaches a quarter of the step into it, the
            // changes are rounding, not f's approach; what is left is extrapolated (at least 4 values), and the noise
            // there is a floor on the error.
            var noiseLevel = 0.0;
            for (var i = 2; i < ys.Count; i++)
            {
                if (noises[i] > 0 && noises[i] > 0.25 * Math.Abs(all[i - 1]))
                {
                    i = Math.Max(i, Math.Min(4, ys.Count));
                    noiseLevel = 2 * noises.Take(i).TakeLast(3).Max(); // (the noise of the values the answer rests on)
                    ys.RemoveRange(i, ys.Count - i);
                    noises.RemoveRange(i, noises.Count - i);
                    all.RemoveRange(i - 1, all.Count - (i - 1));
                    break;
                }
            }
            // Steps that grow, beyond what noise explains: either rounding of a kind the measurement doesn't see (cut
            // there, as before: converging values' steps shrink by a steady factor, ½ for an error linear in h; once
            // two in a row shrink by less than 0.8, cancellation has taken over), or a real change in f, far above its
            // noise: f hasn't reached its approach yet, so start again after it (R8-AERO-2).
            bool Real(int step) => Math.Abs(all[step]) > 100 * Math.Max(noises[step], noises[step + 1]);
            for (var i = 2; i < all.Count; i++)
            {
                // (A zero step followed by more change is noise repeating a value, not exact convergence.)
                var converged = all.Skip(i - 1).All(step => step == 0);
                if (converged || all[i - 1] == 0 || (Math.Abs(all[i]) > 0.8 * Math.Abs(all[i - 1]) && Math.Abs(all[i - 1]) < 0.5 * Math.Abs(all[0])
                    && (i + 1 >= all.Count || Math.Abs(all[i + 1]) > 0.8 * Math.Abs(all[i]))))
                {
                    if (!converged && all[i - 1] != 0 && Real(i) && Math.Sign(all[i]) == Math.Sign(all[i - 1]))
                    {
                        return i;
                    }
                    var smallest = Enumerable.Range(0, i).Where(j => all[j] != 0).DefaultIfEmpty(0).MinBy(j => Math.Abs(all[j]));
                    noiseLevel = Math.Max(noiseLevel, converged ? 0 : 2 * Math.Abs(all[smallest]));
                    var keep = Math.Max(smallest + 2, Math.Min(4, ys.Count));
                    ys.RemoveRange(keep, ys.Count - keep);
                    break;
                }
            }
            // Erratic noise ((1 − h)^(−1/h) wanders as h shrinks) may never grow twice in a row: cut at the smallest
            // step too, when a later one is four times bigger (and isn't a real change in f).
            if (noiseLevel == 0 && ys.Count > 4)
            {
                // Steps judged in pairs (the larger of each two): noise can repeat a value, making every other step
                // tiny.
                var kept = ys.Zip(ys.Skip(1), (p, q) => Math.Abs(q - p)).ToList();
                var paired = kept.Zip(kept.Skip(1), Math.Max).ToList();
                var smallest = paired.Count == 0 ? -1 : Enumerable.Range(0, paired.Count).MinBy(j => paired[j]);
                if (smallest >= 0 && paired[smallest] > 0
                    && Enumerable.Range(smallest + 1, paired.Count - smallest - 1).Any(j => paired[j] > 4 * paired[smallest] && !Real(j) && !Real(j + 1)))
                {
                    noiseLevel = 2 * paired[smallest];
                    var keep = Math.Max(smallest + 2, Math.Min(4, ys.Count));
                    ys.RemoveRange(keep, ys.Count - keep);
                }
            }
            if (ys.Count < 4)
            {
                throw CalcException.Calculation($"Couldn't find the limit at {where}: f doesn't settle near it");
            }
            var d = ys.Zip(ys.Skip(1), (p, q) => q - p).ToList();
            var best = d.Count - 1;
            var usable = ys;
            // Richardson extrapolation (h halves each step) over the usable values: the estimate whose last two
            // columns agree best, and that disagreement as its error.
            double value = usable[^1], error = Math.Abs(d[best]);
            var table = new List<double[]>();
            for (var i = 0; i < usable.Count; i++)
            {
                var row = new double[Math.Min(i + 1, 8)];
                row[0] = usable[i];
                for (var j = 1; j < row.Length; j++)
                {
                    row[j] = row[j - 1] + (row[j - 1] - table[i - 1][j - 1]) / (Math.Pow(2, j) - 1);
                    var disagreement = Math.Max(Math.Abs(row[j] - row[j - 1]), Math.Abs(row[j] - table[i - 1][j - 1]));
                    if (double.IsFinite(row[j]) && disagreement < error)
                    {
                        (value, error) = (row[j], disagreement);
                    }
                }
                table.Add(row);
            }
            var noise = 1e-6 * Math.Max(1, Math.Abs(value));
            if (error > noise)
            {
                var signChanges = all.Zip(all.Skip(1), (p, q) => Math.Abs(p) >= noise && Math.Abs(q) >= noise && p * q < 0).Count(change => change);
                throw signChanges >= 3
                    ? CalcException.Calculation($"Couldn't find the limit at {where}: f oscillates near it")
                    : CalcException.Calculation($"Couldn't find the limit at {where}: f converges too slowly or doesn't settle (≈ {Format.Shortest(Significant(ys[^1], 6))} near it)");
            }
            // (×10: the agreement of two columns understates the error; (exp(x) − 1 − x)/x² printed 0.5000000001.)
            // (And no better than the noise level where the values were cut: (exp(x) − 1 − x − x²/2)/x³ claimed 9
            // digits with 7 right.)
            result = (value, Math.Max(10 * error, noiseLevel));
            return 0;
        }
        string Where() => label ?? Format.Shortest(a);
        if (side is not null)
        {
            var one = Approach(side == "left" ? -1 : 1);
            return double.IsNaN(one.Value) ? throw CalcException.Calculation($"f is undefined to the {side} of {Where()}") : Calculus.Trusted(one.Value, one.Error, 10);
        }
        var (left, leftError) = infinite ? (double.NaN, 0.0) : Approach(-1);
        var (right, rightError) = Approach(1);
        // Defined on one side only (x·ln x, sqrt(x) at 0): the limit within f's domain.
        if (double.IsNaN(left) || double.IsNaN(right))
        {
            return double.IsNaN(left) && double.IsNaN(right)
                ? throw CalcException.Calculation($"f is undefined near {Where()}")
                : double.IsNaN(left) ? Calculus.Trusted(right, rightError, 10) : Calculus.Trusted(left, leftError, 10);
        }
        // Different beyond both sides' errors (a jump), not just beyond a fixed tolerance.
        if (Math.Abs(left - right) > 2 * (leftError + rightError) + 1e-9 * Math.Max(1, Math.Max(Math.Abs(left), Math.Abs(right))))
        {
            throw CalcException.Calculation(
                $"The limit at {Format.Shortest(a)} does not exist: from the left ≈ {Format.Shortest(Significant(left, 6))}, from the right ≈ {Format.Shortest(Significant(right, 6))}");
        }
        return Calculus.Trusted((left + right) / 2, Math.Max(Math.Max(leftError, rightError), Math.Abs(left - right) / 2), 10);
    }

    private static (double X, double Value) Optimize(Func<double, double> f, double a, double b, int sign)
    {
        if (a > b)
        {
            (a, b) = (b, a);
        }
        double G(double x)
        {
            var y = FpGuard.Eval(f, x, out var e);
            return e is null ? sign * y : e.ExitCode == ExitCodes.CalculationError ? double.NaN : throw e;
        }
        // Coarse scan, then golden-section refinement around the best sample.
        const int steps = 2000;
        var bestX = a;
        var best = double.NegativeInfinity;
        for (var i = 0; i <= steps; i++)
        {
            var x = a + (b - a) * i / steps;
            var y = G(x);
            if (double.IsFinite(y) && y > best)
            {
                best = y;
                bestX = x;
            }
        }
        if (double.IsNegativeInfinity(best))
        {
            throw CalcException.Calculation("f is undefined on the whole interval");
        }
        var lo = Math.Max(a, bestX - (b - a) / steps);
        var hi = Math.Min(b, bestX + (b - a) / steps);
        var ratio = (Math.Sqrt(5) - 1) / 2;
        for (var i = 0; i < 100 && hi - lo > 1e-15 * Math.Max(1, Math.Abs(bestX)); i++)
        {
            var x1 = hi - ratio * (hi - lo);
            var x2 = lo + ratio * (hi - lo);
            if (G(x1) > G(x2))
            {
                hi = x2;
            }
            else
            {
                lo = x1;
            }
        }
        var refined = (lo + hi) / 2;
        var chosen = double.IsFinite(G(refined)) && G(refined) >= best ? refined : bestX;
        return (chosen, f(chosen));
    }

    private static readonly Param Fx = Txt("f(x)");
    private static readonly Flag At = new("at", "Print the x where the extreme value occurs instead of the value");
    private static readonly Flag Both = new("both", "Print both: the x where the extreme occurs and the value, as a point (x, value)");
    private static readonly Flag Integer = new("integer", "Integers only (min and max inclusive)", "int");

    private static (double Lo, double Hi) Range(double? min, double? max, bool integer)
    {
        if (min is not null && max is null)
        {
            throw CalcException.Usage("Give both min and max, or neither");
        }
        var lo = min ?? 0;
        var hi = max ?? (integer ? 100 : 1);
        if (lo > hi)
        {
            throw CalcException.Usage($"min ({Format.Shortest(lo)}) is greater than max ({Format.Shortest(hi)})");
        }
        if (integer)
        {
            (lo, hi) = (Math.Ceiling(lo), Math.Floor(hi));
            if (lo > hi)
            {
                throw CalcException.Usage("There is no integer between min and max");
            }
        }
        return (lo, hi);
    }

    public static IEnumerable<Operation> All() =>
    [
        new()
        {
            Name = "distance", Category = Category.Geometry, Summary = "Distance between two points in 2D or 3D",
            Params = [Nums("coordinates", 4)], Stdin = StdinMode.None,
            Examples = [("calcx distance 0 0 3 4", "5"), ("calcx distance 1 2 3 4 6 15", "13")],
            Run = i =>
            {
                var (p, q) = TwoPoints(i.Args.Ds(0), i.Name);
                return Statistics.Hypot([.. p.Zip(q, (x, y) => y - x)]);
            },
        },
        new()
        {
            Name = "midpoint", Category = Category.Geometry, Summary = "Midpoint of two points in 2D or 3D",
            Params = [Nums("coordinates", 4)], Stdin = StdinMode.None,
            Examples = [("calcx midpoint 0 0 4 6", "(2, 3)"), ("calcx midpoint 0 0 4 6 -o raw", "2 3")],
            Run = i =>
            {
                var (p, q) = TwoPoints(i.Args.Ds(0), i.Name);
                return new PointValue([.. p.Zip(q, (x, y) => (x + y) / 2)]);
            },
        },
        new()
        {
            Name = "slope", Category = Category.Geometry, Summary = "Slope of the line through (x1, y1) and (x2, y2)",
            Params = [Num("x1"), Num("y1"), Num("x2"), Num("y2")], Stdin = StdinMode.None,
            Examples = [("calcx slope 1 2 3 8", "3")],
            Run = i => i.Args.D(0) == i.Args.D(2)
                ? throw CalcException.Calculation("The slope of a vertical line is undefined")
                : (i.Args.D(3) - i.Args.D(1)) / (i.Args.D(2) - i.Args.D(0)),
        },
        new()
        {
            Name = "area", Aliases = ["polygonarea"], Category = Category.Geometry, ListTuple = 2, Summary = "Area of a polygon from its vertices in order (shoelace formula)",
            Params = [Nums("x y", 6)], Stdin = StdinMode.List,
            Examples = [("calcx area 0 0 4 0 4 3", "6")],
            Run = i =>
            {
                var ps = Points(i.Args.Ds(0), i.Name);
                double twice = 0;
                for (var k = 0; k < ps.Count; k++)
                {
                    var (x2, y2) = ps[(k + 1) % ps.Count];
                    twice += ps[k].X * y2 - x2 * ps[k].Y;
                }
                return Math.Abs(twice) / 2;
            },
        },
        new()
        {
            Name = "perimeter", Category = Category.Geometry, ListTuple = 2, Summary = "Perimeter of a polygon from its vertices in order",
            Params = [Nums("x y", 6)], Stdin = StdinMode.List,
            Examples = [("calcx perimeter 0 0 4 0 4 3", "12")],
            Run = i =>
            {
                var ps = Points(i.Args.Ds(0), i.Name);
                return Statistics.Sum(ps.Select((p, k) =>
                {
                    var (x2, y2) = ps[(k + 1) % ps.Count];
                    return Statistics.Hypot([x2 - p.X, y2 - p.Y]);
                }));
            },
        },
        new()
        {
            Name = "circlearea", Category = Category.Geometry, Summary = "Area of a circle: πr²",
            Params = [Num("radius")], Stdin = StdinMode.Each,
            Examples = [("calcx circlearea 2", "12.5663706143592")],
            Run = i => Math.PI * Math.Pow(NonNegative(i.Args.D(0), "radius"), 2),
        },
        new()
        {
            Name = "circumference", Category = Category.Geometry, Summary = "Circumference of a circle: 2πr",
            Params = [Num("radius")], Stdin = StdinMode.Each,
            Examples = [("calcx circumference 1", "6.28318530717959")],
            Run = i => 2 * Math.PI * NonNegative(i.Args.D(0), "radius"),
        },
        new()
        {
            Name = "hypotenuse", Category = Category.Geometry, Summary = "Hypotenuse of a right triangle from its two legs",
            Params = [Num("a"), Num("b")], Stdin = StdinMode.None,
            Examples = [("calcx hypotenuse 5 12", "13")],
            Run = i => Statistics.Hypot([i.Args.D(0), i.Args.D(1)]),
        },
        new()
        {
            Name = "interp", Aliases = ["lookup"], Category = Category.Geometry, ListTuple = 2,
            Summary = "Linear interpolation in a table: the y at x, given x1 y1 x2 y2 … (x increasing)",
            Details = "Piecewise linear between neighbouring points; outside the table it's an error unless --extrapolate. "
                + "Read the table from a file with: calcx interp 2.5 - -i table.csv --column x,y. "
                + "(The interp(x, x0, y0, x1, y1) function in expressions is the straight line through two points, so it "
                + "extends beyond them.)",
            Params = [Num("x"), Nums("x y", 4)], Flags = [new("extrapolate", "Extend the first or last segment beyond the table")], Stdin = StdinMode.None,
            Examples = [("calcx interp 2.5 1 10 2 20 3 25 4 40", "22.5")],
            Run = i =>
            {
                var x = i.Args.D(0);
                var table = i.Args.Ds(1);
                if (table.Length % 2 == 1)
                {
                    throw CalcException.Usage("interp takes x y pairs, got an odd number of values");
                }
                var xs = table.Where((_, k) => k % 2 == 0).ToArray();
                var ys = table.Where((_, k) => k % 2 == 1).ToArray();
                for (var k = 1; k < xs.Length; k++)
                {
                    if (xs[k] <= xs[k - 1])
                    {
                        throw CalcException.Usage("interp needs the table's x values strictly increasing");
                    }
                }
                if ((x < xs[0] || x > xs[^1]) && !i.Flag("extrapolate"))
                {
                    throw CalcException.Calculation($"{Format.Shortest(x)} is outside the table ({Format.Shortest(xs[0])} to {Format.Shortest(xs[^1])})", "Pass --extrapolate to extend the end segments.");
                }
                var j = Math.Clamp(Array.FindLastIndex(xs, v => v <= x), 0, xs.Length - 2);
                return ys[j] + (x - xs[j]) * (ys[j + 1] - ys[j]) / (xs[j + 1] - xs[j]);
            },
        },
        new()
        {
            Name = "convert", Category = Category.Units,
            Summary = "Convert between units: length, area, volume, mass, time, speed, flow, force, torque, pressure, energy, power, density, data, temperature…",
            Details = "Names of three or more letters ignore case (kilometer, KWH); short symbols must match exactly, because case is meaning "
                + "(Mm is megametre and mm millimetre, MB megabytes and Mb megabits). Temperatures are absolute: for a change of temperature use "
                + "dC, dF, dK or dR (a change of 10 dF is 5.56 dC). An optional 'to' or 'in' between the units is ignored. Run 'calcx units' for the list.",
            Params = [Num("value"), Txt("from"), Txt("to")], Stdin = StdinMode.Each,
            Examples =
            [
                ("calcx convert 100 km mi", "62.1371192237334"), ("calcx convert 98.6 F C", "37"), ("calcx convert 10 dF dC", "5.55555555555556"),
                ("calcx convert 1 GiB MB", "1073.741824"), ("calcx convert 5 ft to m", "1.524"), ("calcx convert 1000 cfm m3/h", "1699.01079552"),
                ("calcx convert 1 hp kW", "0.74569987158227"), ("calcx convert 1 TR kW", "3.51685284206667"),
            ],
            Run = i => Units.Convert(i.Args.D(0), i.Args.Text(1), i.Args.Text(2)),
        },
        new()
        {
            Name = "derivative", Category = Category.Calculus, Summary = "f'(x): the derivative of f at a point (numerical)",
            Details = "f is an expression in x such as \"x^3 - 2x\", or a function name such as sin. Quote it so the shell leaves it alone. "
                + "Calculus results are numerical approximations, rounded to the digits each method can be trusted to: roots 14 significant digits, "
                + "integrals 12, derivatives 10, limits to the digits the extrapolation agrees on, and the location of a maximum or minimum (--at) 8.",
            Params = [Fx, Num("x"), Num("h").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx derivative \"x^3\" 2", "12"), ("calcx derivative sin 0", "1")],
            Run = i => Calculus.Derivative(Evaluator.Compile(i.Args.Text(0), i.Ctx), i.Args.D(1), i.Args.OptD(2)),
        },
        new()
        {
            Name = "integrate", Aliases = ["integral"], Category = Category.Calculus,
            Summary = "Definite integral of f from a to b; inf and (-inf) are allowed as limits",
            Details = "Adaptive Gauss–Kronrod quadrature over 256 starting panels, with tanh-sinh for endpoint singularities. "
                + "Infinite limits are written inf and (-inf). Features much narrower than 1/1000 of the interval can still be missed: split the interval around them. "
                + "With a number of intervals, composite Simpson's rule is used instead.",
            Params = [Fx, Txt("a"), Txt("b"), Cnt("intervals").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx integrate \"x^2\" 0 3", "9"), ("calcx integrate \"sin(x)\" 0 pi", "2"), ("calcx integrate \"exp(-x^2)\" \"(-inf)\" inf", "1.77245385091")],
            Run = i => Calculus.Integrate(Evaluator.Compile(i.Args.Text(0), i.Ctx), Calculus.Limit(i.Args.Text(1), i.Ctx), Calculus.Limit(i.Args.Text(2), i.Ctx), i.Args.OptCnt(3), i.Ctx.Notes.Add),
        },
        new()
        {
            Name = "root", Aliases = ["solve"], Category = Category.Calculus, Summary = "A root of f (where f(x) = 0), from a starting guess or within a range [a, b]",
            Details = "For the nth root of a number, use nthroot: calcx nthroot 8 3.",
            Params = [Fx, Num("guess"), Num("b").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx root \"x^2 - 2\" 1", "1.414213562373"), ("calcx root \"cos(x) - x\" 0 1", "0.7390851332152")],
            Run = i => Calculus.FindRoot(Evaluator.Compile(i.Args.Text(0), i.Ctx), i.Args.D(1), i.Args.OptD(2), i.Ctx.Notes.Add),
        },
        new()
        {
            Name = "limit", Category = Category.Calculus, Summary = "Limit of f as x approaches a, from both sides (or left/right)",
            Details = "a may be inf or (-inf): the limit as x grows without bound, found as the limit of f(1/t) as t → 0 from above.",
            Params = [Fx, Txt("a"), Txt("side", "left", "right").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx limit \"sin(x)/x\" 0", "1"), ("calcx limit \"(x^2 - 4)/(x - 2)\" 2", "4"), ("calcx limit \"(1 + 1/x)^x\" inf", "2.7182818")],
            Run = i =>
            {
                var f = Evaluator.Compile(i.Args.Text(0), i.Ctx);
                var a = Calculus.Limit(i.Args.Text(1), i.Ctx);
                if (double.IsInfinity(a))
                {
                    // x → ±∞ is t = ±1/x → 0 from above (the aerospace review found no way to take it; R5-AERO).
                    if (i.Args.OptText(2) is not null)
                    {
                        throw CalcException.Usage("A limit at infinity has only one side; leave out left/right");
                    }
                    var sign = Math.Sign(a);
                    return Limit(t => f(sign / t), 0, "right", sign > 0 ? "infinity" : "-infinity");
                }
                return Limit(f, a, i.Args.OptText(2));
            },
        },
        new()
        {
            Name = "maximize", Category = Category.Calculus, Summary = "Largest value of f on [a, b]; --at prints where it occurs",
            Params = [Fx, Num("a"), Num("b")], Flags = [At, Both], Stdin = StdinMode.None,
            Examples = [("calcx maximize \"4 - (x - 1)^2\" -5 5", "4"), ("calcx maximize --at \"4 - (x - 1)^2\" -5 5", "1")],
            Run = i =>
            {
                var r = Optimize(Evaluator.Compile(i.Args.Text(0), i.Ctx), i.Args.D(1), i.Args.D(2), 1);
                return i.Flag("both") ? new PointValue([Significant(r.X, 8), r.Value]) : i.Flag("at") ? Significant(r.X, 8) : r.Value;
            },
        },
        new()
        {
            Name = "minimize", Category = Category.Calculus, Summary = "Smallest value of f on [a, b]; --at prints where it occurs",
            Params = [Fx, Num("a"), Num("b")], Flags = [At, Both], Stdin = StdinMode.None,
            Examples = [("calcx minimize \"x^2 - 4x\" 0 5", "-4"), ("calcx minimize --at \"x^2 - 4x\" 0 5", "2")],
            Run = i =>
            {
                var r = Optimize(Evaluator.Compile(i.Args.Text(0), i.Ctx), i.Args.D(1), i.Args.D(2), -1);
                return i.Flag("both") ? new PointValue([Significant(r.X, 8), r.Value]) : i.Flag("at") ? Significant(r.X, 8) : r.Value;
            },
        },
        new()
        {
            Name = "random", Aliases = ["rand"], Category = Category.Random,
            Summary = "A random number in [min, max) — default [0, 1) — or an integer in [min, max] with --int",
            Details = "Use --seed <value> for reproducible output. Without --seed, numbers come from the operating system's random source.",
            Params = [Num("min").Opt(), Num("max").Opt()], Flags = [Integer], Stdin = StdinMode.None,
            Examples = [("calcx --seed 42 random", "0.381550767778781"), ("calcx --seed 42 random --int 1 6", "2")],
            Run = i =>
            {
                var integer = i.Flag("integer");
                var (lo, hi) = Range(i.Args.OptD(0), i.Args.OptD(1), integer);
                return integer ? (Value)new System.Numerics.BigInteger(i.Ctx.Random.NextInteger(lo, hi)) : lo + i.Ctx.Random.NextDouble() * (hi - lo);
            },
        },
        new()
        {
            Name = "randomint", Aliases = ["randint", "dice"], Category = Category.Random, Summary = "A random integer in [min, max], both inclusive",
            Params = [Num("min"), Num("max")], Stdin = StdinMode.None,
            Examples = [("calcx --seed 42 randomint 1 6", "2")],
            Run = i =>
            {
                var (lo, hi) = Range(i.Args.D(0), i.Args.D(1), true);
                return new System.Numerics.BigInteger(i.Ctx.Random.NextInteger(lo, hi));
            },
        },
        new()
        {
            Name = "randomlist", Category = Category.Random, Summary = "A list of count random numbers in [min, max) (default [0, 1)); --int for integers",
            Params = [Cnt("count"), Num("min").Opt(), Num("max").Opt()], Flags = [Integer], Stdin = StdinMode.None,
            Examples = [("calcx --seed 7 randomlist 3 1 100 --int", "21, 17, 85")],
            Run = i =>
            {
                var count = i.Args.Cnt(0);
                if (count > Limits.ListLength)
                {
                    throw CalcException.Limit($"The list is limited to {Limits.Show(Limits.ListLength)} items");
                }
                var integer = i.Flag("integer");
                var (lo, hi) = Range(i.Args.OptD(1), i.Args.OptD(2), integer);
                var items = new List<Value>((int)count);
                for (long k = 0; k < count; k++)
                {
                    items.Add(integer ? new System.Numerics.BigInteger(i.Ctx.Random.NextInteger(lo, hi)) : lo + i.Ctx.Random.NextDouble() * (hi - lo));
                }
                return new ListValue(items);
            },
        },
        new()
        {
            Name = "eval", Aliases = ["calcx", "expr"], Category = Category.Expressions, Summary = "Evaluate an expression. Usually not needed: calcx \"2 + 2\" does the same",
            Details = "Arguments are joined with spaces, so calcx eval 2 + 3 works, but quote anything with *, (, ), < or > so the shell doesn't interpret it. "
                + "Run 'calcx help expressions' for the syntax.",
            Params = [new Param("expression", ParamKind.Text, Variadic: true)], Stdin = StdinMode.None,
            Examples = [("calcx eval \"2 + 3 * 4\"", "14"), ("calcx \"r = 3; pi * r^2\"", "28.2743338823081"), ("calcx \"2^10 > 1000\"", "true")],
            Run = i => Evaluator.Evaluate(string.Join(' ', i.Args.Texts(0)), i.Ctx),
        },
    ];

    /// <summary>Accepts "convert 5 km to mi" by dropping a connecting word between the unit names.</summary>
    public static IReadOnlyList<string> NormalizeConvertArgs(IReadOnlyList<string> args)
    {
        // Four words can only be value, unit, connector, unit — even "1 ft in in".
        return args.Count == 4 && args[2].ToLowerInvariant() is "to" or "in" or "as" or "into" ? [args[0], args[1], args[3]] : args;
    }
}
