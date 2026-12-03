using System.Numerics;
using CalcX.Core;
using static CalcX.Operations.Param;

namespace CalcX.Operations;

/// <summary>Sequences and series.</summary>
internal static class Sequences
{
    private static readonly Flag Sequence = new("sequence", "List every term instead of only the last one");

    private static void CheckLength(long n)
    {
        if (n > Limits.ListLength)
        {
            throw CalcException.Limit($"The list is limited to {Limits.Show(Limits.ListLength)} terms");
        }
    }

    private static long PositiveTerm(long n) => n < 1 ? throw CalcException.Usage("n counts terms from 1, so it must be at least 1") : n;

    /// <summary>ζ(s) for real s &gt; 1 by Euler–Maclaurin summation: full double precision with ~20 terms.</summary>
    private static double Zeta(double s, long? terms)
    {
        if (!(s > 1))
        {
            throw CalcException.Calculation("This zeta implementation converges only for s > 1");
        }
        var n = terms ?? 20;
        if (n < 1)
        {
            throw CalcException.Usage("terms must be at least 1");
        }
        if (n > Limits.Iterations)
        {
            throw CalcException.Limit($"terms is limited to {Limits.Show(Limits.Iterations)}");
        }
        double sum = 0;
        for (var k = n - 1; k >= 1; k--)
        {
            sum += Math.Pow(k, -s);
        }
        if (terms is > 1000)
        {
            // Plain partial sum plus the integral tail when many terms are asked for.
            return sum + Math.Pow(n, -s) + Math.Pow(n, 1 - s) / (s - 1) - Math.Pow(n, -s) / 2;
        }
        double[] bernoulli = [1.0 / 6, -1.0 / 30, 1.0 / 42, -1.0 / 30, 5.0 / 66, -691.0 / 2730, 7.0 / 6];
        var tail = Math.Pow(n, 1 - s) / (s - 1) + Math.Pow(n, -s) / 2;
        var rising = s;
        double factorial = 2;
        for (var j = 1; j <= bernoulli.Length; j++)
        {
            tail += bernoulli[j - 1] / factorial * rising * Math.Pow(n, -s - 2 * j + 1);
            rising *= (s + 2 * j - 1) * (s + 2 * j);
            factorial *= (2 * j + 1) * (2 * j + 2);
        }
        return sum + tail;
    }

    private const double EulerGamma = 0.5772156649015329;

    private static double Harmonic(long n)
    {
        if (n <= 1_000_000)
        {
            double s = 0;
            for (var k = n; k >= 1; k--)
            {
                s += 1.0 / k; // smallest terms first, for accuracy
            }
            return s;
        }
        // Asymptotic expansion: exact to double precision for large n.
        return Math.Log(n) + EulerGamma + 1.0 / (2 * n) - 1.0 / (12.0 * n * n) + 1.0 / (120 * Math.Pow(n, 4));
    }

    private static double Taylor(string fn, double x, long terms)
    {
        if (terms < 1)
        {
            throw CalcException.Usage("Use at least 1 term");
        }
        if (terms > 10_000)
        {
            throw CalcException.Limit("terms is limited to 10,000");
        }
        double sum = 0;
        switch (fn)
        {
            case "exp":
                {
                    double term = 1;
                    for (var k = 0; k < terms; k++)
                    {
                        sum += term;
                        term *= x / (k + 1);
                    }
                    return sum;
                }
            case "sin":
            case "cos":
                {
                    var term = fn == "sin" ? x : 1;
                    var k = fn == "sin" ? 1 : 0;
                    for (var i = 0; i < terms; i++, k += 2)
                    {
                        sum += term;
                        term *= -x * x / ((k + 1) * (k + 2));
                    }
                    return sum;
                }
            default: // ln(1 + x) = x − x²/2 + x³/3 − …, converges for −1 < x ≤ 1
                {
                    if (x <= -1 || x > 1)
                    {
                        throw CalcException.Calculation("The series for ln(1 + x) converges only for −1 < x ≤ 1");
                    }
                    var power = x;
                    for (var k = 1; k <= terms; k++, power *= x)
                    {
                        sum += (k % 2 == 1 ? 1 : -1) * power / k;
                    }
                    return sum;
                }
        }
    }

