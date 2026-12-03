using System.Numerics;
using CalcX.Core;

namespace CalcX.Expressions;

/// <summary>
/// Evaluates an expression exactly in integers, for results and arguments that should be exact:
/// <c>calcx 2^64</c>, <c>calcx isprime 2^89-1</c>, <c>calcx tohex 2^64</c>. Returns null when the expression isn't a
/// pure integer expression (a fraction, a constant such as pi, a non-integer function…), so the caller falls
/// back to floating point. Every intermediate result is size-checked against <see cref="Limits.IntegerDigits"/>.
/// </summary>
public static class Exact
{
    /// <summary>gcd and lcm time grows with the square of the size; this keeps them fast.</summary>
    public const int MaxGcdBits = 65_536;

    private static readonly HashSet<string> IntegerOperators = ["+", "-", "*", "/", "%", "&", "|", "<<", ">>"];

    public static BigInteger? Evaluate(string source, Context ctx)
    {
        ctx.ResetBudget();
        return Evaluate(Parser.ParseExpression(source, ctx), ctx);
    }

    private static CalcException TooLarge() =>
        CalcException.Limit($"The result has more than {Limits.Show(Limits.IntegerDigits)} digits");

    private static BigInteger Checked(BigInteger n) => Integers.Digits(n) > Limits.IntegerDigits ? throw TooLarge() : n;

    // Big-integer work in budget steps. One step is about 50 ns of evaluation (a node), and a limb-product
    // (64 × 64 bits) about 1 ns, so 50 limb-products make a step. Measured on fact(10000), a·a for a = 10^49999
    // and 7^118000 (QA round 3, R3-SEC-2); the estimates err on the expensive side.
    private static double Limbs(BigInteger n) => (double)(n.GetBitLength() / 64 + 1);

    private static long Cost(BigInteger x, BigInteger y) => 1 + (long)Math.Min(1e15, Limbs(x) * Limbs(y) / 50);

    // Division-like work (div, mod, gcd, lcm): the product of the sizes, plus passes over the larger one, which
    // dominate when the other is small (lcm(A, 3) with a 65,000-bit A cost 6× its charge; R5-SEC-8).
    private static long DivisionCost(BigInteger x, BigInteger y) => Cost(x, y) + (long)((Limbs(x) + Limbs(y)) / 5);

    private static List<BigInteger> ChargeLinear(Context ctx, List<BigInteger> args)
    {
        ctx.Charge(1 + (long)(args.Sum(Limbs) / 50));
        return args;
    }

    private static long PowCost(BigInteger x, BigInteger y)
    {
        var limbs = (double)x.GetBitLength() * (double)BigInteger.Min(y, 1L << 40) / 64 + 1; // the result's size
        return 1 + (long)Math.Min(1e15, Math.Pow(limbs, 1.6) / 5);
    }

    private static BigInteger? Apply(string op, BigInteger x, BigInteger y, Context ctx)
    {
        ctx.Charge(Cost(x, y));
        switch (op)
        {
            case "+":
                return Checked(x + y);
            case "-":
                return Checked(x - y);
            case "*":
                // Check before multiplying: the product's size is the sum of the sizes.
                return Integers.Digits(x) + Integers.Digits(y) > Limits.IntegerDigits + 1 ? throw TooLarge() : x * y;
            case "/":
                if (y.IsZero)
                {
                    throw CalcException.Calculation("Division by zero");
                }
                return (x % y).IsZero ? x / y : null;
            case "%":
                return y.IsZero ? throw CalcException.Calculation("Modulo by zero") : x % y;
            case "&":
                return x & y;
            case "|":
                return x | y;
            default: // << and >>
                if (y.Sign < 0 || y > 1_000_000)
                {
                    throw CalcException.Usage("The shift amount must be between 0 and 1,000,000");
                }
                if (op == "<<" && Integers.Digits(x) + (double)y * 0.30103 > Limits.IntegerDigits)
                {
                    throw TooLarge();
                }
                return op == "<<" ? x << (int)y : x >> (int)y;
        }
    }

    private static BigInteger Factorial(BigInteger a, Context ctx)
    {
        if (a.Sign < 0)
        {
            throw CalcException.Usage("factorial is defined for non-negative integers");
        }
        ChargeFactorial(a, ctx);
        return Integers.Factorial(a > Limits.Factorial ? long.MaxValue : (long)a);
    }

    private static readonly HashSet<string> Comparisons = ["==", "!=", "<", "<=", ">", ">="];

    public static BigInteger? Evaluate(Node node, Context ctx) => Evaluate(node, ctx, null);

