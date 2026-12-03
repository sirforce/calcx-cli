using System.Numerics;
using CalcX.Core;
using CalcX.Expressions;
using static CalcX.Operations.Param;

namespace CalcX.Operations;

/// <summary>Arithmetic, math functions, statistics and percentages.</summary>
internal static class Arithmetic
{
    /// <summary>The exact integers, when every argument is one.</summary>
    private static List<BigInteger>? AllExact(IReadOnlyList<Number> xs) =>
        xs.All(x => x.Exact is not null) ? [.. xs.Select(x => x.Exact!.Value)] : null;

    private static CalcException TooLarge() =>
        CalcException.Limit($"The result has more than {Limits.Show(Limits.IntegerDigits)} digits");

    private static BigInteger CheckedProduct(IEnumerable<BigInteger> ns)
    {
        BigInteger product = 1;
        foreach (var n in ns)
        {
            if (Integers.Digits(product) + Integers.Digits(n) > Limits.IntegerDigits + 1)
            {
                throw TooLarge();
            }
            product *= n;
        }
        return product;
    }

    public static IEnumerable<Operation> All() =>
    [
        new()
        {
            Name = "add", Aliases = ["sum", "plus"], Category = Category.Arithmetic, Summary = "Add numbers (exactly, when they are all integers)",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx add 5 3 10", "18"), ("seq 100 | calcx sum", "5050"), ("calcx sum 9007199254740993 1", "9007199254740994")],
            Run = i => AllExact(i.Args.Nums(0)) is { } ns ? ns.Aggregate(BigInteger.Add) : Statistics.Sum(i.Args.Ds(0)),
        },
        new()
        {
            Name = "subtract", Aliases = ["sub", "minus"], Category = Category.Arithmetic, Summary = "Subtract the rest from the first number",
            Params = [Nums("x", 2)], Stdin = StdinMode.List,
            Examples = [("calcx subtract 10 4 2", "4")],
            Run = i =>
            {
                if (AllExact(i.Args.Nums(0)) is { } ns)
                {
                    return ns.Skip(1).Aggregate(ns[0], BigInteger.Subtract);
                }
                var xs = i.Args.Ds(0);
                return xs.Skip(1).Aggregate(xs[0], (a, x) => a - x);
            },
        },
        new()
        {
            Name = "multiply", Aliases = ["mul", "product", "times"], Category = Category.Arithmetic, Summary = "Multiply numbers",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx multiply 6 7 2", "84")],
            Run = i => AllExact(i.Args.Nums(0)) is { } ns ? CheckedProduct(ns) : i.Args.Ds(0).Aggregate(1.0, (a, x) => a * x),
        },
        new()
        {
            Name = "divide", Aliases = ["div"], Category = Category.Arithmetic, Summary = "Divide the first number by each of the rest in turn",
            Params = [Nums("x", 2)], Stdin = StdinMode.List,
            Examples = [("calcx divide 20 4 2", "2.5")],
            Run = i =>
            {
                var xs = i.Args.Ds(0);
                return xs.Skip(1).Aggregate(xs[0], (a, x) => x == 0 ? throw CalcException.Calculation("Division by zero") : a / x);
            },
        },
        new()
        {
            Name = "idiv", Category = Category.Arithmetic, Summary = "Integer (floor) division: how many whole times b fits into a",
            Params = [Num("a"), Num("b")], Stdin = StdinMode.None,
            Examples = [("calcx idiv 17 5", "3"), ("calcx idiv -17 5", "-4")],
            Run = i =>
            {
                if (i.Args.D(1) == 0)
                {
                    throw CalcException.Calculation("Division by zero");
                }
                if (i.Args.Num(0).Exact is { } a && i.Args.Num(1).Exact is { } b)
                {
                    var q = BigInteger.DivRem(a, b, out var r);
                    return r.IsZero || (r.Sign > 0) == (b.Sign > 0) ? q : q - 1;
                }
                return Math.Floor(i.Args.D(0) / i.Args.D(1));
            },
        },
        new()
        {
            Name = "pow", Aliases = ["power"], Category = Category.Arithmetic, Summary = "x to the power y (exact for integers)",
            Params = [Num("x"), Num("y")], Stdin = StdinMode.None,
            Examples = [("calcx pow 2 10", "1024"), ("calcx pow 2 0.5", "1.4142135623731"), ("calcx pow 3 100", "515377520732011331036461129765621272702107522001")],
            Run = i =>
            {
                if (i.Args.Num(0).Exact is { } b && i.Args.Num(1).Exact is { Sign: >= 0 } e)
                {
                    return Integers.Pow(b, e);
                }
                var r = Math.Pow(i.Args.D(0), i.Args.D(1));
                return double.IsNaN(r) ? throw CalcException.Calculation("The result is not a real number") : r;
            },
        },
        new()
        {
            Name = "max", Category = Category.Arithmetic, Summary = "Largest number",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx max 1 5 3 9 2", "9")],
            Run = i => AllExact(i.Args.Nums(0)) is { } ns ? ns.Max() : i.Args.Ds(0).Max(),
        },
        new()
        {
            Name = "min", Category = Category.Arithmetic, Summary = "Smallest number",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx min 1 5 3 9 2", "1")],
            Run = i => AllExact(i.Args.Nums(0)) is { } ns ? ns.Min() : i.Args.Ds(0).Min(),
        },
        new()
        {
            Name = "mod", Category = Category.Arithmetic, Summary = "Euclidean remainder: always between 0 and |m|, even for negative a",
            Params = [Num("a"), Num("m")], Stdin = StdinMode.None,
            Examples = [("calcx mod 10 3", "1"), ("calcx mod -7 3", "2")],
            Run = i =>
            {
                if (i.Args.D(1) == 0)
                {
                    throw CalcException.Calculation("The modulus cannot be zero");
                }
                if (i.Args.Num(0).Exact is { } a && i.Args.Num(1).Exact is { } m)
                {
                    return Integers.Mod(a, m);
                }
                var r = i.Args.D(0) % i.Args.D(1);
                return r < 0 ? r + Math.Abs(i.Args.D(1)) : r;
            },
        },
        .. MathFunctions(),
        .. StatisticsOperations(),
        .. Percentages(),
    ];

