using System.Numerics;
using CalcX.Core;

namespace CalcX.Expressions;

/// <summary>Evaluates parsed expressions in double precision; see <see cref="Exact"/> for exact integers.</summary>
public static class Evaluator
{
    /// <summary>Names that can't be assigned, so `pi = 3` or `sin = 1` can't silently change later results.</summary>
    public static void CheckAssignable(string name)
    {
        // Constants can be shadowed (e = 0.00015 for roughness, phi = 0.9 for a resistance factor): engineers
        // use these letters as variables. Built-in function names can't.
        if (Functions.IsFunction(name) || name == "if")
        {
            throw CalcException.Usage($"'{name}' is a function name and can't be assigned");
        }
        if (name is "true" or "false")
        {
            throw CalcException.Usage($"'{name}' is reserved");
        }
    }

    /// <summary>
    /// When non-zero, every arithmetic result and built-in function value is moved one unit in the last place up or
    /// down, or left alone, at random (from this seed, so repeatably). The calculus operations evaluate f a few times
    /// this way to measure its rounding noise from the size of its terms (stochastic arithmetic, as in CESTAC):
    /// exp(x) − 1 − x at 1e-12 is a staircase 2.2e-16 high, flat between steps far wider than any probe of x, and
    /// its slope was read as −1 (R8-AERO-5).
    /// </summary>
    [ThreadStatic]
    internal static ulong Jitter;

    private static double Jiggle(double v)
    {
        var s = Jitter;
        s ^= s << 13;
        s ^= s >> 7;
        s ^= s << 17;
        Jitter = s == 0 ? 1 : s;
        return (s % 3) switch
        {
            0 => Math.BitDecrement(v),
            1 => Math.BitIncrement(v),
            _ => v,
        };
    }

    public static Scalar Evaluate(Node node, Context ctx, IReadOnlyDictionary<string, double>? locals = null)
    {
        ctx.Step();
        switch (node)
        {
            case NumberNode n:
                return n.Value;

            case NameNode name:
                if (locals is not null && locals.TryGetValue(name.Name, out var local))
                {
                    return local;
                }
                if (ctx.Variables.TryGetValue(name.Name, out var variable))
                {
                    return variable.Value;
                }
                if (Functions.Constants.TryGetValue(name.Name, out var constant))
                {
                    return constant;
                }
                if (name.Name is "true" or "false")
                {
                    return Scalar.Of(name.Name == "true");
                }
                if (Functions.IsFunction(name.Name))
                {
                    throw CalcException.Usage($"'{name.Name}' is a function: call it with parentheses, e.g. {name.Name}(2)");
                }
                throw CalcException.Usage($"Unknown name '{name.Name}' at position {name.Position}", IsUnitName(name.Name)
                    ? $"'{name.Name}' is a unit; expressions don't carry units. To convert: calcx convert <value> {name.Name} <unit>"
                    : "See 'calcx help expressions' for functions and constants.");

            case UnaryNode u:
                {
                    var v = Evaluate(u.Argument, ctx, locals);
                    return u.Op switch
                    {
                        "-" => -v.Value,
                        "+" => v.Value,
                        "!" => Scalar.Of(!v.Truthy),
                        _ => (double)~(BigInteger)Functions.RequireInteger(v.Value, "~"),
                    };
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
                    var value = Evaluate(inner, ctx, locals).Value;
                    for (var i = 0; i < count; i++)
                    {
                        value = Functions.FactorialOf(value);
                    }
                    return value;
                }

            case BinaryNode b:
                return Binary(b, ctx, locals);

            case CallNode { Name: "if" } branch:
                {
                    if (branch.Arguments.Count != 3)
                    {
                        throw CalcException.Usage($"if() takes 3 arguments, got {branch.Arguments.Count}", "Usage: if(condition, then, else)");
                    }
                    // Only the chosen branch is evaluated, so if(x > 0, ln(x), 0) is safe.
                    return Evaluate(branch.Arguments[Evaluate(branch.Arguments[0], ctx, locals).Truthy ? 1 : 2], ctx, locals);
                }

            case ApplyNode apply:
                return Apply(apply, ctx, locals);

            case CallNode call:
                {
                    var def = Functions.Get(call.Name) ?? throw CalcException.Usage($"Unknown function '{call.Name}'");
                    var n = call.Arguments.Count;
                    if (n < def.Min || n > def.Max)
                    {
                        var expected = def.Min == def.Max ? $"{def.Min}" : def.Max == int.MaxValue ? $"at least {def.Min}" : $"{def.Min} to {def.Max}";
                        var plural = def.Min == 1 && def.Max == 1 ? "" : "s";
                        throw CalcException.Usage($"{call.Name}() takes {expected} argument{plural}, got {n}", $"Usage: {def.Signature}");
                    }
                    var args = call.Arguments.Select(a => Evaluate(a, ctx, locals).Value).ToArray();
                    // ln(10^400): the argument is an exact integer too large for a double; use its exact logarithm.
                    if (args.Length >= 1 && double.IsPositiveInfinity(args[0]) && call.Name is "ln" or "log" or "log2" or "log10" or "sqrt" or "cbrt"
                        && Exact.Evaluate(call.Arguments[0], ctx) is { Sign: > 0 } huge)
                    {
                        var ln = System.Numerics.BigInteger.Log(huge);
                        return call.Name switch
                        {
                            "ln" => ln,
                            "log" when args.Length == 2 => ln / Math.Log(args[1]),
                            "log" => ln,
                            "log2" => ln / Math.Log(2),
                            "log10" => ln / Math.Log(10),
                            "sqrt" => Math.Exp(ln / 2),
                            _ => Math.Exp(ln / 3),
                        };
                    }
                    Scalar r;
                    if (TimeCharged.Contains(call.Name))
                    {
                        // Iterative special functions can take far longer than a step (qchisq at p = 1e-300 and a tiny
                        // df takes 88 µs): charged by their running time, at the rate evaluation runs (R7-SEC-1).
                        var started = System.Diagnostics.Stopwatch.GetTimestamp();
                        r = def.Fn(args, ctx);
                        ctx.Charge((long)(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMicroseconds * 35));
                    }
                    else
                    {
                        r = def.Fn(args, ctx);
                    }
                    if (double.IsNaN(r.Value))
                    {
                        throw CalcException.Calculation($"{call.Name}() is undefined for these arguments");
                    }
                    return Jitter != 0 && !r.IsBoolean ? Jiggle(r.Value) : r;
                }

            default:
                throw new InvalidOperationException($"Unknown node {node.GetType().Name}");
        }
    }

