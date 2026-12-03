using System.Numerics;
using CalcX.Core;
using CalcX.Expressions;

namespace CalcX.Operations;

/// <summary>Converts command-line words to typed arguments, checking them against an operation's parameters.</summary>
public static class Binder
{
    /// <summary>A number argument; integer-valued arguments also keep their exact value (2^64, 9007199254740993).</summary>
    public static Number ParseNumber(string text, Context ctx)
    {
        ctx.ResetBudget();
        var node = Parser.ParseExpression(text, ctx);
        if (Exact.Evaluate(node, ctx) is { } exact)
        {
            return Number.Of(exact);
        }
        return Evaluator.Evaluate(node, ctx).Value;
    }

    /// <summary>An exact integer of any size.</summary>
    public static BigInteger ParseInteger(string text, Context ctx)
    {
        ctx.ResetBudget();
        var node = Parser.ParseExpression(text, ctx);
        if (Exact.Evaluate(node, ctx) is { } exact)
        {
            return exact;
        }
        var x = Evaluator.Evaluate(node, ctx).Value;
        if (Math.Floor(x) != x || !double.IsFinite(x))
        {
            throw CalcException.Usage($"expected an integer, got {Format.Shortest(x)}");
        }
        if (Math.Abs(x) > 9007199254740991)
        {
            throw CalcException.Usage($"{text} is beyond 2^53, where a non-integer expression can't be exact");
        }
        return new BigInteger(x);
    }

    public static long ParseCount(string text, Context ctx)
    {
        var n = ParseInteger(text, ctx);
        if (n.Sign < 0)
        {
            throw CalcException.Usage($"expected a non-negative integer, got {n}");
        }
        return n > 9007199254740991 ? throw CalcException.Usage($"{n} is too large") : (long)n;
    }

    private static object Convert(Param p, string text, Context ctx) => p.Kind switch
    {
        ParamKind.Number => ParseNumber(text, ctx),
        ParamKind.Integer => ParseInteger(text, ctx),
        ParamKind.Count => ParseCount(text, ctx),
        _ when p.Choices is { } choices && !choices.Contains(text.ToLowerInvariant()) =>
            throw CalcException.Usage($"expected one of {string.Join(", ", choices)}; got '{text}'"),
        _ => p.Choices is null ? text : text.ToLowerInvariant(),
    };

    private static string DescribeCount(Operation op)
    {
        var required = op.Params.Where(p => !p.Optional).Sum(p => p.Variadic ? p.Min : 1);
        if (op.Params.Any(p => p.Variadic))
        {
            return $"at least {required} argument{(required == 1 ? "" : "s")}";
        }
        return required == op.Params.Count
            ? $"{required} argument{(required == 1 ? "" : "s")}"
            : $"{required} to {op.Params.Count} arguments";
    }

    /// <summary>Converts words to typed values. <paramref name="name"/> is what the user typed (an alias, maybe).</summary>
    /// <summary>
    /// Converts words to typed values. <paramref name="name"/> is what the user typed (an alias, maybe). Numbers
    /// read from input (<paramref name="extra"/>) join the list argument at word position <paramref name="extraAt"/>
    /// without being re-parsed.
    /// </summary>
    public static OperationArgs Bind(Operation op, IReadOnlyList<string> words, Context ctx, string name, IReadOnlyList<Number>? extra = null, int extraAt = -1)
    {
        CalcException Fail(string message) => CalcException.Usage($"{name}: {message}", $"Usage: calcx {op.Usage}");

        object One(Param p, string text)
        {
            try
            {
                return Convert(p, text, ctx);
            }
            catch (CalcException e)
            {
                throw new CalcException($"{name}: invalid <{p.Name}> '{Format.Elide(text)}': {LowerFirst(e.Message)}", e.ExitCode, e.Hint);
            }
        }

        var values = new List<object?>();
        var i = 0;
        foreach (var p in op.Params)
        {
            if (p.Variadic)
            {
                var rest = words.Skip(i).ToList();
                var total = rest.Count + (extra?.Count ?? 0);
                if (total < (p.Optional ? 0 : p.Min))
                {
                    throw Fail($"expected {DescribeCount(op)}, got {words.Count + (extra?.Count ?? 0)}");
                }
                var insertAt = extra is null ? rest.Count : Math.Clamp(extraAt - i, 0, rest.Count);
                List<T> Join<T>(Func<string, T> fromWord, Func<Number, T> fromNumber)
                {
                    var list = new List<T>(total);
                    list.AddRange(rest.Take(insertAt).Select(fromWord));
                    if (extra is not null)
                    {
                        list.AddRange(extra.Select(fromNumber));
                    }
                    list.AddRange(rest.Skip(insertAt).Select(fromWord));
                    return list;
                }
                BigInteger ExactInteger(Number n) =>
                    n.Exact ?? (Math.Floor(n.Value) == n.Value && Math.Abs(n.Value) <= 9007199254740991
                        ? new BigInteger(n.Value)
                        : throw CalcException.Usage($"{name}: input value {Format.Shortest(n.Value)} isn't an integer"));
                values.Add(p.Kind switch
                {
                    ParamKind.Number => Join(t => (Number)One(p, t), n => n),
                    ParamKind.Integer => Join(t => (BigInteger)One(p, t), ExactInteger),
                    ParamKind.Count => Join(t => (long)One(p, t), n => (long)ExactInteger(n)),
                    _ => (object)rest.Select(t => (string)One(p, t)).ToList(),
                });
                i = words.Count;
            }
            else if (i < words.Count)
            {
                values.Add(One(p, words[i++]));
            }
            else if (p.Optional)
            {
                values.Add(null);
            }
            else
            {
                throw Fail($"expected {DescribeCount(op)}, got {words.Count}");
            }
        }
        if (i < words.Count)
        {
            throw Fail($"expected {DescribeCount(op)}, got {words.Count}");
        }
        return new OperationArgs(values);
    }

    private static string LowerFirst(string s) =>
        s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;
}