    // ------------------------------------------------------------ math functions

    private static readonly (string Name, Param[] Params, string Example, string Output)[] MathTable =
    [
        ("sqrt", [Num("x")], "calcx sqrt 16", "4"),
        ("cbrt", [Num("x")], "calcx cbrt 27", "3"),
        ("nthroot", [Num("x"), Num("n")], "calcx nthroot 32 5", "2"),
        ("abs", [Num("x")], "calcx abs -5", "5"),
        ("sign", [Num("x")], "calcx sign -3.2", "-1"),
        ("exp", [Num("x")], "calcx exp 1", "2.71828182845905"),
        ("ln", [Num("x")], "calcx ln 10", "2.30258509299405"),
        ("log", [Num("x"), Num("base").Opt()], "calcx log 8 2", "3"),
        ("log2", [Num("x")], "calcx log2 1024", "10"),
        ("log10", [Num("x")], "calcx log10 1000", "3"),
        ("sin", [Num("angle")], "calcx --degrees sin 30", "0.5"),
        ("cos", [Num("angle")], "calcx cos pi", "-1"),
        ("tan", [Num("angle")], "calcx -d tan 45", "1"),
        ("asin", [Num("x")], "calcx -d asin 1", "90"),
        ("acos", [Num("x")], "calcx acos -1", "3.14159265358979"),
        ("atan", [Num("x")], "calcx -d atan 1", "45"),
        ("atan2", [Num("y"), Num("x")], "calcx -d atan2 1 -1", "135"),
        ("sinh", [Num("x")], "calcx sinh 1", "1.1752011936438"),
        ("cosh", [Num("x")], "calcx cosh 0", "1"),
        ("tanh", [Num("x")], "calcx tanh 1", "0.761594155955765"),
        ("asinh", [Num("x")], "calcx asinh 1", "0.881373587019543"),
        ("acosh", [Num("x")], "calcx acosh 2", "1.31695789692482"),
        ("atanh", [Num("x")], "calcx atanh 0.5", "0.549306144334055"),
        ("deg", [Num("radians")], "calcx deg pi", "180"),
        ("rad", [Num("degrees")], "calcx rad 180", "3.14159265358979"),
        ("floor", [Num("x")], "calcx floor 4.7", "4"),
        ("ceil", [Num("x")], "calcx ceil 4.2", "5"),
        ("trunc", [Num("x")], "calcx trunc -4.7", "-4"),
        ("round", [Num("x"), Cnt("digits").Opt()], "calcx round 2.675 2", "2.68"),
        ("hypot", [Nums("x")], "calcx hypot 3 4", "5"),
        ("clamp", [Num("x"), Num("lo"), Num("hi")], "calcx clamp 15 0 10", "10"),
    ];