    /// <summary>
    /// Left-associative chains (1+2+…+5000, a || b || …) are folded in a loop rather than recursively, so a
    /// long chain — e.g. from <c>seq 5000 | paste -sd+ -</c> — can't overflow the stack.
    /// </summary>
    private static Scalar Binary(BinaryNode b, Context ctx, IReadOnlyDictionary<string, double>? locals)
    {
        if (b.Op == "^")
        {
            var power = Apply(b.Op, Evaluate(b.Left, ctx, locals).Value, Evaluate(b.Right, ctx, locals).Value);
            return Jitter != 0 ? Jiggle(power.Value) : power;
        }
        var spine = new Stack<BinaryNode>();
        Node node = b;
        while (node is BinaryNode { Op: not "^" } inner)
        {
            spine.Push(inner);
            node = inner.Left;
        }
        var acc = Evaluate(node, ctx, locals);
        while (spine.Count > 0)
        {
            var step = spine.Pop();
            // && and || short-circuit, so "x != 0 && 1/x > 2" is safe.
            acc = step.Op switch
            {
                "&&" => Scalar.Of(acc.Truthy && Evaluate(step.Right, ctx, locals).Truthy),
                "||" => Scalar.Of(acc.Truthy || Evaluate(step.Right, ctx, locals).Truthy),
                _ => Apply(step.Op, acc.Value, Evaluate(step.Right, ctx, locals).Value),
            };
            if (Jitter != 0 && step.Op is "+" or "-" or "*" or "/")
            {
                acc = Jiggle(acc.Value);
            }
            // Beyond 2^53 neighbouring integers share a double: compare them exactly (2^64 + 1 > 2^64).
            if (acc.IsBoolean && locals is null && step.Op is "==" or "!=" or "<" or "<=" or ">" or ">="
                && Exact.Compare(step, ctx) is { } exact)
            {
                acc = Scalar.Of(exact);
            }
        }
        return acc;
    }