    private static void ChargeFactorial(BigInteger a, Context ctx)
    {
        // n! has about n·log2(n) bits and costs about n multiplications of growing size: n²·log2(n)/128 limb-products.
        var n = (double)BigInteger.Min(BigInteger.Max(a, 1), Limits.Factorial + 1);
        ctx.Charge(1 + (long)(n * n * Math.Log2(n + 1) / 40 / 50));
    }

    private static BigInteger Charged(Context ctx, BigInteger x, BigInteger y)
    {
        ctx.Charge(PowCost(x, y));
        return Integers.Pow(x, y);
    }

    /// <summary>A condition's truth with named integer values, exactly (calcx map "x == 9007199254740992").</summary>
    public static bool? TruthWith(Node node, Context ctx, Dictionary<string, BigInteger> locals) =>
        node is BinaryNode { Op: "==" or "!=" or "<" or "<=" or ">" or ">=" or "&&" or "||" } or UnaryNode { Op: "!" } ? Truth(node, ctx, locals) : null;

    /// <summary>Exact evaluation with named integer values (calcx map: a record's exact fields).</summary>
    public static BigInteger? EvaluateWith(Node node, Context ctx, Dictionary<string, BigInteger> locals) => Evaluate(node, ctx, locals);

    /// <summary>
    /// The truth of a condition (in if()), exactly: 2^64 + 1 > 2^64 is true. Null when it isn't an exact integer
    /// condition.
    /// </summary>
    private static bool? Truth(Node node, Context ctx, Dictionary<string, BigInteger>? locals)
    {
        ctx.Step();
        switch (node)
        {
            case NameNode { Name: "true" or "false" } b when locals?.ContainsKey(b.Name) != true:
                return b.Name == "true";
            case UnaryNode { Op: "!" } not:
                return Truth(not.Argument, ctx, locals) is { } t ? !t : null;
            case BinaryNode { Op: "&&" or "||" } logic:
                {
                    // Fold a chain in a loop, left to right, short-circuiting as the evaluator does.
                    var spine = new Stack<BinaryNode>();
                    Node current = logic;
                    while (current is BinaryNode { Op: "&&" or "||" } inner)
                    {
                        spine.Push(inner);
                        current = inner.Left;
                    }
                    if (Truth(current, ctx, locals) is not { } acc)
                    {
                        return null;
                    }
                    while (spine.Count > 0)
                    {
                        var step = spine.Pop();
                        if (step.Op == "&&" ? !acc : acc)
                        {
                            continue;
                        }
                        if (Truth(step.Right, ctx, locals) is not { } right)
                        {
                            return null;
                        }
                        acc = right;
                    }
                    return acc;
                }
            case BinaryNode b when Comparisons.Contains(b.Op):
                {
                    var x = Evaluate(b.Left, ctx, locals);
                    var y = Evaluate(b.Right, ctx, locals);
                    int c;
                    if (x is { } xi && y is { } yi)
                    {
                        c = xi.CompareTo(yi);
                    }
                    else if (x is not null || y is not null)
                    {
                        // An exact integer against a double: compare exactly, as Python does (2^53 + 1 > 9.007199254740992e15).
                        var d = Evaluator.Evaluate(x is null ? b.Left : b.Right, ctx, AsDoubles(locals)).Value;
                        if (MixedCompare(x ?? y!.Value, d) is not { } m)
                        {
                            return null;
                        }
                        c = x is null ? -m : m;
                    }
                    else
                    {
                        return null;
                    }
                    return b.Op switch
                    {
                        "==" => c == 0,
                        "!=" => c != 0,
                        "<" => c < 0,
                        "<=" => c <= 0,
                        ">" => c > 0,
                        _ => c >= 0,
                    };
                }
            default:
                return Evaluate(node, ctx, locals) is { } n ? !n.IsZero : null;
        }
    }

    private static Dictionary<string, double>? AsDoubles(Dictionary<string, BigInteger>? locals) =>
        locals?.ToDictionary(kv => kv.Key, kv => (double)kv.Value, StringComparer.Ordinal);

    /// <summary>n compared with d exactly (NaN: no answer).</summary>
    private static int? MixedCompare(BigInteger n, double d)
    {
        if (double.IsNaN(d))
        {
            return null;
        }
        if (double.IsInfinity(d))
        {
            return d > 0 ? -1 : 1;
        }
        var floor = new BigInteger(Math.Floor(d));
        var c = n.CompareTo(floor);
        return c != 0 ? c : Math.Floor(d) == d ? 0 : -1;
    }

