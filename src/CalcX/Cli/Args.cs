using System.Globalization;
using CalcX.Core;
using CalcX.Input;

namespace CalcX.Cli;

public enum OutputMode
{
    Auto,
    Text,
    Raw,
    Json,
}

public sealed class Options
{
    public OutputMode Output { get; set; } = OutputMode.Auto;
    public int? Precision { get; set; }
    public int? Significant { get; set; }
    public bool Scientific { get; set; }
    public bool FullPrecision { get; set; }
    public bool Group { get; set; }
    public int? Base { get; set; }
    public int? Bits { get; set; }
    public AngleUnit? Angle { get; set; }
    public string? Seed { get; set; }
    public bool Check { get; set; }
    public string? File { get; set; }
    public string? Input { get; set; }
    public InputFormat? InputFormat { get; set; }
    public string? Column { get; set; }
    public string? Field { get; set; }
    public string? Delimiter { get; set; }
    public bool SkipInvalid { get; set; }

    /// <summary>--header / --no-header: whether the input's first row is a header (null: guess).</summary>
    public bool? Header { get; set; }

    /// <summary>--strict: input whose layout calcx would have to guess (a header, a units row, a delimiter) is refused.</summary>
    public bool Strict { get; set; }
    public bool NoColor { get; set; }
    public bool NoHistory { get; set; }
    public bool Quiet { get; set; }

    /// <summary>Precision came from CALCX_PRECISION (a default that --sig overrides), not from -p.</summary>
    public bool PrecisionFromEnvironment { get; set; }
    public bool Help { get; set; }
    public bool Version { get; set; }

    /// <summary>True when any option that only makes sense on the calcx command line was set.</summary>
    public bool AnySet() =>
        Output != OutputMode.Auto || Precision is not null || Significant is not null || Scientific || FullPrecision || Group || Base is not null || Bits is not null || Angle is not null
        || Seed is not null || Check || File is not null || Input is not null || InputFormat is not null || Column is not null
        || Field is not null || Delimiter is not null || SkipInvalid || Header is not null || Strict || NoColor || NoHistory || Quiet || Help || Version;
}

public sealed record OptionSpec(string Long, char? Short, string? Value, string Summary, Action<Options, string> Apply, string? Env = null, bool Hidden = false);

public sealed record ParsedArgs(Options Options, List<string> Positionals, List<string> OperationFlags);

public static class Args
{
    // --header and --no-header together: the last one silently won, and a hint then contradicted the user
    // (R7-CLI-5, R7-ENG-8).
    private static CalcException HeaderConflict() => CalcException.Usage("--header and --no-header contradict each other; give one");

    private static int IntIn(string value, string flag, int min, int max) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= min && n <= max
            ? n
            : throw CalcException.Usage($"{flag} must be a whole number from {min} to {max}, got '{value}'");

    private static T OneOf<T>(string value, string flag, IReadOnlyDictionary<string, T> allowed) =>
        allowed.TryGetValue(value.ToLowerInvariant(), out var v)
            ? v
            : throw CalcException.Usage($"{flag} must be one of {string.Join(", ", allowed.Keys)}; got '{value}'");

    public static readonly IReadOnlyDictionary<string, OutputMode> OutputModes = new Dictionary<string, OutputMode>
    {
        ["auto"] = OutputMode.Auto,
        ["text"] = OutputMode.Text,
        ["raw"] = OutputMode.Raw,
        ["json"] = OutputMode.Json,
    };

    public static readonly IReadOnlyDictionary<string, InputFormat> InputFormats = new Dictionary<string, InputFormat>
    {
        ["text"] = Input.InputFormat.Text,
        ["csv"] = Input.InputFormat.Csv,
        ["tsv"] = Input.InputFormat.Tsv,
        ["json"] = Input.InputFormat.Json,
        ["jsonl"] = Input.InputFormat.Jsonl,
    };

