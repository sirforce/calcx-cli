namespace CalcX.Core;

/// <summary>Numerically careful building blocks shared by operations and expression functions.</summary>
public static class Statistics
{
    /// <summary>Kahan–Babuška (Neumaier) summation: accurate sums of long lists, e.g. 100,000 × 0.1 = 10000.</summary>
    public static double Sum(IEnumerable<double> xs)
    {
        double sum = 0, c = 0;
        foreach (var x in xs)
        {
            var t = sum + x;
            c += Math.Abs(sum) >= Math.Abs(x) ? sum - t + x : x - t + sum;
            sum = t;
        }
        // Finite values whose sum overflows: the compensation turns ∞ into NaN, which read as "undefined" (R7-PHARMA-7).
        return double.IsFinite(sum) ? sum + c : sum;
    }

    public static double Mean(IReadOnlyList<double> xs) => Sum(xs) / xs.Count;

    /// <summary>Square root of the sum of squares, scaled to avoid overflow and underflow.</summary>
    public static double Hypot(IReadOnlyList<double> xs)
    {
        var max = xs.Select(Math.Abs).DefaultIfEmpty(0).Max();
        if (max == 0 || double.IsInfinity(max))
        {
            return max;
        }
        return max * Math.Sqrt(Sum(xs.Select(x => (x / max) * (x / max))));
    }

    public static double Median(IReadOnlyList<double> xs)
    {
        var s = xs.Order().ToArray();
        var mid = s.Length / 2;
        return s.Length % 2 == 1 ? s[mid] : Between(s[mid - 1], s[mid], 0.5); // (a + b) / 2 overflows near 1e308
    }

    public static double Variance(IReadOnlyList<double> xs, bool sample)
    {
        if (sample && xs.Count < 2)
        {
            throw CalcException.Usage("The sample variance needs at least 2 values");
        }
        var (scaled, scale) = ScaledVariance(xs, sample);
        return scaled * scale * scale;
    }

    /// <summary>The standard deviation, which stays finite where the variance overflows (1e300 and −1e300).</summary>
    public static double StdDev(IReadOnlyList<double> xs, bool sample)
    {
        if (sample && xs.Count < 2)
        {
            throw CalcException.Usage("The sample standard deviation needs at least 2 values");
        }
        var (scaled, scale) = ScaledVariance(xs, sample);
        return Math.Sqrt(scaled) * scale;
    }

    /// <summary>The variance of x / s, and s: scaled by the largest magnitude so 1e308 doesn't overflow squared (R1-30).</summary>
    private static (double Variance, double Scale) ScaledVariance(IReadOnlyList<double> xs, bool sample)
    {
        var scale = xs.Max(Math.Abs);
        if (scale == 0 || !double.IsFinite(scale))
        {
            return (scale == 0 ? 0 : double.NaN, scale == 0 ? 1 : scale);
        }
        var scaled = xs.Select(x => x / scale).ToArray();
        var m = Mean(scaled);
        return (Sum(scaled.Select(x => (x - m) * (x - m))) / (xs.Count - (sample ? 1 : 0)), scale);
    }

    /// <summary>
    /// The pth percentile (0–100) of sorted data by one of Hyndman and Fan's nine definitions, numbered as in R's
    /// quantile(type =). Type 7 (the default) is Excel PERCENTILE.INC and NumPy's default; SAS's PCTLDEF 1–5 are
    /// types 4, 3, 1, 6 and 2 (SAS's default, PCTLDEF=5, is type 2).
    /// </summary>
    /// <summary>
    /// x + h(y − x), kept within [x, y]: (1 − h)x + hy could land one ulp outside the data (p90 of two equal values
    /// greater than their max).
    /// </summary>
    // x + h·(y − x), or (1 − h)·x + h·y when y − x overflows (−1e308 and 1e308: the median was 1e308; R6-PHARMA-4).
    private static double Between(double x, double y, double h) =>
        h == 0 || x == y ? x
            : Math.Clamp(double.IsFinite(y - x) ? x + h * (y - x) : (1 - h) * x + h * y, Math.Min(x, y), Math.Max(x, y));

    public static double Percentile(IReadOnlyList<double> sorted, double p, int type = 7)
    {
        if (p is < 0 or > 100 || double.IsNaN(p))
        {
            throw CalcException.Usage($"The percentile must be between 0 and 100, got {Format.Shortest(p)}");
        }
        var n = sorted.Count;
        var q = p / 100;
        double X(double i) => sorted[(int)Math.Clamp(i, 1, n) - 1]; // 1-based, clamped like R
        const double fuzz = 4 * 2.220446049250313e-16;
        if (type <= 3)
        {
            var m = type == 3 ? -0.5 : 0;
            // n·p/100, not n·(p/100): 0.14 isn't exact, so 100·0.14 fell just below 14 and P14 of 1…100 was 15, not
            // 14.5 (R8-PHARMA-3). n·p is exact for whole p, and the fuzz is relative, as SAS's is.
            var nppm = n * p / 100 + m;
            var fz = fuzz * Math.Max(1, Math.Abs(nppm));
            var j = Math.Floor(nppm + fz);
            var g = nppm - j;
            var gamma = type switch
            {
                1 => g > fz ? 1.0 : 0.0,
                2 => g > fz ? 1.0 : 0.5,
                _ => Math.Abs(g) <= fz && j % 2 == 0 ? 0.0 : 1.0,
            };
            return Between(X(j), X(j + 1), gamma);
        }
        var a = type switch { 4 => 0.0, 5 => 0.5, 6 => 0.0, 7 => 1.0, 8 => 1.0 / 3, _ => 3.0 / 8 };
        var b = type switch { 4 => 1.0, 5 => 0.5, 6 => 0.0, 7 => 1.0, 8 => 1.0 / 3, _ => 3.0 / 8 };
        var mm = a + q * (1 - a - b);
        var jj = Math.Floor(n * q + mm + fuzz);
        var h = n * q + mm - jj;
        if (Math.Abs(h) < fuzz)
        {
            h = 0;
        }
        return Between(X(jj), X(jj + 1), h);
    }

    /// <summary>R quantile type for a SAS PCTLDEF value.</summary>
    public static int TypeForPctldef(int pctldef) => pctldef switch
    {
        1 => 4,
        2 => 3,
        3 => 1,
        4 => 6,
        5 => 2,
        _ => throw CalcException.Usage($"--pctldef must be 1 to 5, got {pctldef}"),
    };

    /// <summary>Geometric mean via logarithms of the mantissa and exponent separately, so 1e200s stay accurate.</summary>
    public static double GeometricMean(IReadOnlyList<double> xs)
    {
        double logSum = 0, comp = 0;
        long exponents = 0;
        foreach (var x in xs)
        {
            var e = Math.ILogB(x);
            exponents += e;
            var term = Math.Log(Math.ScaleB(x, -e));
            var t = logSum + term;
            comp += Math.Abs(logSum) >= Math.Abs(term) ? logSum - t + term : term - t + logSum;
            logSum = t;
        }
        var meanExponent = (double)exponents / xs.Count;
        var whole = Math.Floor(meanExponent);
        return Math.ScaleB(Math.Exp((logSum + comp) / xs.Count + (meanExponent - whole) * Math.Log(2)), (int)whole);
    }

    /// <summary>Mean that can't overflow on huge values (1e308 + 1e308).</summary>
    public static double SafeMean(IReadOnlyList<double> xs)
    {
        var sum = Sum(xs);
        return double.IsFinite(sum) ? sum / xs.Count : Sum(xs.Select(x => x / xs.Count));
    }
}