    /// <summary>floor(a / b), ceil(a / b), trunc(a / b) and idiv(a, b) with exact integers: exact.</summary>
    private static BigInteger? ExactQuotient(CallNode call, Context ctx, Dictionary<string, BigInteger>? locals)
    {
        Node? top = null, bottom = null;
        if (call.Name == "idiv" && call.Arguments.Count == 2)
        {
            (top, bottom) = (call.Arguments[0], call.Arguments[1]);
        }
        else if (call.Arguments is [BinaryNode { Op: "/" } div])
        {
            (top, bottom) = (div.Left, div.Right);
        }
        if (top is null || Evaluate(top, ctx, locals) is not { } a || Evaluate(bottom!, ctx, locals) is not { } b)
        {
            return null;
        }
        if (b.IsZero)
        {
            throw CalcException.Calculation("Division by zero");
        }
        ctx.Charge(DivisionCost(a, b)); // division costs about the product of the sizes (R5-SEC-1)
        var q = BigInteger.DivRem(a, b, out var r);
        var negative = (a.Sign < 0) != (b.Sign < 0);
        return call.Name switch
        {
            "trunc" => q,
            "ceil" => !r.IsZero && !negative ? q + 1 : q,
            _ => !r.IsZero && negative ? q - 1 : q, // floor and idiv round down
        };
    }

    /// <summary>Whether two values compare exactly (an exact integer on at least one side). Used for top-level comparisons.</summary>
    public static bool? Compare(BinaryNode comparison, Context ctx) =>
        Comparisons.Contains(comparison.Op) ? Truth(comparison, ctx, null) : null;