    /// <summary>Global options, in the order help lists them.</summary>
    public static readonly IReadOnlyList<OptionSpec> Specs =
    [
        new("output", 'o', "mode", "auto (text on a terminal, raw when piped), text, raw or json", (o, v) => o.Output = OneOf(v, "--output", OutputModes), "CALCX_OUTPUT"),
        new("raw", null, null, "Same as --output raw", (o, _) => o.Output = OutputMode.Raw),
        new("precision", 'p', "digits", "Round results to this many decimal places (0–100)", (o, v) => (o.Precision, o.PrecisionFromEnvironment) = (IntIn(v, "--precision", 0, 100), false), "CALCX_PRECISION"),
        new("sig", null, "digits", "Round results to this many significant digits, keeping trailing zeros (1–17)", (o, v) => o.Significant = IntIn(v, "--sig", 1, 17)),
        new("sci", null, null, "Exponent notation for every number: 1.5e3", (o, _) => o.Scientific = true),
        new("full-precision", null, null, "Print every digit of the double, not 15 significant digits", (o, _) => o.FullPrecision = true),
        new("group", null, null, "Separate thousands with commas in text output: 1,234,567.89", (o, _) => o.Group = true),
        new("base", null, "n", "Print integer results in base 2–36 (0b, 0o, 0x prefixes for 2, 8, 16)", (o, v) => o.Base = IntIn(v, "--base", 2, 36)),
        new("hex", null, null, "Same as --base 16", (o, _) => o.Base = 16),
        new("bin", null, null, "Same as --base 2", (o, _) => o.Base = 2),
        new("oct", null, null, "Same as --base 8", (o, _) => o.Base = 8),
        new("bits", null, "n", "With --base: two's complement in n bits (1–4096), zero-padded: --hex --bits 32 -1 → 0xffffffff", (o, v) => o.Bits = IntIn(v, "--bits", 1, 4096)),
        new("degrees", 'd', null, "Angles in degrees for trigonometry", (o, _) => o.Angle = AngleUnit.Degrees, "CALCX_ANGLE=deg"),
        new("radians", null, null, "Angles in radians (the default)", (o, _) => o.Angle = AngleUnit.Radians),
        new("seed", null, "value", "Seed random operations so they repeat exactly", (o, v) => o.Seed = v),
        new("check", null, null, "Print nothing; exit 0 if the result is true or non-zero, 1 if false or zero, 2+ on error", (o, _) => o.Check = true),
        new("file", 'f', "path", "Evaluate the lines of a file ('-' for stdin), one result per line", (o, v) => o.File = v),
        new("input", 'i', "path", "Read the operation's numbers from a file ('-' for stdin)", (o, v) => o.Input = v),
        new("input-format", null, "format", "text, csv, tsv, json or jsonl (default: from the file extension, else text)", (o, v) => o.InputFormat = OneOf(v, "--input-format", InputFormats)),
        new("column", null, "name|n", "CSV/TSV column by header name or number (from 1)", (o, v) => o.Column = v),
        new("field", null, "name", "JSON field holding the numbers (dots for nested fields)", (o, v) => o.Field = v),
        new("delimiter", null, "char", "Separator for text or CSV input (default: whitespace for text, ',' for CSV)", (o, v) => o.Delimiter = v.Length == 0 ? throw CalcException.Usage("--delimiter needs a separator, e.g. --delimiter ';' or --delimiter '\\t'") : v == "\\t" ? "\t" : v),
        new("skip-invalid", null, null, "Ignore input values that are not numbers", (o, _) => o.SkipInvalid = true),
        new("header", null, null, "The input's first row is a header (instead of guessing)", (o, _) => o.Header = o.Header == false ? throw HeaderConflict() : true),
        new("no-header", null, null, "The input's first row is data (instead of guessing)", (o, _) => o.Header = o.Header == true ? throw HeaderConflict() : false),
        new("strict", null, null, "Guess nothing about the input's layout: refuse what would be a note (needs --header or --no-header for CSV)", (o, _) => o.Strict = true),
        new("no-color", null, null, "Never use color (also NO_COLOR)", (o, _) => o.NoColor = true),
        new("quiet", 'q', null, "Only results and errors: no notes on stderr (missing values left out, and the like)", (o, _) => o.Quiet = true),
        new("no-history", null, null, "Don't read or save interactive history (also CALCX_HISTORY=0)", (o, _) => o.NoHistory = true),
        new("help", 'h', null, "Show help", (o, _) => o.Help = true),
        new("version", 'V', null, "Show the version", (o, _) => o.Version = true),
        // calcx 1.x `batch` compatibility.
        new("format", null, "format", "", (o, v) => o.InputFormat = OneOf(v, "--format", InputFormats), Hidden: true),
    ];

    private static readonly Dictionary<string, OptionSpec> ByLong = Specs.ToDictionary(s => s.Long, StringComparer.Ordinal);

    /// <summary>Operation options that take a value (--type 6), so the value isn't mistaken for an argument.</summary>
    private static readonly HashSet<string> ValuedOperationFlags =
        [.. Operations.Registry.Operations.SelectMany(o => o.Flags).Where(f => f.Value is not null).SelectMany(f => f.Aliases.Prepend(f.Name))];
    private static readonly Dictionary<char, OptionSpec> ByShort = Specs.Where(s => s.Short is not null).ToDictionary(s => s.Short!.Value);

    /// <summary>Environment defaults; flags override them.</summary>
    public static void ApplyEnvironment(Options o, IReadOnlyDictionary<string, string?> env)
    {
        void Take(string name, Action<string> apply)
        {
            if (env.GetValueOrDefault(name) is { Length: > 0 } value)
            {
                try
                {
                    apply(value);
                }
                catch (CalcException e)
                {
                    throw CalcException.Usage($"Invalid {name}: {e.Message}");
                }
            }
        }
        Take("CALCX_OUTPUT", v => ByLong["output"].Apply(o, v));
        Take("CALCX_PRECISION", v =>
        {
            ByLong["precision"].Apply(o, v);
            o.PrecisionFromEnvironment = true;
        });
        Take("CALCX_ANGLE", v => o.Angle = OneOf(v, "CALCX_ANGLE", new Dictionary<string, AngleUnit>
        {
            ["rad"] = AngleUnit.Radians,
            ["radians"] = AngleUnit.Radians,
            ["deg"] = AngleUnit.Degrees,
            ["degrees"] = AngleUnit.Degrees,
        }));
    }