    /// <summary>A user-defined function call, or a variable times a parenthesis (x(2) = 2x).</summary>
    private static Scalar Apply(ApplyNode apply, Context ctx, IReadOnlyDictionary<string, double>? locals)
    {
        if (ctx.Functions.TryGetValue(apply.Name, out var fn))
        {
            if (fn.Parameters.Count != apply.Arguments.Count)
            {
                throw CalcException.Usage($"{apply.Name}() takes {fn.Parameters.Count} argument{(fn.Parameters.Count == 1 ? "" : "s")}, got {apply.Arguments.Count}");
            }
            if (ctx.CallDepth >= 64)
            {
                throw CalcException.Limit($"{apply.Name}() calls itself more than 64 levels deep");
            }
            var frame = new Dictionary<string, double>(StringComparer.Ordinal);
            for (var i = 0; i < fn.Parameters.Count; i++)
            {
                frame[fn.Parameters[i]] = Evaluate(apply.Arguments[i], ctx, locals).Value;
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
        var known = (locals?.ContainsKey(apply.Name) ?? false) || ctx.Variables.ContainsKey(apply.Name) || Functions.Constants.ContainsKey(apply.Name);
        if (known && apply.Arguments.Count == 1)
        {
            return Evaluate(new NameNode(apply.Name, apply.Position), ctx, locals).Value * Evaluate(apply.Arguments[0], ctx, locals).Value;
        }
        var hint = apply.Name == "root"
            ? "For the nth root, use nthroot(x, n)."
            : $"Define it first, e.g. {apply.Name}(x) = x^2, or see 'calcx help expressions' for built-in functions.";
        throw CalcException.Usage($"Unknown function '{apply.Name}' at position {apply.Position}", hint);
    }

    // Computed results below 5e-324 become 0, as in IEEE arithmetic (tails of exp(-x²) must be allowed to
    // vanish); only a literal written too small to represent is an error (see Lexer).
    private static Scalar Apply(string op, double x, double y)
    {
        switch (op)
        {
            case "+": return x + y;
            case "-": return x - y;
            case "*": return x * y;
            case "/":
                return y == 0 ? throw CalcException.Calculation("Division by zero") : x / y;
            case "%":
                return y == 0 ? throw CalcException.Calculation("Modulo by zero") : x % y;
            case "^":
                if (x == 0 && y < 0)
                {
                    throw CalcException.Calculation("Zero raised to a negative power (division by zero)");
                }
                var p = Math.Pow(x, y);
                var shown = x < 0 ? $"({Format.Shortest(x)})" : Format.Shortest(x);
                return double.IsNaN(p) ? throw CalcException.Calculation($"{shown}^{Format.Shortest(y)} is not a real number") : p;
            case "<": return Scalar.Of(x < y);
            case "<=": return Scalar.Of(x <= y);
            case ">": return Scalar.Of(x > y);
            case ">=": return Scalar.Of(x >= y);
            case "==": return Scalar.Of(x == y);
            case "!=": return Scalar.Of(x != y);
            case "&": return Functions.Bitwise(x, y, "&", (m, n) => m & n);
            case "|": return Functions.Bitwise(x, y, "|", (m, n) => m | n);
            case "<<":
            case ">>":
                var shift = Functions.RequireInteger(y, op, "shift amount");
                if (shift is < 0 or > 1023)
                {
                    throw CalcException.Usage($"{op}: the shift amount must be between 0 and 1023");
                }
                return Functions.Bitwise(x, y, op, (m, _) => op == "<<" ? m << (int)shift : m >> (int)shift);
            default:
                throw new InvalidOperationException($"Unknown operator {op}");
        }
    }

    /// <summary>
    /// Runs a program and returns the last value. A program that is a single integer-only expression
    /// ("2^64", "30!", "0xff &lt;&lt; 70") is computed exactly. Assignments store exact integers exactly.
    /// </summary>
    private static readonly HashSet<string> TimeCharged = new(StringComparer.Ordinal)
    {
        "pt", "qt", "pchisq", "qchisq", "pnorm", "qnorm", "erf", "erfc", "gamma", "lgamma", "isprime",
    };

    /// <summary>
    /// Runs statements in order and returns the last one's value. Each earlier expression statement's value goes to
    /// <paramref name="earlier"/>: "sqrt(4); sqrt(9)" printed only 3, silently dropping the 2 (R5-CLI-1).
    /// </summary>
    public static Value Run(IReadOnlyList<Statement> statements, Context ctx, Action<Value>? earlier = null)
    {
        ctx.ResetBudget();
        if (statements is [ExpressionStatement { Expression: var only }] && Exact.Evaluate(only, ctx) is { } exact)
        {
            return exact;
        }
        Value last = 0.0;
        for (var index = 0; index < statements.Count; index++)
        {
            var s = statements[index];
            if (index > 0 && statements[index - 1] is ExpressionStatement)
            {
                earlier?.Invoke(last);
            }
            if (s is FunctionStatement f)
            {
                if (Functions.IsFunction(f.Name))
                {
                    throw CalcException.Usage($"'{f.Name}' is a built-in function; choose another name for yours", "See 'calcx help expressions' for the built-in functions.");
                }
                CheckAssignable(f.Name);
                if (ctx.Variables.ContainsKey(f.Name) && f.Name != "ans")
                {
                    throw CalcException.Usage($"'{f.Name}' is a variable; choose another name for the function");
                }
                if (Functions.Constants.ContainsKey(f.Name))
                {
                    throw CalcException.Usage($"'{f.Name}' is a constant; choose another name for a function");
                }
                ctx.Functions[f.Name] = (f.Parameters, f.Body);
                last = $"{f.Name}({string.Join(", ", f.Parameters)})";
            }
            else if (s is AssignStatement a)
            {
                CheckAssignable(a.Name);
                if (ctx.Functions.ContainsKey(a.Name))
                {
                    // h(t) = … and h = 10 would make h(3) mean a call in one place and a product in another.
                    throw CalcException.Usage($"'{a.Name}' is a function you defined; choose another name for the variable");
                }
                Number value;
                if (Exact.Evaluate(a.Expression, ctx) is { } n)
                {
                    value = Number.Of(n);
                    last = n;
                }
                else
                {
                    var x = Evaluate(a.Expression, ctx).Value;
                    if (!double.IsFinite(x))
                    {
                        throw CalcException.Calculation($"The value assigned to {a.Name} is not a finite number");
                    }
                    value = x;
                    last = x;
                }
                ctx.Variables[a.Name] = value;
            }
            else
            {
                var expression = ((ExpressionStatement)s).Expression;
                last = Exact.Evaluate(expression, ctx) is { } n ? n : Evaluate(expression, ctx).ToValue();
            }
        }
        return last;
    }

    private static bool IsUnitName(string name)
    {
        try
        {
            Units.Find(name);
            return true;
        }
        catch (CalcException)
        {
            return false;
        }
    }

    /// <summary>Evaluates expression text such as "r = 3; pi * r^2".</summary>
    public static Value Evaluate(string source, Context ctx) => Run(Parser.ParseProgram(source, ctx), ctx);

    /// <summary>Evaluates text that must produce a number (an operation's argument, for example).</summary>
    public static double EvaluateNumber(string source, Context ctx)
    {
        ctx.ResetBudget();
        return Evaluate(Parser.ParseExpression(source, ctx), ctx).Value;
    }

    /// <summary>
    /// Compiles f(x) for the calculus operations. Accepts "x^2 - 4", "f(x) = x^2", or a bare function name such
    /// as "sin" (meaning sin(x)). The expression is parsed once; evaluation never re-parses or substitutes text.
    /// </summary>
    public static Func<double, double> Compile(string source, Context ctx, string variable = "x")
    {
        // Calculus calls f many times: the context's budget bounds the total work, charged per node evaluated
        // (so user functions called from f count too).
        ctx.ResetBudget();
        return Compile(source, ctx, out _, variable);
    }

    /// <summary>Names an expression uses that aren't constants, variables or user functions.</summary>
    public static HashSet<string> FreeNames(Node root, Context ctx)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            switch (stack.Pop())
            {
                case NameNode n when !ctx.Variables.ContainsKey(n.Name) && !Functions.Constants.ContainsKey(n.Name) && n.Name is not ("true" or "false"):
                    names.Add(n.Name);
                    break;
                case UnaryNode u:
                    stack.Push(u.Argument);
                    break;
                case FactorialNode f:
                    stack.Push(f.Argument);
                    break;
                case BinaryNode b:
                    stack.Push(b.Left);
                    stack.Push(b.Right);
                    break;
                case CallNode c:
                    c.Arguments.ToList().ForEach(stack.Push);
                    break;
                case ApplyNode a:
                    if (!ctx.Functions.ContainsKey(a.Name) && !ctx.Variables.ContainsKey(a.Name) && !Functions.Constants.ContainsKey(a.Name))
                    {
                        names.Add(a.Name);
                    }
                    a.Arguments.ToList().ForEach(stack.Push);
                    break;
            }
        }
        return names;
    }