    /// <summary>abs, sign, floor, ceil, trunc, round and clamp of exact integers, exactly; null otherwise.</summary>
    private static Value? ExactForm(string name, Invocation i)
    {
        if (name is not ("abs" or "sign" or "floor" or "ceil" or "trunc" or "round" or "clamp") || i.Args.Num(0).Exact is not { } x)
        {
            return null;
        }
        switch (name)
        {
            case "abs":
                return BigInteger.Abs(x);
            case "sign":
                return x.Sign;
            case "round" when i.Args.Has(1):
                return null; // round to digits: an integer is unchanged, but leave the formatting to the double path
            case "clamp":
                // Bounds written as doubles (1e20) count when they are whole numbers (R5-CLI-3).
                static BigInteger? Whole(Number n) => n.Exact ?? (double.IsFinite(n.Value) && Math.Floor(n.Value) == n.Value ? new BigInteger(n.Value) : null);
                if (Whole(i.Args.Num(1)) is { } lo && Whole(i.Args.Num(2)) is { } hi)
                {
                    return lo > hi ? null : BigInteger.Min(BigInteger.Max(x, lo), hi);
                }
                return null;
            default:
                return x; // floor, ceil, trunc and round of an integer
        }
    }

    private static IEnumerable<Operation> MathFunctions() => MathTable.Select(row =>
    {
        var def = Functions.Get(row.Name)!;
        var trig = row.Name is "sin" or "cos" or "tan" ? " (radians; --degrees for degrees)"
            : row.Name is "asin" or "acos" or "atan" or "atan2" ? " (in radians; --degrees for degrees)" : "";
        // One required number (round's digits are optional): it runs once per piped number, as floor does
        // (echo 2.5 | calcx round was refused; R6-PU-3).
        var single = row.Params.Count(p => !p.Optional) == 1 && row.Params is [{ Variadic: false, Kind: ParamKind.Number }, ..] && !row.Params.Any(p => p.Variadic);
        return new Operation
        {
            Name = row.Name,
            Category = Category.MathFunctions,
            Summary = def.Summary + trig,
            Params = row.Params,
            Stdin = single ? StdinMode.Each : row.Params.Any(p => p.Variadic) ? StdinMode.List : StdinMode.None,
            Examples = [(row.Example, row.Output)],
            Run = i =>
            {
                // Exact integers stay exact, as in the expression forms: abs 12345678901234567891 printed
                // 1.23456789012346e19 while abs(12345678901234567891) was exact (R5-CLI-3, R5-PU-2).
                if (ExactForm(row.Name, i) is { } exact)
                {
                    return exact;
                }
                var xs = new List<double>();
                for (var k = 0; k < row.Params.Length; k++)
                {
                    if (!i.Args.Has(k))
                    {
                        continue;
                    }
                    if (row.Params[k].Variadic)
                    {
                        xs.AddRange(i.Args.Ds(k));
                    }
                    else if (row.Params[k].Kind == ParamKind.Count)
                    {
                        xs.Add(i.Args.Cnt(k));
                    }
                    else
                    {
                        xs.Add(i.Args.D(k));
                    }
                }
                var r = def.Fn([.. xs], i.Ctx).Value;
                return double.IsNaN(r) ? throw CalcException.Calculation($"{row.Name} is undefined for these arguments") : r;
            },
        };
    });

