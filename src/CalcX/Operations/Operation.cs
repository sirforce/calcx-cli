using System.Numerics;
using CalcX.Core;

namespace CalcX.Operations;

public enum Category
{
    Arithmetic,
    MathFunctions,
    Statistics,
    Percentages,
    Finance,
    NumberTheory,
    Combinatorics,
    Sequences,
    NumberBases,
    Geometry,
    Units,
    Calculus,
    Random,
    Expressions,
}

/// <summary>
/// How an argument is read:
/// <list type="bullet">
/// <item>Number: any expression ("0.065/12", "2pi"); integer values are kept exact as well.</item>
/// <item>Integer: an exact integer of any size (0x, 0b, 0o, underscores, or an integer-valued expression).</item>
/// <item>Count: a non-negative integer below 2^53 (a number of terms, n in n!…).</item>
/// <item>Text: taken as is (unit names, a function of x, a series type…).</item>
/// </list>
/// </summary>
public enum ParamKind
{
    Number,
    Integer,
    Count,
    Text,
}

public sealed record Param(string Name, ParamKind Kind, bool Optional = false, bool Variadic = false, int Min = 1, IReadOnlyList<string>? Choices = null)
{
    public static Param Num(string name) => new(name, ParamKind.Number);

    public static Param Nums(string name, int min = 1) => new(name, ParamKind.Number, Variadic: true, Min: min);

    public static Param Int(string name) => new(name, ParamKind.Integer);

    public static Param Ints(string name, int min = 1) => new(name, ParamKind.Integer, Variadic: true, Min: min);

    public static Param Cnt(string name) => new(name, ParamKind.Count);

    public static Param Txt(string name, params string[] choices) => new(name, ParamKind.Text, Choices: choices.Length > 0 ? choices : null);

    public Param Opt() => this with { Optional = true };
}

/// <summary>An operation's own option. Value is the placeholder for an option that takes a value (--type 6); null for a switch.</summary>
public sealed record Flag(string Name, string Summary, params string[] Aliases)
{
    public string? Value { get; init; }
}

/// <summary>
/// How piped numbers feed an operation that is given no arguments (or '-' placeholders):
/// List: every number becomes the list argument (seq 100 | calcx mean);
/// Each: the operation runs once per number, one result per line (seq 5 | calcx sqrt);
/// None: only through '-' placeholders.
/// </summary>
public enum StdinMode
{
    List,
    Each,
    None,
}

/// <summary>Typed arguments of one invocation.</summary>
public sealed class OperationArgs(IReadOnlyList<object?> values)
{
    public int Count => values.Count;

    public bool Has(int i) => i < values.Count && values[i] is not null;

    public Number Num(int i) => (Number)values[i]!;

    public double D(int i) => Num(i).Value;

    public double? OptD(int i) => Has(i) ? D(i) : null;

    public IReadOnlyList<Number> Nums(int i) => (IReadOnlyList<Number>)values[i]!;

    public double[] Ds(int i) => [.. Nums(i).Select(n => n.Value)];

    public BigInteger Int(int i) => (BigInteger)values[i]!;

    public IReadOnlyList<BigInteger> Ints(int i) => (IReadOnlyList<BigInteger>)values[i]!;

    public long Cnt(int i) => (long)values[i]!;

    public long? OptCnt(int i) => Has(i) ? Cnt(i) : null;

    public string Text(int i) => (string)values[i]!;

    public string? OptText(int i) => Has(i) ? Text(i) : null;

    public IReadOnlyList<string> Texts(int i) => (IReadOnlyList<string>)values[i]!;
}

/// <summary>
/// One call of an operation. Missing counts values missing in the input (empty CSV cells, JSON nulls) and Invalid the
/// non-numeric values skipped with --skip-invalid, for statistics that report them.
/// </summary>
public sealed record Invocation(OperationArgs Args, IReadOnlyDictionary<string, string?> Flags, Context Ctx, string Name, int Missing = 0, int Invalid = 0)
{
    public bool Flag(string name) => Flags.ContainsKey(name);

    public string? FlagValue(string name) => Flags.GetValueOrDefault(name);
}

public sealed record Operation
{
    public required string Name { get; init; }

    public IReadOnlyList<string> Aliases { get; init; } = [];

    public required Category Category { get; init; }

    public required string Summary { get; init; }

    /// <summary>Extra paragraphs for <c>calcx help &lt;operation&gt;</c>.</summary>
    public string? Details { get; init; }

    public required IReadOnlyList<Param> Params { get; init; }

    public IReadOnlyList<Flag> Flags { get; init; } = [];

    /// <summary>(command line, expected output) pairs. Every example is executed by the test suite.</summary>
    public required IReadOnlyList<(string Command, string Output)> Examples { get; init; }

    public required StdinMode Stdin { get; init; }

    /// <summary>True for yes/no operations; --check turns the answer into the exit code.</summary>
    public bool Predicate { get; init; }

    public required Func<Invocation, Value> Run { get; init; }

    public Param? ListParam => Params.FirstOrDefault(p => p.Variadic && p.Kind != ParamKind.Text);

    /// <summary>
    /// Values per record in the list: 2 for operations on x y pairs (auc, interp, area). A CSV or JSON file must
    /// supply exactly that many columns or fields, so pairs can't be made from one column by accident.
    /// </summary>
    public int ListTuple { get; init; } = 1;

    /// <summary>"convert &lt;value&gt; &lt;from&gt; &lt;to&gt;", "mean &lt;x&gt;...".</summary>
    public string Usage
    {
        get
        {
            var parts = Params.Select(p =>
            {
                var dots = p.Variadic ? "..." : "";
                return p.Optional ? $"[{p.Name}{dots}]" : $"<{p.Name}>{dots}";
            });
            var flags = Flags.Select(f => f.Value is null ? $"[--{f.Name}]" : $"[--{f.Name} <{f.Value}>]");
            return string.Join(' ', new[] { Name }.Concat(flags).Concat(parts));
        }
    }

    public static string CategoryName(Category c) => c switch
    {
        Category.MathFunctions => "Math functions",
        Category.NumberTheory => "Number theory",
        Category.Sequences => "Sequences & series",
        Category.NumberBases => "Number bases",
        _ => c.ToString(),
    };
}