    private static Value Series(string type, double a, double b, double? c)
    {
        if (type is "arithmetic" or "geometric")
        {
            if (c is not { } third)
            {
                throw CalcException.Usage($"series {type} needs three numbers");
            }
            if (type == "geometric")
            {
                if (Math.Floor(third) != third || third < 0)
                {
                    throw CalcException.Usage("The count must be a non-negative integer");
                }
                return b == 1 ? a * third : a * (Math.Pow(b, third) - 1) / (b - 1);
            }
            if (b == 0)
            {
                throw CalcException.Usage("The step cannot be zero");
            }
            if ((third - a) / b < 0)
            {
                return 0.0;
            }
            var terms = Math.Floor((third - a) / b + 1e-9) + 1;
            return terms / 2 * (2 * a + (terms - 1) * b);
        }
        if (c is not null)
        {
            throw CalcException.Usage($"series {type} takes two numbers: from and to");
        }
        if (Math.Floor(a) != a || Math.Floor(b) != b || Math.Abs(a) > 1e15 || Math.Abs(b) > 1e15)
        {
            throw CalcException.Usage("from and to must be integers (below 10^15)");
        }
        if (a > b)
        {
            return BigInteger.Zero;
        }
        // P(n) − P(n−1) = n² (or n³) for every integer n, so the sum from a to b is P(b) − P(a−1), exactly.
        BigInteger P(BigInteger n) => type == "cubes" ? BigInteger.Pow(n * (n + 1) / 2, 2) : n * (n + 1) * (2 * n + 1) / 6;
        return P(new BigInteger(b)) - P(new BigInteger(a) - 1);
    }