    /// <summary>Number of nodes in an expression tree (iteratively, so deep trees are fine).</summary>
    public static int Size(Node root)
    {
        var count = 0;
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            count++;
            switch (stack.Pop())
            {
                case UnaryNode u:
                    stack.Push(u.Argument);
                    break;
                case FactorialNode f:
                    stack.Push(f.Argument);
                    break;
                case BinaryNode b:
                    stack.Push(b.Left);
                    stack.Push(b.Right);
                    break;
                case CallNode c:
                    foreach (var a in c.Arguments)
                    {
                        stack.Push(a);
                    }
                    break;
                case ApplyNode a:
                    foreach (var arg in a.Arguments)
                    {
                        stack.Push(arg);
                    }
                    break;
            }
        }
        return count;
    }

    private static Func<double, double> Compile(string source, Context ctx, out int size, string variable)
    {
        var text = source.Trim();
        var definition = System.Text.RegularExpressions.Regex.Match(text, @"^[A-Za-z_]\w*\s*\(\s*([A-Za-z_]\w*)\s*\)\s*=(?!=)");
        if (definition.Success)
        {
            variable = definition.Groups[1].Value;
            text = text[definition.Length..];
        }
        else if (Functions.IsFunction(text))
        {
            text = $"{text}({variable})";
        }
        else if (ctx.Functions.TryGetValue(text, out var user))
        {
            // root kep 1, where kep(E) = E - ecc sin(E) - M was defined earlier: kep is f, not the variable.
            if (user.Parameters.Count != 1)
            {
                throw CalcException.Usage($"{text}() takes {user.Parameters.Count} arguments; calculus needs a function of one variable", $"Write it with one unknown, e.g. \"{text}({string.Join(", ", user.Parameters.Select((p, i) => i == 0 ? variable : "…"))})\".");
            }
            text = $"{text}({variable})";
        }
        var node = Parser.ParseExpression(text, ctx, [variable]);
        // The variable is x, unless the function uses exactly one other unknown name (E, t, f, Re…).
        var free = FreeNames(node, ctx);
        if (!free.Contains(variable) && free.Count == 1)
        {
            variable = free.Single();
            node = Parser.ParseExpression(text, ctx, [variable]); // so t(1 + t)^2 reads t as a number, not a call
        }
        if (node is NameNode bare && bare.Name == variable && variable != "x" && !definition.Success)
        {
            // "root foo 1": f(foo) = foo is never what was meant; foo is a misspelled or undefined function.
            throw CalcException.Usage($"Unknown function or name '{bare.Name}'", $"Define it first, e.g. {bare.Name}(x) = x^2 - 2, or write the expression, e.g. \"x^2 - 2\".");
        }
        size = Size(node);
        var locals = new Dictionary<string, double>(StringComparer.Ordinal);
        double F(double x)
        {
            locals[variable] = x;
            return Evaluate(node, ctx, locals).Value;
        }
        // Evaluate once so unknown names are reported as usage errors, not as calculation failures.
        // f(1) may simply be undefined (1/(x-1)); that's fine. FpGuard: see there for why not try/catch here.
        FpGuard.Eval(F, 1, out var e);
        if (e is { ExitCode: ExitCodes.Usage } && (e.Message.StartsWith("Unknown name", StringComparison.Ordinal) || e.Message.Contains("is a function", StringComparison.Ordinal)))
        {
            var message = System.Text.RegularExpressions.Regex.Replace(e.Message, @" at position \d+", "");
            throw CalcException.Usage($"{message} in f({variable}) = {source}", $"Write the function in terms of {variable}, e.g. \"{variable}^2 - 4\".");
        }
        return F;
    }
}