    // ------------------------------------------------------------ statistics

    private static readonly Flag Population = new("population", "Population statistics (divide by n) instead of sample (n − 1)");
    private static readonly Flag SampleCompat = new("sample", "Sample statistics (n − 1), the default");
    private static readonly Flag TypeFlag = new("type", "Percentile definition, R's quantile type 1–9 (default 7, as Excel PERCENTILE.INC)") { Value = "1-9" };
    private static readonly Flag PctldefFlag = new("pctldef", "Percentile definition as SAS PCTLDEF 1–5 (SAS's default is 5)") { Value = "1-5" };

    private static int QuantileType(Invocation i)
    {
        var type = i.FlagValue("type");
        var pctldef = i.FlagValue("pctldef");
        if (type is not null && pctldef is not null)
        {
            throw CalcException.Usage("Give --type or --pctldef, not both");
        }
        if (type is not null)
        {
            return int.TryParse(type, out var t) && t is >= 1 and <= 9 ? t : throw CalcException.Usage($"--type must be 1 to 9, got '{type}'");
        }
        if (pctldef is not null)
        {
            return int.TryParse(pctldef, out var d) ? Statistics.TypeForPctldef(d) : throw CalcException.Usage($"--pctldef must be 1 to 5, got '{pctldef}'");
        }
        return 7;
    }

    /// <summary>
    /// A statistic as a measurement: an exact integer up to 2^53 becomes a double, so -p and --sig format it like
    /// the other statistics (mean 5.00 beside q1 3.50). Counts (n, missing) stay exact and unpadded; integers beyond
    /// 2^53 stay exact so no digit is lost.
    /// </summary>
    private static Value Measure(Value v) => v is IntegerValue { N: var n } && BigInteger.Abs(n) <= 9007199254740992 ? (double)n : v;

    private static bool UsePopulation(Invocation i) =>
        i.Flag("population") && i.Flag("sample")
            ? throw CalcException.Usage("--population and --sample contradict each other; choose one")
            : i.Flag("population");

    /// <summary>
    /// The values as doubles for a spread statistic, shifted by the first value when they're large exact integers:
    /// variance doesn't change under a shift, and 9007199254740993 and 9007199254740995 are 0 and 2 apart exactly,
    /// though as doubles they'd be 4 apart.
    /// </summary>
    /// <summary>Orders numbers by value, exactly when both are exact integers.</summary>
    private static int CompareNumbers(Number a, Number b) =>
        a.Exact is { } x && b.Exact is { } y ? x.CompareTo(y) : a.Value.CompareTo(b.Value);

    private static double[] ForSpread(IReadOnlyList<Number> nums)
    {
        if (nums.Count == 0 || !nums.Any(n => n.Exact is not null && Math.Abs(n.Value) >= Format.ExactLimit))
        {
            return [.. nums.Select(n => n.Value)];
        }
        var origin = nums[0].Exact ?? new BigInteger(nums[0].Value);
        return [.. nums.Select(n => n.Exact is { } e ? (double)(e - origin) : n.Value - (double)origin)];
    }

    /// <summary>The mean, exactly when the values are integers and it divides evenly.</summary>
    private static Value MeanOf(IReadOnlyList<Number> nums, double[] xs)
    {
        if (AllExact(nums) is { } ns)
        {
            var total = ns.Aggregate(BigInteger.Add);
            if ((total % ns.Count).IsZero)
            {
                return total / ns.Count;
            }
            // Beyond 2^53, divide the exact total: (double)(total / n) plus the remainder, not a sum of doubles.
            return (double)(total / ns.Count) + (double)(total % ns.Count) / ns.Count;
        }
        return Statistics.SafeMean(xs);
    }

    /// <summary>The median, exactly when the values are integers and the middle is an integer.</summary>
    private static Value MedianOf(IReadOnlyList<Number> nums, double[] xs)
    {
        if (AllExact(nums) is { } ns)
        {
            ns.Sort();
            var mid = ns.Count / 2;
            if (ns.Count % 2 == 1)
            {
                return ns[mid];
            }
            var two = ns[mid - 1] + ns[mid];
            if (two.IsEven)
            {
                return two / 2;
            }
        }
        return Statistics.Median(xs);
    }

