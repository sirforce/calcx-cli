using System.Globalization;
using System.Numerics;
using CalcX.Core;

namespace CalcX.Expressions;

/// <summary>A number or a true/false result of an expression.</summary>
public readonly record struct Scalar(double Value, bool IsBoolean = false)
{
    public static Scalar Of(bool b) => new(b ? 1 : 0, true);

    public static implicit operator Scalar(double x) => new(x);

    public bool Truthy => Value != 0;

    public Value ToValue() => IsBoolean ? Truthy : Core.Value.FromDouble(Value);
}

public sealed record FunctionDef(string Name, string Signature, string Summary, int Min, int Max, Func<double[], Context, Scalar> Fn);

/// <summary>The functions and constants of the expression language.</summary>
public static class Functions
{
    public static readonly IReadOnlyDictionary<string, double> Constants = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["pi"] = Math.PI,
        ["π"] = Math.PI,
        ["tau"] = Math.Tau,
        ["τ"] = Math.Tau,
        ["e"] = Math.E,
        ["phi"] = (1 + Math.Sqrt(5)) / 2,
        ["φ"] = (1 + Math.Sqrt(5)) / 2,
        // Physical and astrodynamic constants (SI; exact where defined, CODATA 2018 / IAU / WGS-84 otherwise).
        ["g0"] = 9.80665,
        ["c0"] = 299_792_458,
        ["grav"] = 6.67430e-11,
        ["mu_earth"] = 3.986004418e14,
        ["r_earth"] = 6_378_137,
        ["mu_sun"] = 1.32712440018e20,
        ["au"] = 149_597_870_700,
        ["N_A"] = 6.02214076e23,
        ["kB"] = 1.380649e-23,
        ["Rgas"] = 8.314462618,
        ["sigma_sb"] = 5.670374419e-8,
        ["h_planck"] = 6.62607015e-34,
        ["qe"] = 1.602176634e-19,
        ["atm0"] = 101_325,
    };

    public static readonly IReadOnlyList<(string Names, string Description)> ConstantDocs =
    [
        ("pi, π", "π = 3.14159…"),
        ("tau, τ", "2π = 6.28318…"),
        ("e", "Euler's number = 2.71828…"),
        ("phi, φ", "The golden ratio = 1.61803…"),
        ("g0", "Standard gravity = 9.80665 m/s²"),
        ("c0", "Speed of light = 299792458 m/s"),
        ("grav", "Newtonian constant of gravitation G = 6.67430e-11 m³/(kg·s²)"),
        ("mu_earth", "Earth's gravitational parameter GM = 3.986004418e14 m³/s²"),
        ("r_earth", "Earth's equatorial radius (WGS-84) = 6378137 m"),
        ("mu_sun", "The Sun's gravitational parameter GM = 1.32712440018e20 m³/s²"),
        ("au", "Astronomical unit = 149597870700 m"),
        ("N_A", "Avogadro constant = 6.02214076e23 /mol (not NA, which statistics output uses for not available)"),
        ("kB", "Boltzmann constant = 1.380649e-23 J/K"),
        ("Rgas", "Molar gas constant = 8.314462618 J/(mol·K)"),
        ("sigma_sb", "Stefan–Boltzmann constant = 5.670374419e-8 W/(m²·K⁴)"),
        ("h_planck", "Planck constant = 6.62607015e-34 J·s"),
        ("qe", "Elementary charge = 1.602176634e-19 C"),
        ("atm0", "Standard atmosphere = 101325 Pa"),
        ("ans", "The previous result (interactive mode and scripts)"),
    ];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static string Show(double x) => Format.Shortest(x);

    /// <summary>Requires a safe integer, for functions that are only defined on integers.</summary>
    public static long RequireInteger(double x, string fn, string what = "argument")
    {
        if (Math.Floor(x) != x || !double.IsFinite(x))
        {
            throw CalcException.Usage($"{fn}: the {what} must be an integer, got {Show(x)}");
        }
        if (Math.Abs(x) > 9007199254740991)
        {
            throw CalcException.Usage($"{fn}: the {what} is too large to be exact (max 2^53 − 1)");
        }
        return (long)x;
    }

    private static long NonNegative(double x, string fn, string what)
    {
        var n = RequireInteger(x, fn, what);
        if (n < 0)
        {
            throw CalcException.Usage($"{fn}: {what} must not be negative ({n})");
        }
        return n;
    }

    private static double Domain(bool ok, string message, double value) =>
        ok ? value : throw CalcException.Calculation(message);

    private static double Exact(BigInteger n, string fn)
    {
        var x = (double)n;
        return double.IsFinite(x) ? x : throw CalcException.Calculation($"{fn}: the result is too large for a mixed expression; 'calcx {fn}' prints it exactly");
    }

    public static double Bitwise(double a, double b, string fn, Func<BigInteger, BigInteger, BigInteger> op) =>
        (double)op(RequireInteger(a, fn), RequireInteger(b, fn));

    public static double FactorialOf(double n)
    {
        var k = NonNegative(n, "factorial", "n");
        if (k > 170)
        {
            throw CalcException.Calculation($"{k}! is too large for a mixed expression; 'calcx factorial {k}' prints it exactly");
        }
        return (double)Integers.Factorial(k);
    }

    /// <summary>Rounds half away from zero to decimal places, on the decimal digits (1.005 → 1.01).</summary>
    public static double RoundTo(double x, long digits) =>
        digits is < -308 or > 100 ? throw CalcException.Usage("round: digits must be between −308 and 100") : Format.RoundDecimal(x, digits);

    private static double EuclideanMod(double a, double m)
    {
        if (m == 0)
        {
            throw CalcException.Calculation("mod: the modulus cannot be zero");
        }
        var r = a % m;
        return r < 0 ? r + Math.Abs(m) : r;
    }

    private static double NthRoot(double x, double n)
    {
        if (n == 0)
        {
            throw CalcException.Calculation("nthroot: n cannot be zero");
        }
        if (x < 0)
        {
            if (Math.Floor(n) != n || Math.Abs(n) % 2 != 1)
            {
                throw CalcException.Calculation($"nthroot: an even root of a negative number ({Show(x)}) is not real");
            }
            return -Math.Pow(-x, 1 / n);
        }
        var r = Math.Pow(x, 1 / n);
        // Snap to an integer when that integer is the exact root (32^(1/5) gives 2.0000000000000004).
        var rounded = Math.Round(r);
        return rounded != 0 && Math.Abs(Math.Pow(rounded, n) - x) <= Math.Abs(x) * 1e-15 ? rounded : r;
    }

    private static double Mean(double[] a) => Statistics.Sum(a) / a.Length;

    private static double PositiveSd(double[] a, string fn) =>
        a.Length < 3 ? 1 : a[2] > 0 ? a[2] : throw CalcException.Calculation($"{fn}: the standard deviation must be positive");


    private static readonly FunctionDef[] Definitions =
    [
        // Basic
        new("abs", "abs(x)", "Absolute value", 1, 1, (a, _) => Math.Abs(a[0])),
        new("sign", "sign(x)", "−1, 0 or 1", 1, 1, (a, _) => Math.Sign(a[0])),
        new("sqrt", "sqrt(x)", "Square root", 1, 1, (a, _) => Domain(a[0] >= 0, $"sqrt is not defined for negative numbers ({Show(a[0])})", Math.Sqrt(a[0]))),
        new("cbrt", "cbrt(x)", "Cube root", 1, 1, (a, _) => Math.Cbrt(a[0])),
        new("nthroot", "nthroot(x, n)", "nth root (odd roots of negatives are allowed)", 2, 2, (a, _) => NthRoot(a[0], a[1])),
        new("pow", "pow(x, y)", "x to the power y", 2, 2, (a, _) => Math.Pow(a[0], a[1])),
        new("exp", "exp(x)", "e to the power x", 1, 1, (a, _) => Math.Exp(a[0])),
        new("expm1", "expm1(x)", "e^x − 1, accurate for small x", 1, 1, (a, _) => Special.ExpM1(a[0])),
        new("log1p", "log1p(x)", "ln(1 + x), accurate for small x", 1, 1, (a, _) => Domain(a[0] > -1, $"log1p is defined for x > −1 ({Show(a[0])})", Special.LogP1(a[0]))),
        new("ln", "ln(x)", "Natural logarithm", 1, 1, (a, _) => Domain(a[0] > 0, $"ln is defined for positive numbers only ({Show(a[0])})", Math.Log(a[0]))),
        new("log", "log(x[, base])", "Natural logarithm, or logarithm to a base", 1, 2, (a, _) =>
        {
            Domain(a[0] > 0, $"log is defined for positive numbers only ({Show(a[0])})", 0);
            if (a.Length == 1)
            {
                return Math.Log(a[0]);
            }
            Domain(a[1] > 0 && a[1] != 1, $"log: the base must be positive and not 1 ({Show(a[1])})", 0);
            return Math.Log(a[0]) / Math.Log(a[1]);
        }),
        new("log2", "log2(x)", "Base-2 logarithm", 1, 1, (a, _) => Domain(a[0] > 0, $"log2 is defined for positive numbers only ({Show(a[0])})", Math.Log2(a[0]))),
        new("log10", "log10(x)", "Base-10 logarithm", 1, 1, (a, _) => Domain(a[0] > 0, $"log10 is defined for positive numbers only ({Show(a[0])})", Math.Log10(a[0]))),
        new("hypot", "hypot(x, y, …)", "Square root of the sum of squares", 1, int.MaxValue, (a, _) => Statistics.Hypot(a)),

        // Trigonometry (radians unless --degrees)
        new("sin", "sin(x)", "Sine", 1, 1, (a, c) => c.Trig("sin", a[0])),
        new("cos", "cos(x)", "Cosine", 1, 1, (a, c) => c.Trig("cos", a[0])),
        new("tan", "tan(x)", "Tangent", 1, 1, (a, c) => c.Trig("tan", a[0])),
        new("asin", "asin(x)", "Inverse sine", 1, 1, (a, c) => Domain(a[0] is >= -1 and <= 1, $"asin is defined for −1 ≤ x ≤ 1 ({Show(a[0])})", c.FromRadians(Math.Asin(a[0])))),
        new("acos", "acos(x)", "Inverse cosine", 1, 1, (a, c) => Domain(a[0] is >= -1 and <= 1, $"acos is defined for −1 ≤ x ≤ 1 ({Show(a[0])})", c.FromRadians(Math.Acos(a[0])))),
        new("atan", "atan(x)", "Inverse tangent", 1, 1, (a, c) => c.FromRadians(Math.Atan(a[0]))),
        new("atan2", "atan2(y, x)", "Angle of the point (x, y)", 2, 2, (a, c) => c.FromRadians(Math.Atan2(a[0], a[1]))),
        new("sinh", "sinh(x)", "Hyperbolic sine", 1, 1, (a, _) => Math.Sinh(a[0])),
        new("cosh", "cosh(x)", "Hyperbolic cosine", 1, 1, (a, _) => Math.Cosh(a[0])),
        new("tanh", "tanh(x)", "Hyperbolic tangent", 1, 1, (a, _) => Math.Tanh(a[0])),
        new("asinh", "asinh(x)", "Inverse hyperbolic sine", 1, 1, (a, _) => Math.Asinh(a[0])),
        new("acosh", "acosh(x)", "Inverse hyperbolic cosine", 1, 1, (a, _) => Domain(a[0] >= 1, $"acosh is defined for x ≥ 1 ({Show(a[0])})", Math.Acosh(a[0]))),
        new("atanh", "atanh(x)", "Inverse hyperbolic tangent", 1, 1, (a, _) => Domain(a[0] is > -1 and < 1, $"atanh is defined for −1 < x < 1 ({Show(a[0])})", Math.Atanh(a[0]))),
        new("deg", "deg(x)", "Radians to degrees", 1, 1, (a, _) => a[0] * 180 / Math.PI),
        new("rad", "rad(x)", "Degrees to radians", 1, 1, (a, _) => a[0] * Math.PI / 180),

        // Rounding
        new("floor", "floor(x)", "Round down", 1, 1, (a, _) => Math.Floor(a[0])),
        new("ceil", "ceil(x)", "Round up", 1, 1, (a, _) => Math.Ceiling(a[0])),
        new("trunc", "trunc(x)", "Round toward zero", 1, 1, (a, _) => Math.Truncate(a[0])),
        new("round", "round(x[, digits])", "Round half away from zero, optionally to decimal places", 1, 2, (a, _) =>
            RoundTo(a[0], a.Length > 1 ? RequireInteger(a[1], "round", "number of digits") : 0)),
        new("interp", "interp(x, x0, y0, x1, y1)", "Linear interpolation (or extrapolation) through (x0, y0) and (x1, y1)", 5, 5, (a, _) =>
            Domain(a[1] != a[3], "interp: x0 and x1 must differ", a[2] + (a[0] - a[1]) * (a[4] - a[2]) / (a[3] - a[1]))),
        new("idiv", "idiv(a, b)", "Integer division, rounding down: floor(a / b), exact for integers (its remainder is a - idiv(a, b)·b, not mod, which is never negative)", 2, 2, (a, _) =>
            Domain(a[1] != 0, "idiv: division by zero", Math.Floor(a[0] / a[1]))),
        new("clamp", "clamp(x, lo, hi)", "Limit x to the range [lo, hi]", 3, 3, (a, _) =>
            Domain(a[1] <= a[2], $"clamp: lo ({Show(a[1])}) is greater than hi ({Show(a[2])})", Math.Min(Math.Max(a[0], a[1]), a[2]))),

        // Aggregates
        new("min", "min(a, b, …)", "Smallest argument", 1, int.MaxValue, (a, _) => a.Min()),
        new("max", "max(a, b, …)", "Largest argument", 1, int.MaxValue, (a, _) => a.Max()),
        new("sum", "sum(a, b, …)", "Sum of the arguments", 1, int.MaxValue, (a, _) => Statistics.Sum(a)),
        new("mean", "mean(a, b, …)", "Arithmetic mean (also avg)", 1, int.MaxValue, (a, _) => Mean(a)),
        new("avg", "avg(a, b, …)", "Arithmetic mean (also mean)", 1, int.MaxValue, (a, _) => Mean(a)),

        // Integers
        new("mod", "mod(a, m)", "Euclidean remainder (never negative); a % m keeps the sign of a", 2, 2, (a, _) => EuclideanMod(a[0], a[1])),
        new("gcd", "gcd(a, b, …)", "Greatest common divisor", 1, int.MaxValue, (a, _) =>
            (double)a.Select(x => (BigInteger)RequireInteger(x, "gcd")).Aggregate(Integers.Gcd)),
        new("lcm", "lcm(a, b, …)", "Least common multiple", 1, int.MaxValue, (a, _) =>
            Exact(a.Select(x => (BigInteger)RequireInteger(x, "lcm")).Aggregate(Integers.Lcm), "lcm")),
        new("factorial", "factorial(n), fact(n), n!", "Factorial (also fact)", 1, 1, (a, _) => FactorialOf(a[0])),
        new("ncr", "ncr(n, k)", "Combinations: n choose k", 2, 2, (a, c) =>
            Exact(Integers.Binomial(Fits(NonNegative(a[0], "ncr", "n"), NonNegative(a[1], "ncr", "k"), true, "ncr", c), NonNegative(a[1], "ncr", "k")), "combine")),
        new("npr", "npr(n, k)", "Permutations of k items from n", 2, 2, (a, c) =>
            Exact(Integers.Permutations(Fits(NonNegative(a[0], "npr", "n"), NonNegative(a[1], "npr", "k"), false, "npr", c), NonNegative(a[1], "npr", "k")), "permute")),
        // Special functions and distributions (lower-tail probabilities, as in R)
        new("erf", "erf(x)", "Error function", 1, 1, (a, _) => Special.Erf(a[0])),
        new("erfc", "erfc(x)", "Complementary error function 1 − erf(x), accurate in the tail", 1, 1, (a, _) => Special.Erfc(a[0])),
        new("gamma", "gamma(x)", "Gamma function Γ(x); Γ(n) = (n−1)!", 1, 1, (a, _) => Special.Gamma(a[0])),
        new("lgamma", "lgamma(x)", "ln |Γ(x)|", 1, 1, (a, _) => Special.LogGamma(a[0])),
        new("pnorm", "pnorm(x[, mean, sd])", "Normal cumulative probability P(X ≤ x)", 1, 3, (a, _) =>
            Special.NormalCdf((a[0] - (a.Length > 1 ? a[1] : 0)) / PositiveSd(a, "pnorm"))),
        new("qnorm", "qnorm(p[, mean, sd])", "Normal quantile: x with P(X ≤ x) = p (qnorm(0.975) = 1.95996…)", 1, 3, (a, _) =>
            (a.Length > 1 ? a[1] : 0) + PositiveSd(a, "qnorm") * Special.NormalQuantile(a[0])),
        new("pt", "pt(t, df)", "Student t cumulative probability", 2, 2, (a, _) => Special.StudentTCdf(a[0], a[1])),
        new("qt", "qt(p, df)", "Student t quantile (qt(0.975, 11) = 2.20099…)", 2, 2, (a, _) => Special.StudentTQuantile(a[0], a[1])),
        new("pchisq", "pchisq(x, df)", "Chi-square cumulative probability", 2, 2, (a, _) => Special.ChiSquareCdf(a[0], a[1])),
        new("qchisq", "qchisq(p, df)", "Chi-square quantile", 2, 2, (a, _) => Special.ChiSquareQuantile(a[0], a[1])),
        new("isprime", "isprime(n)", "true if n is prime", 1, 1, (a, _) => Scalar.Of(Integers.IsPrime(RequireInteger(a[0], "isprime")))),
        new("xor", "xor(a, b)", "Bitwise exclusive or (^ is power)", 2, 2, (a, _) => Bitwise(a[0], a[1], "xor", (x, y) => x ^ y)),
    ];

    private static readonly Dictionary<string, FunctionDef> ByName = BuildIndex();

    private static Dictionary<string, FunctionDef> BuildIndex()
    {
        var index = Definitions.ToDictionary(d => d.Name, StringComparer.Ordinal);
        index["fact"] = index["factorial"];
        index["comb"] = index["ncr"];
        index["perm"] = index["npr"];
        return index;
    }

    public static IReadOnlyList<FunctionDef> All => Definitions;

    /// <summary>
    /// n, after checking that ncr(n, k) or npr(n, k) fits in a double: the size is known from lgamma before
    /// computing, so ncr(332000, 166000) is refused at once instead of after seconds of big-integer work.
    /// </summary>
    private static long Fits(long n, long k, bool choose, string fn, Context ctx)
    {
        if (k <= n)
        {
            // One multiply-and-divide of a number of up to 16 limbs per factor: ncr(1020, 510) is ~2,000 steps of
            // work, not one (R5-SEC-8).
            ctx.Charge(1 + 4 * (choose ? Math.Min(k, n - k) : k));
            var log10 = (Special.LogGamma(n + 1.0) - Special.LogGamma(n - k + 1.0) - (choose ? Special.LogGamma(k + 1.0) : 0)) / Math.Log(10);
            if (log10 > 308.3)
            {
                throw CalcException.Calculation($"{fn}({n}, {k}) has about {Math.Floor(log10) + 1:N0} digits, too large for an expression (above 1.8e308)",
                    fn == "ncr" ? "For the exact value, use the operation: calcx combine <n> <k>" : "For the exact value, use the operation: calcx permute <n> <k>");
            }
        }
        return n;
    }

    public static bool IsFunction(string name) => ByName.ContainsKey(name) || name == "if";

    public static FunctionDef? Get(string name) => ByName.GetValueOrDefault(name);

    public static IEnumerable<string> Names => ByName.Keys;
}