    public static IEnumerable<Operation> All() =>
    [
        new()
        {
            Name = "fibonacci", Aliases = ["fib"], Category = Category.Sequences,
            Summary = "The nth Fibonacci number F(n), exactly; --sequence lists F(0) … F(n)",
            Params = [Cnt("n")], Flags = [Sequence], Stdin = StdinMode.Each,
            Examples = [("calcx fibonacci 10", "55"), ("calcx fib --sequence 10", "0, 1, 1, 2, 3, 5, 8, 13, 21, 34, 55"), ("calcx fib 100", "354224848179261915075")],
            Run = i =>
            {
                var n = i.Args.Cnt(0);
                if (!i.Flag("sequence"))
                {
                    return Integers.Fibonacci(n);
                }
                CheckLength(n + 1);
                var terms = new List<BigInteger>();
                BigInteger a = 0, b = 1;
                long digits = 0;
                for (var k = 0; k <= n; k++)
                {
                    terms.Add(a);
                    digits += (long)Integers.Digits(a) + 2;
                    if (digits > Limits.OutputCharacters)
                    {
                        throw CalcException.Limit($"The output would be larger than {Limits.Show(Limits.OutputCharacters)} characters");
                    }
                    (a, b) = (b, a + b);
                }
                return ListValue.Of(terms);
            },
        },
        new()
        {
            Name = "fibonaccisum", Aliases = ["fibsum"], Category = Category.Sequences, Summary = "F(0) + F(1) + … + F(n) = F(n+2) − 1",
            Params = [Cnt("n")], Stdin = StdinMode.Each,
            Examples = [("calcx fibonaccisum 10", "143")],
            Run = i => Integers.Fibonacci(i.Args.Cnt(0) + 2) - 1,
        },
        new()
        {
            Name = "arithmetic", Category = Category.Sequences, Summary = "The nth term of an arithmetic sequence (first, first+d, …); --sequence lists n terms",
            Params = [Num("first"), Num("difference"), Cnt("n")], Flags = [Sequence], Stdin = StdinMode.None,
            Examples = [("calcx arithmetic 5 3 10", "32"), ("calcx arithmetic --sequence 5 3 5", "5, 8, 11, 14, 17")],
            Run = i =>
            {
                var n = PositiveTerm(i.Args.Cnt(2));
                double Term(long k) => i.Args.D(0) + k * i.Args.D(1);
                if (!i.Flag("sequence"))
                {
                    return Term(n - 1);
                }
                CheckLength(n);
                return ListValue.Of(Enumerable.Range(0, (int)n).Select(k => Term(k)));
            },
        },
        new()
        {
            Name = "geometric", Category = Category.Sequences, Summary = "The nth term of a geometric sequence (first, first·r, …); --sequence lists n terms",
            Params = [Num("first"), Num("ratio"), Cnt("n")], Flags = [Sequence], Stdin = StdinMode.None,
            Examples = [("calcx geometric 2 3 5", "162"), ("calcx geometric --sequence 1 -2 5", "1, -2, 4, -8, 16")],
            Run = i =>
            {
                var n = PositiveTerm(i.Args.Cnt(2));
                double Term(long k) => i.Args.D(0) * Math.Pow(i.Args.D(1), k);
                if (!i.Flag("sequence"))
                {
                    return Term(n - 1);
                }
                CheckLength(n);
                return ListValue.Of(Enumerable.Range(0, (int)n).Select(k => Term(k)));
            },
        },
        new()
        {
            Name = "sumarithmetic", Category = Category.Sequences, Summary = "Sum of the first n terms of an arithmetic sequence",
            Params = [Num("first"), Num("difference"), Cnt("n")], Stdin = StdinMode.None,
            Examples = [("calcx sumarithmetic 1 1 100", "5050")],
            Run = i => i.Args.Cnt(2) / 2.0 * (2 * i.Args.D(0) + (i.Args.Cnt(2) - 1) * i.Args.D(1)),
        },
        new()
        {
            Name = "sumgeometric", Category = Category.Sequences, Summary = "Sum of the first n terms of a geometric sequence",
            Params = [Num("first"), Num("ratio"), Cnt("n")], Stdin = StdinMode.None,
            Examples = [("calcx sumgeometric 1 2 10", "1023")],
            Run = i => i.Args.D(1) == 1
                ? i.Args.D(0) * i.Args.Cnt(2)
                : i.Args.D(0) * (Math.Pow(i.Args.D(1), i.Args.Cnt(2)) - 1) / (i.Args.D(1) - 1),
        },
        new()
        {
            Name = "triangular", Category = Category.Sequences, Summary = "The nth triangular number: 1 + 2 + … + n",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx triangular 100", "5050")],
            Run = i => i.Args.Int(0).Sign < 0
                ? throw CalcException.Usage("n must not be negative")
                : i.Args.Int(0) * (i.Args.Int(0) + 1) / 2,
        },
        new()
        {
            Name = "series", Category = Category.Sequences,
            Summary = "Sum of a series: arithmetic <start> <step> <end>, geometric <first> <ratio> <count>, squares|cubes <from> <to>",
            Params = [Txt("type", "arithmetic", "geometric", "squares", "power", "cubes"), Num("a"), Num("b"), Num("c").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx series arithmetic 1 1 100", "5050"), ("calcx series squares 1 10", "385")],
            Run = i => Series(i.Args.Text(0), i.Args.D(1), i.Args.D(2), i.Args.OptD(3)),
        },
        new()
        {
            Name = "taylor", Category = Category.Sequences, Summary = "Approximate exp, sin, cos or ln(1+x) at x with a number of Taylor-series terms",
            Params = [Txt("function", "exp", "sin", "cos", "ln"), Num("x"), Cnt("terms")], Stdin = StdinMode.None,
            Examples = [("calcx taylor exp 1 10", "2.71828152557319"), ("calcx taylor sin 0.5 3", "0.479427083333333")],
            Run = i => Taylor(i.Args.Text(0), i.Args.D(1), i.Args.Cnt(2)),
        },
        new()
        {
            Name = "harmonic", Category = Category.Sequences, Summary = "The nth harmonic number: 1 + 1/2 + … + 1/n",
            Params = [Cnt("n")], Stdin = StdinMode.Each,
            Examples = [("calcx harmonic 10", "2.92896825396825")],
            Run = i => Harmonic(i.Args.Cnt(0)),
        },
        new()
        {
            Name = "zeta", Aliases = ["riemann"], Category = Category.Sequences, Summary = "Riemann zeta function ζ(s) for real s > 1",
            Details = "Computed by Euler–Maclaurin summation to full double precision. An optional number of terms gives a plain partial sum with a tail correction.",
            Params = [Num("s"), Cnt("terms").Opt()], Stdin = StdinMode.Each,
            Examples = [("calcx zeta 2", "1.64493406684823"), ("calcx zeta 3", "1.20205690315959")],
            Run = i => Zeta(i.Args.D(0), i.Args.OptCnt(1)),
        },
    ];
}