    /// <summary>One or more percentiles: "90" or "50,90,99".</summary>
    private static double[] ParsePercentiles(string text, Context ctx) =>
        [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(p => Binder.ParseNumber(p, ctx).Value)];

    private const string Definitions =
        "Standard deviation and variance are sample statistics (n − 1) by default, as in SAS, R, MATLAB and Excel; --population divides by n. "
        + "Percentiles use R's type 7 by default; --type 1–9 or --pctldef 1–5 (SAS) choose another definition.";

    private static IEnumerable<Operation> StatisticsOperations() =>
    [
        new()
        {
            Name = "mean", Aliases = ["avg", "average"], Category = Category.Statistics, Summary = "Arithmetic mean",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx mean 2 4 6 8", "5")],
            Run = i =>
            {
                return Measure(MeanOf(i.Args.Nums(0), i.Args.Ds(0)));
            },
        },
        new()
        {
            Name = "median", Category = Category.Statistics, Summary = "Middle value (the mean of the two middle values for an even count)",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx median 3 1 4 1 5", "3")],
            Run = i =>
            {
                return Measure(MedianOf(i.Args.Nums(0), i.Args.Ds(0)));
            },
        },
        new()
        {
            Name = "mode", Category = Category.Statistics, Summary = "Most frequent value(s), in ascending order",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx mode 1 2 2 3", "2"), ("calcx mode 1 1 2 2 3", "1, 2")],
            Run = i =>
            {
                // Sort and count runs: grouping boxed values took gigabytes for millions of distinct values.
                var sorted = i.Args.Nums(0).ToArray();
                Array.Sort(sorted, CompareNumbers);
                var modes = new List<Number>();
                var top = 0;
                for (var start = 0; start < sorted.Length;)
                {
                    var end = start + 1;
                    while (end < sorted.Length && CompareNumbers(sorted[start], sorted[end]) == 0)
                    {
                        end++;
                    }
                    if (end - start > top)
                    {
                        (top, modes) = (end - start, []);
                    }
                    if (end - start == top)
                    {
                        modes.Add(sorted[start]);
                    }
                    start = end;
                }
                return new ListValue([.. modes.Select(n => n.Exact is { } e ? (Value)e : n.Value)]);
            },
        },
        new()
        {
            Name = "stddev", Aliases = ["sd"], Category = Category.Statistics, Summary = "Standard deviation (sample, n − 1; --population for n)",
            Details = Definitions,
            Params = [Nums("x")], Flags = [Population, SampleCompat], Stdin = StdinMode.List,
            Examples = [("calcx stddev 2 4 4 4 5 5 7 9", "2.1380899352994"), ("calcx stddev --population 2 4 4 4 5 5 7 9", "2")],
            Run = i => Statistics.StdDev(ForSpread(i.Args.Nums(0)), !UsePopulation(i)),
        },
        new()
        {
            Name = "variance", Aliases = ["var"], Category = Category.Statistics, Summary = "Variance (sample, n − 1; --population for n)",
            Details = Definitions,
            Params = [Nums("x")], Flags = [Population, SampleCompat], Stdin = StdinMode.List,
            Examples = [("calcx variance 2 4 4 4 5 5 7 9", "4.57142857142857"), ("calcx variance --population 2 4 4 4 5 5 7 9", "4")],
            Run = i => Statistics.Variance(ForSpread(i.Args.Nums(0)), !UsePopulation(i)),
        },
        new()
        {
            Name = "range", Category = Category.Statistics, Summary = "Largest minus smallest",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx range 1 5 3", "4")],
            Run = i => AllExact(i.Args.Nums(0)) is { } ns ? ns.Max() - ns.Min() : i.Args.Ds(0).Max() - i.Args.Ds(0).Min(),
        },
        new()
        {
            Name = "count", Category = Category.Statistics, Summary = "How many numbers there are (handy with piped input)",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("seq 5 12 | calcx count", "8")],
            Run = i => (BigInteger)i.Args.Nums(0).Count,
        },
        new()
        {
            Name = "geomean", Category = Category.Statistics, Summary = "Geometric mean of positive numbers (average growth rate)",
            Params = [Nums("x")], Stdin = StdinMode.List,
            Examples = [("calcx geomean 1.1 1.2 0.9", "1.05910450059782")],
            Run = i =>
            {
                var xs = i.Args.Ds(0);
                return xs.Any(x => x <= 0)
                    ? throw CalcException.Calculation("The geometric mean needs positive numbers")
                    : Statistics.GeometricMean(xs);
            },
        },
        new()
        {
            Name = "percentile", Aliases = ["quantile"], Category = Category.Statistics,
            Summary = "The pth percentile (0–100); several with p1,p2,…; --type/--pctldef choose the definition",
            Details = "Give several percentiles separated by commas (50,90,99) to get them all at once, in that order. "
                + "R's type 7 is the default (Excel PERCENTILE.INC, NumPy); --type 1–9 chooses R's other definitions and "
                + "--pctldef 1–5 SAS's (types 4, 3, 1, 6 and 2; SAS's default PCTLDEF=5 is type 2).",
            Params = [Txt("p"), Nums("x")], Flags = [TypeFlag, PctldefFlag], Stdin = StdinMode.List,
            Examples =
            [
                ("calcx percentile 90 1 2 3 4 5 6 7 8 9 10", "9.1"),
                ("calcx percentile --pctldef 5 90 1 2 3 4 5 6 7 8 9 10", "9.5"),
                ("seq 100 | calcx percentile 50,90,99 -", "50.5, 90.1, 99.01"),
            ],
            Run = i =>
            {
                var sorted = i.Args.Ds(1).Order().ToArray();
                var type = QuantileType(i);
                var ps = ParsePercentiles(i.Args.Text(0), i.Ctx);
                if (ps.Length == 0)
                {
                    throw CalcException.Usage("Give at least one percentile, e.g. 90 or 50,90,99");
                }
                return ps.Length == 1 ? Statistics.Percentile(sorted, ps[0], type) : ListValue.Of(ps.Select(p => Statistics.Percentile(sorted, p, type)));
            },
        },
        new()
        {
            Name = "stats", Aliases = ["summary", "describe"], Category = Category.Statistics,
            Summary = "Summary statistics: n, missing, mean, sd, se, cv, quartiles, p90/p95/p99, min/max, geometric mean and CV",
            Details = "sd is the sample standard deviation (n − 1), or with --population the population one (n); sd_definition says which. "
                + "se is the standard error of the mean (always from the sample SD, as SAS STDERR); cv and gcv follow sd's definition. "
                + "cv is the coefficient of variation (%), gmean and gcv the geometric mean and geometric CV (%): NA when a value isn't positive. "
                + "missing counts empty cells, nulls and NA / . / N/A in input files; invalid counts the values skipped with --skip-invalid. "
                + "The fields are always the same, so scripts can rely on them. "
                + "Percentiles use --type or --pctldef if given (R type 7 by default).",
            Params = [Nums("x")], Flags = [Population, SampleCompat, TypeFlag, PctldefFlag], Stdin = StdinMode.List,
            Examples =
            [
                ("calcx stats 1 2 3 4", "n              4\nmissing        0\ninvalid        0\nsum            10\nmean           2.5\nsd             1.29099444873581\nsd_definition  sample\nse             0.645497224367903\ncv             51.6397779494322\nmin            1\nq1             1.75\nmedian         2.5\nq3             3.25\np90            3.7\np95            3.85\np99            3.97\nmax            4\ngmean          2.21336383940064\ngcv            65.980380885606"),
            ],
            Run = i =>
            {
                var nums = i.Args.Nums(0);
                var xs = i.Args.Ds(0);
                var sorted = xs.Order().ToArray();
                var exact = AllExact(nums);
                var type = QuantileType(i);
                var population = UsePopulation(i);
                var n = xs.Length;
                var meanValue = MeanOf(nums, xs);
                var mean = Format.ToDouble(meanValue) ?? double.NaN;
                var spread = ForSpread(nums);
                Value sd = population || n > 1 ? Statistics.StdDev(spread, !population) : NoneValue.Instance;
                // The standard error of the mean uses the sample SD whatever --population says (SAS STDERR, VARDEF=DF).
                Value se = n > 1 ? Statistics.StdDev(spread, true) / Math.Sqrt(n) : NoneValue.Instance;
                // cv and gcv follow the chosen SD definition.
                Value cv = sd is NumberValue s2 && mean != 0 ? s2.X / Math.Abs(mean) * 100 : NoneValue.Instance;
                var positive = xs.All(x => x > 0);
                Value gmean = positive ? Statistics.GeometricMean(xs) : NoneValue.Instance;
                Value gcv = positive && (population || n > 1) ? Math.Sqrt(Special.ExpM1(Statistics.Variance([.. xs.Select(x => Math.Log(x))], !population))) * 100 : NoneValue.Instance;
                var sum = Statistics.Sum(xs);
                var fields = new List<KeyValuePair<string, Value>>
                {
                    new("n", (BigInteger)n),
                    new("missing", (BigInteger)i.Missing),
                };
                // The same fields every time, so scripts can rely on them: sd is labelled by sd_definition, not
                // renamed, and invalid is 0 unless --skip-invalid skipped something.
                fields.Add(new("invalid", (BigInteger)i.Invalid));
                fields.AddRange(
                [
                    new("sum", Measure(exact is not null ? exact.Aggregate(BigInteger.Add) : double.IsFinite(sum) ? sum : NoneValue.Instance)),
                    new("mean", Measure(meanValue)),
                    new("sd", sd),
                    new("sd_definition", population ? "population" : "sample"),
                    new("se", se),
                    new("cv", cv),
                    new("min", Measure(exact is null ? sorted[0] : exact.Min())),
                    new("q1", Statistics.Percentile(sorted, 25, type)),
                    new("median", Measure(MedianOf(nums, xs))),
                    new("q3", Statistics.Percentile(sorted, 75, type)),
                    new("p90", Statistics.Percentile(sorted, 90, type)),
                    new("p95", Statistics.Percentile(sorted, 95, type)),
                    new("p99", Statistics.Percentile(sorted, 99, type)),
                    new("max", Measure(exact is null ? sorted[^1] : exact.Max())),
                    new("gmean", gmean),
                    new("gcv", gcv),
                ]);
                // A field beyond the double range (the variance of 1 2 3 4 1e300) is NA with a note; the others
                // are still worth having (the whole summary failed as "overflow"; R5-AERO-9).
                var overflowed = new List<string>();
                for (var k = 0; k < fields.Count; k++)
                {
                    if (fields[k].Value is NumberValue { X: var v } && !double.IsFinite(v))
                    {
                        overflowed.Add(fields[k].Key);
                        fields[k] = new(fields[k].Key, NoneValue.Instance);
                    }
                }
                if (overflowed.Count > 0)
                {
                    i.Ctx.Notes.Add($"{string.Join(", ", overflowed)} {(overflowed.Count == 1 ? "is" : "are")} too large for a double (overflow), so NA");
                }
                return new RecordValue(fields);
            },
        },
        new()
        {
            Name = "auc", Aliases = ["trapz", "trapezoid"], Category = Category.Statistics, ListTuple = 2,
            Summary = "Area under a curve from x y pairs, by the trapezoidal rule (--logdown: linear up, log down, as in PK)",
            Details = "Give x1 y1 x2 y2 … in order of x, or read two columns: calcx auc -i pk.csv --column time,conc. "
                + "--logdown uses the logarithmic trapezoid where y decreases (both values positive), the usual rule for concentrations.",
            Params = [Nums("x y", 4)], Flags = [new("logdown", "Logarithmic trapezoid on decreasing segments (linear-up/log-down)")], Stdin = StdinMode.List,
            Examples = [("calcx auc 0 0 0.5 12.3 1 25.7 2 41.2 4 33.8 8 18.1 12 9.4", "279.825"), ("calcx auc --logdown 0 0 1 10 2 5 4 2.5", "19.4269504088896")],
            Run = i =>
            {
                var v = i.Args.Ds(0);
                if (v.Length % 2 == 1)
                {
                    throw CalcException.Usage("auc takes x y pairs, got an odd number of values");
                }
                double area = 0;
                if (i.Flag("logdown") && Enumerable.Range(0, v.Length / 2).Any(k => v[2 * k + 1] < 0))
                {
                    throw CalcException.Calculation("auc --logdown: a concentration is negative, which is a data error", "Check the data; BLQ values are usually 0 or missing, not negative.");
                }
                for (var k = 2; k < v.Length; k += 2)
                {
                    double x0 = v[k - 2], y0 = v[k - 1], x1 = v[k], y1 = v[k + 1];
                    if (x1 <= x0)
                    {
                        // A repeated time is a data error (a duplicate sample), not a step of width 0.
                        throw CalcException.Usage(x1 == x0
                            ? $"auc needs x strictly increasing: {Format.Shortest(x1)} appears twice"
                            : $"auc needs x in increasing order ({Format.Shortest(x1)} comes after {Format.Shortest(x0)})");
                    }
                    var dx = x1 - x0;
                    area += i.Flag("logdown") && y1 < y0 && y1 > 0 && y0 > 0
                        ? (y0 - y1) * dx / Math.Log(y0 / y1)
                        : (y0 + y1) / 2 * dx;
                }
                return area;
            },
        },
    ];

    // ------------------------------------------------------------ percentages

    private static double NonZero(double x, string message) => x == 0 ? throw CalcException.Calculation(message) : x;

    private static IEnumerable<Operation> Percentages() =>
    [
        new()
        {
            Name = "whatpercent", Category = Category.Percentages, Summary = "What percent part is of total: whatpercent 25 200 = 12.5",
            Params = [Num("part"), Num("total")], Stdin = StdinMode.None,
            Examples = [("calcx whatpercent 25 200", "12.5")],
            Run = i => i.Args.D(0) / NonZero(i.Args.D(1), "The total cannot be zero") * 100,
        },
        new()
        {
            Name = "percentof", Category = Category.Percentages, Summary = "p percent of x: percentof 15 80 = 12",
            Params = [Num("p"), Num("x")], Stdin = StdinMode.None,
            Examples = [("calcx percentof 15 80", "12")],
            Run = i => i.Args.D(0) / 100 * i.Args.D(1),
        },
        new()
        {
            Name = "percentchange", Aliases = ["percentincrease", "pctchange"], Category = Category.Percentages,
            Summary = "Percent change from old to new (negative for a decrease)",
            Params = [Num("old"), Num("new")], Stdin = StdinMode.None,
            Examples = [("calcx percentchange 80 100", "25"), ("calcx percentchange 100 80", "-20")],
            Run = i => (i.Args.D(1) - i.Args.D(0)) / Math.Abs(NonZero(i.Args.D(0), "The old value cannot be zero")) * 100,
        },
        new()
        {
            Name = "addpercent", Category = Category.Percentages, Summary = "x increased by p percent (add tax, markup…)",
            Params = [Num("x"), Num("p")], Stdin = StdinMode.None,
            Examples = [("calcx addpercent 100 8.25", "108.25")],
            Run = i => i.Args.D(0) * (1 + i.Args.D(1) / 100),
        },
        new()
        {
            Name = "subtractpercent", Aliases = ["discount"], Category = Category.Percentages, Summary = "x decreased by p percent (discounts…)",
            Params = [Num("x"), Num("p")], Stdin = StdinMode.None,
            Examples = [("calcx subtractpercent 80 25", "60")],
            Run = i => i.Args.D(0) * (1 - i.Args.D(1) / 100),
        },
        new()
        {
            Name = "reversepercent", Category = Category.Percentages, Summary = "The value before p percent was added (remove tax)",
            Params = [Num("total"), Num("p")], Stdin = StdinMode.None,
            Examples = [("calcx reversepercent 108.25 8.25", "100")],
            Run = i => i.Args.D(0) / NonZero(1 + i.Args.D(1) / 100, "p cannot be −100"),
        },
    ];
}