    private static BigInteger? Evaluate(Node node, Context ctx, Dictionary<string, BigInteger>? locals)
    {
        ctx.Step();
        switch (node)
        {
            case NumberNode n:
                return n.Exact is { } literal ? Checked(literal) : null;

            case NameNode name:
                if (locals is not null && locals.TryGetValue(name.Name, out var local))
                {
                    return local;
                }
                return ctx.Variables.TryGetValue(name.Name, out var v) ? v.Exact : null;

            case UnaryNode u when u.Op is "-" or "+" or "~":
                {
                    if (Evaluate(u.Argument, ctx, locals) is not { } a)
                    {
                        return null;
                    }
                    ctx.Charge(1 + (long)(Limbs(a) / 50));
                    return u.Op switch { "-" => -a, "+" => a, _ => -a - 1 };
                }

            case FactorialNode f:
                {
                    // 3!!! is a chain: apply in a loop, not by recursion.
                    var count = 0;
                    Node inner = f;
                    while (inner is FactorialNode next)
                    {
                        count++;
                        inner = next.Argument;
                    }
                    if (Evaluate(inner, ctx, locals) is not { } a)
                    {
                        return null;
                    }
                    for (var i = 0; i < count; i++)
                    {
                        a = Factorial(a, ctx);
                    }
                    return a;
                }

            case BinaryNode { Op: "^" } b:
                {
                    if (Evaluate(b.Left, ctx, locals) is not { } x || Evaluate(b.Right, ctx, locals) is not { } y)
                    {
                        return null;
                    }
                    if (y.Sign >= 0)
                    {
                        ctx.Charge(PowCost(x, y));
                    }
                    return y.Sign < 0 ? null : Integers.Pow(x, y);
                }

            case BinaryNode b when IntegerOperators.Contains(b.Op):
                {
                    // Fold left-associative chains in a loop (see Evaluator). Comparisons and logic aren't integer
                    // arithmetic: any of them in the chain makes the expression non-exact.
                    var spine = new Stack<BinaryNode>();
                    Node current = b;
                    while (current is BinaryNode { Op: not "^" } inner)
                    {
                        if (!IntegerOperators.Contains(inner.Op))
                        {
                            return null;
                        }
                        spine.Push(inner);
                        current = inner.Left;
                    }
                    if (Evaluate(current, ctx, locals) is not { } acc)
                    {
                        return null;
                    }
                    while (spine.Count > 0)
                    {
                        var step = spine.Pop();
                        if (Evaluate(step.Right, ctx, locals) is not { } y || Apply(step.Op, acc, y, ctx) is not { } result)
                        {
                            return null;
                        }
                        acc = result;
                    }
                    return acc;
                }

            case ApplyNode apply when ctx.Functions.TryGetValue(apply.Name, out var fn):
                return Call(apply, fn, ctx, locals);

            case ApplyNode apply when apply.Arguments.Count == 1 && Evaluate(new NameNode(apply.Name, apply.Position), ctx, locals) is { } left:
                return Evaluate(apply.Arguments[0], ctx, locals) is { } right ? Apply("*", left, right, ctx) : null;

            case CallNode { Name: "if", Arguments.Count: 3 } branch:
                {
                    // Only the chosen branch is evaluated, as in the evaluator. A condition that isn't exact
                    // (if(x > 0.5, 2^60 + 1, 0)) is decided in doubles; the branch can still be exact.
                    var condition = Truth(branch.Arguments[0], ctx, locals) ?? Evaluator.Evaluate(branch.Arguments[0], ctx, AsDoubles(locals)).Truthy;
                    return Evaluate(branch.Arguments[condition ? 1 : 2], ctx, locals);
                }

            case CallNode { Name: "floor" or "ceil" or "trunc" or "idiv" } division
                when ExactQuotient(division, ctx, locals) is { } quotient:
                return quotient;

            case CallNode call when call.Name is "floor" or "ceil" or "trunc" or "round" or "sign" or "sum" or "clamp" && call.Arguments.Count > 0:
                {
                    var args = new List<BigInteger>();
                    foreach (var a in call.Arguments)
                    {
                        if (Evaluate(a, ctx, locals) is not { } value)
                        {
                            return null;
                        }
                        args.Add(value);
                    }
                    return (call.Name, args.Count) switch
                    {
                        ("floor" or "ceil" or "trunc", 1) => args[0],
                        ("round", 1) => args[0],
                        ("round", 2) when args[1].Sign >= 0 => args[0], // an integer rounded to decimals is itself
                        ("sign", 1) => args[0].Sign,
                        ("sum", _) => Checked(ChargeLinear(ctx, args).Aggregate(BigInteger.Zero, (acc, x) => acc + x)),
                        ("clamp", 3) when args[1] <= args[2] => BigInteger.Min(BigInteger.Max(args[0], args[1]), args[2]),
                        _ => null,
                    };
                }

            case CallNode call when call.Name is "abs" or "gcd" or "lcm" or "mod" or "pow" or "xor" or "min" or "max" or "factorial" or "fact":
                {
                    var args = new List<BigInteger>();
                    foreach (var a in call.Arguments)
                    {
                        if (Evaluate(a, ctx, locals) is not { } value)
                        {
                            return null;
                        }
                        args.Add(value);
                    }
                    if (call.Name is "gcd" or "lcm" && args.Any(a => a.GetBitLength() > MaxGcdBits))
                    {
                        throw CalcException.Limit($"{call.Name} is limited to numbers below 2^{MaxGcdBits}");
                    }
                    // gcd, lcm and mod cost about the product of the sizes (lcm divides too, so twice); abs, xor,
                    // min and max about the size.
                    if (call.Name is "gcd" or "lcm" or "mod")
                    {
                        for (var k = 1; k < args.Count; k++)
                        {
                            ctx.Charge((call.Name == "lcm" ? 2 : 1) * DivisionCost(args[k - 1], args[k]));
                        }
                    }
                    else
                    {
                        ChargeLinear(ctx, args);
                    }
                    return (call.Name, args.Count) switch
                    {
                        ("abs", 1) => BigInteger.Abs(args[0]),
                        ("gcd", > 0) => args.Aggregate(Integers.Gcd),
                        ("lcm", > 0) => Checked(args.Aggregate(Integers.Lcm)),
                        ("mod", 2) when !args[1].IsZero => Integers.Mod(args[0], args[1]),
                        ("pow", 2) when args[1].Sign >= 0 => Charged(ctx, args[0], args[1]),
                        ("xor", 2) => args[0] ^ args[1],
                        ("min", > 0) => args.Min(),
                        ("max", > 0) => args.Max(),
                        ("factorial" or "fact", 1) => Factorial(args[0], ctx),
                        _ => null,
                    };
                }

            default:
                return null;
        }
    }

    /// <summary>A user function with exact integer arguments: mask(b) = (1 &lt;&lt; b) - 1 stays exact.</summary>
    private static BigInteger? Call(ApplyNode apply, (IReadOnlyList<string> Parameters, object Body) fn, Context ctx, Dictionary<string, BigInteger>? locals)
    {
        if (fn.Parameters.Count != apply.Arguments.Count || ctx.CallDepth >= 64)
        {
            return null; // the evaluator reports the error
        }
        var frame = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
        for (var i = 0; i < fn.Parameters.Count; i++)
        {
            if (Evaluate(apply.Arguments[i], ctx, locals) is not { } value)
            {
                return null;
            }
            frame[fn.Parameters[i]] = value;
        }
        ctx.CallDepth++;
        try
        {
            return Evaluate((Node)fn.Body, ctx, frame);
        }
        finally
        {
            ctx.CallDepth--;
        }
    }
}
