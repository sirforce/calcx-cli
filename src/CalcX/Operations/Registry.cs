namespace CalcX.Operations;

/// <summary>Every operation, looked up by name or alias (case-insensitive).</summary>
public static class Registry
{
    public static readonly IReadOnlyList<Operation> Operations =
        [.. Arithmetic.All(), .. Finance.All(), .. IntegerOperations.All(), .. Sequences.All(), .. Misc.All()];

    /// <summary>Words that are commands, not operations, so no operation may use them.</summary>
    public static readonly IReadOnlyList<string> Commands = ["help", "list", "units", "completion", "version", "batch", "map"];

    /// <summary>Names from earlier versions that were replaced, with the message to show instead.</summary>
    public static readonly IReadOnlyDictionary<string, string> Removed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["seed"] = "'seed' was replaced by the global --seed option, which works for one whole run: calcx --seed 42 randomlist 5",
        ["percent"] = "'percent' was renamed 'whatpercent' (what percent part is of total), to avoid confusion with 'percentof'",
        ["diff"] = "'diff' was an alias for 'derivative'; use 'derivative', or 'subtract' for a difference",
        ["max-of"] = "Use 'maximize'",
        ["min-of"] = "Use 'minimize'",
    };

    private static readonly Dictionary<string, Operation> ByName = Build();

    private static Dictionary<string, Operation> Build()
    {
        var index = new Dictionary<string, Operation>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in Operations)
        {
            foreach (var name in op.Aliases.Prepend(op.Name))
            {
                if (!index.TryAdd(name, op))
                {
                    throw new InvalidOperationException($"Duplicate operation name or alias: {name}");
                }
                if (Commands.Contains(name))
                {
                    throw new InvalidOperationException($"Operation name clashes with a command: {name}");
                }
            }
        }
        return index;
    }

    public static Operation? Find(string name) => ByName.GetValueOrDefault(name);

    /// <summary>Every name and alias, for completion.</summary>
    public static IEnumerable<string> Names => ByName.Keys.Order(StringComparer.Ordinal);

    public static IEnumerable<(Category Category, List<Operation> Operations)> ByCategory() =>
        Enum.GetValues<Category>().Select(c => (c, Operations.Where(op => op.Category == c).ToList())).Where(g => g.Item2.Count > 0);

    /// <summary>Names that look like a typo of the input (Damerau–Levenshtein distance), for "did you mean" hints.</summary>
    public static List<string> Similar(string name)
    {
        var lower = name.ToLowerInvariant();
        static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++)
            {
                d[i, 0] = i;
            }
            for (var j = 0; j <= b.Length; j++)
            {
                d[0, j] = j;
            }
            for (var i = 1; i <= a.Length; i++)
            {
                for (var j = 1; j <= b.Length; j++)
                {
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    // A swap of neighbouring letters (mena → mean) is one edit.
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    {
                        d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                    }
                }
            }
            return d[a.Length, b.Length];
        }
        if (lower.Length > 40)
        {
            return [];
        }
        return [.. Names
            .Select(n => (Name: n, Distance: Distance(lower, n)))
            .Where(x => x.Distance <= Math.Max(1, Math.Max(lower.Length, x.Name.Length) / 3) || (lower.Length >= 3 && x.Name.StartsWith(lower, StringComparison.Ordinal)))
            .OrderBy(x => x.Distance)
            .Take(3)
            .Select(x => x.Name)];
    }
}