    /// <summary>
    /// Refuses formatting options that contradict each other, rather than letting one win silently. A precision
    /// from CALCX_PRECISION is only a default, so --sig on the command line replaces it.
    /// </summary>
    public static void Validate(Options o)
    {
        if (o.Column is not null && o.Field is not null)
        {
            throw CalcException.Usage("--column is for CSV, TSV and text, --field for JSON; give one of them");
        }
        if (o.Significant is not null && o.Precision is not null)
        {
            if (!o.PrecisionFromEnvironment)
            {
                throw CalcException.Usage("-p (decimal places) and --sig (significant digits) contradict each other; choose one");
            }
            o.Precision = null;
        }
        if (o.FullPrecision && (o.Significant is not null || (o.Precision is not null && !o.PrecisionFromEnvironment)))
        {
            throw CalcException.Usage("--full-precision shows every digit, so it can't be combined with -p or --sig");
        }
        if (o.FullPrecision)
        {
            o.Precision = null;
        }
    }

    /// <summary>A negative number given as a value: -5, -.5, -1e3. Anything else starting with '-' is an option.</summary>
    public static bool IsNegativeNumber(string token) =>
        // (Or a sign and a space, "- 3", which is an expression, never an option; R7-ENG-9.)
        (token.Length > 1 && token[0] == '-' && (char.IsAsciiDigit(token[1]) || token[1] == '.' || token[1] == '(' || char.IsWhiteSpace(token[1])))
        || token is "-inf" or "-infinity" or "-∞";

    /// <summary>
    /// Parses the command line. Options may appear anywhere; "--" ends options. Negative numbers such as -5 are
    /// values; a negative expression is written in parentheses, (-pi), or after --.
    /// </summary>
    public static ParsedArgs Parse(IReadOnlyList<string> argv, Options? options = null)
    {
        options ??= new Options();
        var positionals = new List<string>();
        var opFlags = new List<string>();
        for (var i = 0; i < argv.Count; i++)
        {
            var token = argv[i];
            if (token == "--")
            {
                positionals.AddRange(argv.Skip(i + 1));
                break;
            }
            if (token == "-" || !token.StartsWith('-') || IsNegativeNumber(token))
            {
                positionals.Add(token);
                continue;
            }
            OptionSpec? spec;
            string? inline = null;
            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                var eq = token.IndexOf('=', StringComparison.Ordinal);
                var name = eq < 0 ? token[2..] : token[2..eq];
                inline = eq < 0 ? null : token[(eq + 1)..];
                if (!ByLong.TryGetValue(name, out spec))
                {
                    // An operation's own option, checked against the operation later. --type 6 or --type=6.
                    if (inline is null && ValuedOperationFlags.Contains(name) && i + 1 < argv.Count)
                    {
                        inline = argv[++i];
                    }
                    opFlags.Add(inline is null ? name : $"{name}={inline}");
                    continue;
                }
            }
            else
            {
                // -p2 and -ojson: a short option with its value attached.
                ByShort.TryGetValue(token[1], out spec);
                if (spec is not null && token.Length > 2)
                {
                    if (spec.Value is null)
                    {
                        spec = null;
                    }
                    else
                    {
                        inline = token[2..];
                    }
                }
                if (spec is null)
                {
                    throw CalcException.Usage(
                        $"Unrecognized option '{token}'",
                        "A negative expression goes in parentheses, e.g. calcx sin \"(-pi)\", or after --: calcx -- -pi / 2. Run 'calcx --help' for options.");
                }
            }
            if (spec.Value is not null)
            {
                var value = inline ?? (i + 1 < argv.Count ? argv[++i] : throw CalcException.Usage($"--{spec.Long} needs a value <{spec.Value}>"));
                try
                {
                    spec.Apply(options, value);
                }
                catch (CalcException e) when (inline is not null && !token.StartsWith("--", StringComparison.Ordinal))
                {
                    // -pi: probably a negative expression rather than -p with the value "i".
                    throw CalcException.Usage(
                        e.Message,
                        $"If {token} is a negative value, put it in parentheses, e.g. \"({token})\", or after --: calcx -- {token}");
                }
            }
            else
            {
                if (inline is not null)
                {
                    throw CalcException.Usage($"--{spec.Long} doesn't take a value");
                }
                spec.Apply(options, "");
            }
        }
        return new ParsedArgs(options, positionals, opFlags);
    }
}
