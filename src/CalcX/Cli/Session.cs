using System.Globalization;
using System.Text;
using CalcX.Core;
using CalcX.Expressions;
using CalcX.Input;
using CalcX.Operations;

namespace CalcX.Cli;

/// <summary>One calcx run (or interactive session): options, evaluation state and output, shared by every mode.</summary>
public sealed partial class Session
{
    private readonly bool _color;
    private int _exitCode = ExitCodes.Success;
    private bool _allTrue = true;

    public Session(IIo io, Options options)
    {
        Io = io;
        Options = options;
        Ctx = new Context { Angle = options.Angle ?? AngleUnit.Radians };
        if (options.Seed is { } seed)
        {
            Ctx.Random = new SeededRandomSource(seed);
        }
        Mode = options.Output == OutputMode.Auto ? (io.StdoutIsTerminal ? OutputMode.Text : OutputMode.Raw) : options.Output;
        Format = new FormatOptions
        {
            Precision = options.Precision,
            Significant = options.Significant,
            Scientific = options.Scientific,
            FullPrecision = options.FullPrecision,
            Base = options.Base,
            Bits = options.Bits,
        };
        if (options.Bits is not null && (options.Base ?? 10) == 10)
        {
            throw CalcException.Usage("--bits needs --hex, --bin, --oct or --base");
        }
        _color = Terminal.UseColor(io, options.NoColor);
    }

    public IIo Io { get; }

    public Options Options { get; }

    public Context Ctx { get; }

    public FormatOptions Format { get; }

    public OutputMode Mode { get; set; }

    /// <summary>When false (interactive mode), errors don't decide the exit code.</summary>
    public bool TrackErrors { get; set; } = true;

    /// <summary>In interactive mode, hints point at :help rather than 'calcx help'.</summary>
    public bool Interactive { get; set; }

    // ------------------------------------------------------------ output

    /// <summary>Writes one result in the selected output mode.</summary>
    /// <summary>How many results were printed (or checked, with --check).</summary>
    public int Results { get; private set; }

    /// <summary>Writes and clears the notes a calculation left (see <see cref="Context.Notes"/>).</summary>
    public void FlushNotes()
    {
        foreach (var note in Ctx.Notes.Distinct().ToList())
        {
            Note(note);
        }
        Ctx.Notes.Clear();
    }

    public void Print(Value value)
    {
        FlushNotes();
        Core.Format.AssertFinite(value);
        Results++;
        if (Options.Check)
        {
            _allTrue &= value is not NoneValue && Truthy(value); // NA (map --skip-invalid) isn't true
            return;
        }
        // Thousands separators are for people: never in raw or JSON output, where they'd corrupt pipelines.
        var text = Mode switch
        {
            OutputMode.Json => Core.Format.JsonResult("result", value, Format),
            OutputMode.Raw when value is ListValue { Items.Count: 0 } => null, // nothing, not even a blank line
            OutputMode.Raw => Core.Format.Raw(value, Format),
            _ => Text(value),
        };
        if (text is null)
        {
            return;
        }
        if (text.Length > Limits.OutputCharacters)
        {
            throw CalcException.Limit($"The output would be larger than {Limits.Show(Limits.OutputCharacters)} characters");
        }
        Io.Out(text + "\n");
    }

    private string Text(Value value)
    {
        if (!Options.Group)
        {
            return Core.Format.Text(value, Format);
        }
        var grouped = new FormatOptions
        {
            Precision = Format.Precision,
            Significant = Format.Significant,
            Scientific = Format.Scientific,
            FullPrecision = Format.FullPrecision,
            Base = Format.Base,
            Bits = Format.Bits,
            Group = true,
        };
        // Grouped numbers contain commas, so list items are separated by semicolons.
        return value is ListValue list
            ? string.Join("; ", list.Items.Select(item => Core.Format.Text(item, grouped)))
            : Core.Format.Text(value, grouped);
    }

    private static bool Truthy(Value v) => v switch
    {
        BoolValue b => b.B,
        NumberValue n => n.X != 0,
        IntegerValue i => !i.N.IsZero,
        _ => throw CalcException.Usage("--check needs a true/false or numeric result"),
    };

    /// <summary>Reports an error on stderr (and as {"error": …} on stdout in JSON mode); returns its exit code.</summary>
    /// <summary>
    /// A failure in a stream of results (a script line, one number of many): reported, and in text or raw output
    /// an NA takes its place, so results stay one per input line (paste, awk-style). JSON already puts the error
    /// object in place.
    /// </summary>
    public void FailInPlace(Exception e, string? where = null)
    {
        Fail(e, where);
        if (Mode != OutputMode.Json && !Options.Check)
        {
            Print(NoneValue.Instance);
        }
    }

    public int Fail(Exception e, string? where = null)
    {
        FlushNotes();
        var known = e as CalcException;
        var code = known?.ExitCode ?? ExitCodes.CalculationError;
        var message = known?.Message ?? $"internal error: {e.Message}";
        if (e is OutOfMemoryException or InsufficientExecutionStackException)
        {
            code = ExitCodes.Limit;
            message = "The calculation needs more memory or nesting than calcx allows";
        }
        if (where is not null)
        {
            message = $"{where}: {message}";
        }
        // A message echoing a huge argument (a 5,000-character name) is shortened in the middle.
        message = Terminal.Sanitize(message.Length > 300 ? Core.Format.Elide(message, 300) : message);
        string Red(string s) => _color ? $"\u001b[31m{s}\u001b[0m" : s;
        string Dim(string s) => _color ? $"\u001b[2m{s}\u001b[0m" : s;
        var err = new StringBuilder($"{Red("calcx:")} {message}\n");
        if (known?.Hint is { } hint)
        {
            if (Interactive)
            {
                hint = hint.Replace("'calcx help ", "':help ", StringComparison.Ordinal).Replace("'calcx list'", "'list'", StringComparison.Ordinal)
                    .Replace("'calcx units'", "'units'", StringComparison.Ordinal);
            }
            err.Append(Dim(Terminal.Sanitize(hint))).Append('\n');
        }
        else if (known is null && code != ExitCodes.Limit)
        {
            err.Append(Dim("This is a bug in calcx. Please report it: https://github.com/sirforce/calcx-cli/issues")).Append('\n');
            if (Io.Environment.ContainsKey("CALCX_DEBUG"))
            {
                err.Append(e).Append('\n');
            }
        }
        Io.Err(err.ToString());
        if (Mode == OutputMode.Json && !Options.Check)
        {
            Io.Out(Core.Format.JsonError(message, code) + "\n");
        }
        if (TrackErrors)
        {
            _exitCode = Math.Max(_exitCode, code); // the worst failure decides, as in amr
        }
        return code;
    }

    /// <summary>The exit code at the end of a run.</summary>
    public int ExitCode()
    {
        if (Options.Check)
        {
            // test/grep style: 0 true, 1 false, 2 or more for any error.
            return _exitCode != ExitCodes.Success ? Math.Max(_exitCode, ExitCodes.Usage) : _allTrue ? ExitCodes.Success : ExitCodes.CalculationError;
        }
        return _exitCode;
    }

    // ------------------------------------------------------------ operations

    public Value Invoke(Operation op, IReadOnlyList<string> words, IReadOnlyDictionary<string, string?> flags, string typed,
        IReadOnlyList<Number>? extra = null, int extraAt = -1, int missing = 0, int invalid = 0)
    {
        var args = Binder.Bind(op, op.Name == "convert" ? Misc.NormalizeConvertArgs(words) : words, Ctx, typed, extra, extraAt);
        return op.Run(new Invocation(args, flags, Ctx, typed, missing, invalid));
    }

    /// <summary>Maps --int to --integer and so on, checks values, and rejects options the operation doesn't have.</summary>
    public static Dictionary<string, string?> ResolveFlags(Operation op, IEnumerable<string> names)
    {
        var flags = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var entry in names)
        {
            var eq = entry.IndexOf('=', StringComparison.Ordinal);
            var name = eq < 0 ? entry : entry[..eq];
            var value = eq < 0 ? null : entry[(eq + 1)..];
            var flag = op.Flags.FirstOrDefault(f => f.Name == name || f.Aliases.Contains(name));
            if (flag is null)
            {
                var own = op.Flags.Count > 0 ? $" {op.Name} accepts: {string.Join(", ", op.Flags.Select(f => "--" + f.Name))}." : "";
                throw CalcException.Usage($"Unrecognized option '--{name}'", $"Run 'calcx help {op.Name}' for its options, 'calcx --help' for global ones.{own}");
            }
            if (flag.Value is not null && value is null)
            {
                throw CalcException.Usage($"--{flag.Name} needs a value <{flag.Value}>");
            }
            if (flag.Value is null && value is not null)
            {
                throw CalcException.Usage($"--{flag.Name} doesn't take a value");
            }
            flags[flag.Name] = value;
        }
        return flags;
    }

    /// <summary>A diagnostic that isn't an error, on stderr.</summary>
    public void Note(string text)
    {
        if (!Options.Quiet && !Options.Check)
        {
            WriteNote(text);
        }
    }

    private void WriteNote(string text) => Io.Err($"{(_color ? "\u001b[2mcalcx: note:\u001b[0m" : "calcx: note:")} {Terminal.Sanitize(text)}\n");

    /// <summary>The format sniffed from piped input that --column or --field describes (see <see cref="Sniff"/>).</summary>
    private InputFormat? _sniffed;

    private (TextReader Reader, string Name, bool Owned) OpenInput(string path)
    {
        if (path == "-")
        {
            return (ShouldSniff ? Sniff(Io.Stdin) : Io.Stdin, "stdin", false);
        }
        if (Directory.Exists(path))
        {
            throw CalcException.Usage($"{path} is a directory");
        }
        FileStream stream;
        try
        {
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (FileNotFoundException)
        {
            throw CalcException.Usage($"File not found: {path}");
        }
        catch (DirectoryNotFoundException)
        {
            throw CalcException.Usage($"File not found: {path}");
        }
        catch (UnauthorizedAccessException)
        {
            throw CalcException.Usage($"Permission denied: {path}");
        }
        catch (IOException e)
        {
            throw CalcException.Input($"Can't read {path}: {e.Message}");
        }
        var reader = new StreamReader(new LimitedStream(stream, Limits.InputBytes, path), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        // A file whose name doesn't say its format (no extension, <(…), /dev/stdin) is sniffed like a pipe.
        return (ShouldSniff && NumberReader.DetectFormat(path) == InputFormat.Text ? Sniff(reader) : reader, path, true);
    }

    /// <summary>Whether input of unknown format is sniffed: --column/--field describe it, or map needs names.</summary>
    private bool ShouldSniff => Options.InputFormat is null && ((Options.Column ?? Options.Field) is not null || _mapping);

    private bool _mapping;

    /// <summary>
    /// Piped data described by --column or --field, without --input-format: the first line says which format.
    /// With --field, a leading [ is a JSON array and { JSON Lines. With --column, a tab means TSV, a comma CSV,
    /// and otherwise whitespace-separated text whose fields --column numbers.
    /// </summary>
    private TextReader Sniff(TextReader stdin)
    {
        // The first line that isn't blank or a # comment decides; everything read is replayed. At most a megabyte
        // is read to decide: a 60 MB single line was copied whole, several times (650 MB; R5-SEC-9).
        const int sniffLimit = 1 << 20;
        var first = new StringBuilder();
        var current = new StringBuilder();
        var line = "";
        static bool Decides(string text) => text.Trim().Length > 0 && !text.TrimStart().StartsWith('#');
        int c;
        while ((c = stdin.Read()) >= 0)
        {
            first.Append((char)c);
            if (c != '\n')
            {
                current.Append((char)c);
                if (current.Length < sniffLimit)
                {
                    continue;
                }
            }
            var text = current.ToString().TrimEnd('\r');
            current.Clear();
            if (Decides(text))
            {
                line = text.TrimStart('\uFEFF', ' ', '\t');
                break;
            }
            if (first.Length > sniffLimit)
            {
                break; // a megabyte of comments: give up sniffing
            }
        }
        if (line.Length == 0 && Decides(current.ToString()))
        {
            line = current.ToString().TrimStart('\uFEFF', ' ', '\t'); // a last line with no newline
        }
        var tsv = line.Contains('\t', StringComparison.Ordinal);
        var csv = line.Contains(',', StringComparison.Ordinal) || (Options.Delimiter is { Length: 1 } d && line.Contains(d, StringComparison.Ordinal));
        if (line.StartsWith('[') || line.StartsWith('{'))
        {
            _sniffed = line.StartsWith('[') ? InputFormat.Json : InputFormat.Jsonl;
        }
        else if (Options.Field is not null)
        {
            throw CalcException.Input("--field reads JSON, but the input doesn't start with [ or {", "For CSV, use --column; for text, no option is needed.");
        }
        else if (tsv && Options.Delimiter is null)
        {
            _sniffed = InputFormat.Tsv;
        }
        else if (csv || (Options.Delimiter is not null && Options.Delimiter != " "))
        {
            _sniffed = InputFormat.Csv;
        }
        else
        {
            // One column with a header line (conc / 5 / 6) is CSV when that header is what --column names.
            var cell = line.Trim();
            var namedColumn = Options.Column is { } spec && !spec.All(char.IsAsciiDigit);
            _sniffed = cell.Length > 0 && !cell.Contains(' ', StringComparison.Ordinal) && NumberReader.ParseToken(cell, data: true) is null
                && (namedColumn || (_mapping && !NumberReader.IsMissingToken(cell)))
                ? InputFormat.Csv : InputFormat.Text;
        }
        return new PrefixedReader(first.ToString(), stdin);
    }

    private InputOptions InputOptionsFor(string path) => new()
    {
        // Piped input is text, unless --column (CSV) or --field (JSON Lines) says it has columns or fields.
        Format = Options.InputFormat ?? _sniffed ?? (path == "-"
            ? (Options.Column is not null ? InputFormat.Csv : Options.Field is not null ? InputFormat.Jsonl : InputFormat.Text)
            : NumberReader.DetectFormat(path)),
        Column = Options.Column,
        Field = Options.Field,
        Delimiter = Options.Delimiter,
        SkipInvalid = Options.SkipInvalid,
        Header = Options.Header,
        Strict = Options.Strict,
        // --strict: each way of reading the input that would be a note (a units row, comment rows, a delimiter found
        // by looking, names counted from the right) is refused instead, so nothing is decided for the user.
        Note = Options.Strict ? StrictRefusal : Note,
    };

    private static void StrictRefusal(string note) =>
        throw CalcException.Input($"--strict: {note}", "Make the input say it (remove the row, or give --delimiter), or leave out --strict to accept this reading.");

    private static string Word(Number n) =>
        n.Exact is { } exact ? exact.ToString(CultureInfo.InvariantCulture) : n.Value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Runs an operation, feeding it from --input or piped stdin when asked:
    /// <list type="bullet">
    /// <item>no arguments: a list operation takes every number; a single-number operation runs once per number;</item>
    /// <item>'-' in the list position: the numbers become the list (calcx npv 0.08 - &lt; flows);</item>
    /// <item>one '-' elsewhere: the operation runs once per number, with the number in its place;</item>
    /// <item>several '-': each input line supplies their values in order (calcx distance 0 0 - -).</item>
    /// </list>
    /// Arguments are never silently merged with input.
    /// </summary>
    public void RunOperation(Operation op, string typed, List<string> words, IEnumerable<string> opFlags, bool allowStdin)
    {
        var flags = ResolveFlags(op, opFlags);
        var placeholders = words.Count(w => w == "-");
        string? source = null;
        if (Options.Input is { } input)
        {
            source = input;
        }
        else if (allowStdin && !Io.StdinIsTerminal && (placeholders > 0 || (words.Count == 0 && op.Stdin != StdinMode.None)))
        {
            source = "-";
        }
        else if (placeholders > 0)
        {
            throw CalcException.Usage($"{typed}: '-' stands for numbers from piped input, but nothing is piped", $"Example: seq 5 | calcx {op.Usage}");
        }

        var listIndex = op.Params.ToList().FindIndex(p => p.Variadic && p.Kind != ParamKind.Text);
        // One '-' before the data list, with literal values in the list (seq 100 | calcx percentile - 95): each input
        // number would become p for a one-value list, printing 95 a hundred times (R5-PU-8).
        // (Only for a one-value list: with a full list, '-' first is a sweep, such as npv at several rates; R6-CLI-3.)
        if (placeholders == 1 && listIndex > 0 && words.IndexOf("-") < listIndex && words.Count == listIndex + 1)
        {
            var slot = op.Params[words.IndexOf("-")].Name;
            var dataFirst = string.Join(' ', words.Where(w => w != "-")) + " -";
            throw CalcException.Usage(
                $"{typed}: '-' is in the {slot} slot, so each input number would be a {slot} for the list {Core.Format.Elide(string.Join(' ', words.Skip(listIndex)), 30)}",
                $"For the input as the data, put '-' last: calcx {typed} {dataFirst}");
        }
        if (source is null && ((Options.Column ?? Options.Field ?? Options.InputFormat?.ToString()) is not null || Options.Header is not null))
        {
            // calcx sum 1 2 --column a: the option would be ignored.
            throw CalcException.Usage(
                "--column, --field, --input-format, --header and --no-header describe input data, but this command reads none",
                $"Give a file with --input, or pipe the data: cat data.csv | calcx {typed} --column <name>");
        }
        if (source is null)
        {
            if (allowStdin && !Io.StdinIsTerminal && listIndex > 0 && words.Count == listIndex)
            {
                throw CalcException.Usage(
                    $"{typed}: the <{op.Params[listIndex].Name}> numbers are missing",
                    $"To use the piped numbers, mark their place with '-': calcx {typed} {string.Join(' ', words)} -");
            }
            Print(Invoke(op, words, flags, typed));
            return;
        }

        // One '-' among the list arguments: the input numbers go there (calcx sum 1 2 - , calcx npv 0.08 -).
        var listAtPlaceholder = placeholders == 1 && listIndex >= 0 && words.IndexOf("-") >= listIndex;
        var impliedList = placeholders == 0 && listIndex >= 0 && words.Count == listIndex;
        var (reader, name, owned) = OpenInput(source);
        try
        {
            var opts = InputOptionsFor(source);
            var columns = Math.Max(1, opts.Format is InputFormat.Json or InputFormat.Jsonl
                ? opts.Field?.Split(',').Length ?? 1
                : opts.Column is { } spec ? NumberReader.SplitSpec(spec).Count : 1);
            if (listAtPlaceholder || impliedList)
            {
                // Text with --column is columns too: mean -i t.txt --column 1,2 pooled both (R5-CLI-4).
                var tabular = opts.Format is InputFormat.Csv or InputFormat.Tsv or InputFormat.Json or InputFormat.Jsonl
                    || opts.Column is not null;
                if (tabular && columns != op.ListTuple)
                {
                    var what = opts.Format is InputFormat.Json or InputFormat.Jsonl ? "field" : "column";
                    throw op.ListTuple == 1
                        ? CalcException.Usage(
                            $"{typed} takes one {what}; {columns} {what}s would be pooled into one sample",
                            $"Choose one {what}, or run {typed} once per {what}.")
                        : CalcException.Usage(
                            $"{typed} takes x y pairs: choose {op.ListTuple} {what}s, e.g. --{what} time,conc",
                            $"With one {what}, consecutive values would be paired by position.");
                }
                var (numbers, missing, invalid) = NumberReader.ReadAll(reader, name, opts, columns);
                var reported = op.Name == "stats";
                if (missing > 0 && !reported)
                {
                    Note(columns > 1
                        ? $"{missing} row{(missing == 1 ? " was" : "s were")} left out for a missing value (empty cells, NA or ., nulls, absent fields)"
                        : $"{missing} missing value{(missing == 1 ? " was" : "s were")} left out (empty cells, NA or ., nulls, absent fields)");
                }
                if (invalid > 0 && !reported)
                {
                    Note($"{invalid} value{(invalid == 1 ? "" : "s")} that {(invalid == 1 ? "isn't a number was" : "aren't numbers were")} skipped (--skip-invalid)");
                }
                if (numbers.Count == 0)
                {
                    // Summing or counting nothing is 0, as in awk; other statistics of nothing are undefined.
                    if (op.Name is "add" or "count")
                    {
                        Print(System.Numerics.BigInteger.Zero);
                        return;
                    }
                    throw CalcException.Input($"{name} contains no numbers");
                }
                var at = listAtPlaceholder ? words.IndexOf("-") : words.Count;
                Print(Invoke(op, [.. words[..at], .. words.Skip(at + 1)], flags, typed, numbers, at, missing, invalid));
                return;
            }
            if (placeholders == 0 && words.Count > 0)
            {
                throw CalcException.Usage(
                    $"{typed}: mark where the input numbers go with '-'",
                    $"Arguments are never mixed with input silently. Usage: calcx {op.Usage}");
            }
            if (placeholders == 0 && op.Stdin != StdinMode.Each)
            {
                throw CalcException.Usage($"{typed} doesn't read numbers from input", $"Usage: calcx {op.Usage}");
            }
            var template = placeholders == 0 ? ["-"] : words;
            var skipped = 0;
            // A value that's missing or not a number gets NA in its place, so results stay one per input value
            // (paste, awk-style) and JSON stays aligned: reported as an error, or quietly with --skip-invalid (it
            // was dropped, R5-PU-3). A blank or comment line gets NA too, as in map.
            var passedMissing = 0;
            void InPlace(InputItem item)
            {
                // A missing value (NA, ., an empty cell) is NA out, as list operations leave it out: calcx sqrt
                // printed NA and the next calcx sqrt in the pipe failed on it (R6-CLI-1).
                if (item.IsMissing)
                {
                    passedMissing++;
                    Placeholder();
                    return;
                }
                if (Options.SkipInvalid && !NumberReader.IsCommaNumber(item.Raw))
                {
                    skipped++;
                    Placeholder();
                    return;
                }
                FailInPlace(item.IsMissing ? CalcException.Input("missing value") : NumberReader.NotANumber(name, item), item.IsMissing ? $"{name}, {item.Where}" : null);
            }
            // Printed under --check too, where NA counts as not true (it passed --check; R7-CLI-1).
            void Placeholder() => Print(NoneValue.Instance);
            opts.KeepBlankLines = true;
            if (placeholders <= 1)
            {
                // One result per number, streamed: results appear as input arrives (tail -f … | calcx sqrt).
                foreach (var row in NumberReader.ReadRows(reader, name, opts))
                {
                    if (row.Count == 0)
                    {
                        Placeholder();
                        continue;
                    }
                    foreach (var item in row)
                    {
                        if (item.Value is { } value)
                        {
                            var word = Word(value);
                            RunOne(op, typed, [.. template.Select(w => w == "-" ? word : w)], flags, $"{typed} {word}");
                        }
                        else
                        {
                            InPlace(item);
                        }
                    }
                }
            }
            else
            {
                // Several '-': each record (a text line, or a CSV row with --column a,b) supplies their values in order.
                foreach (var row in NumberReader.ReadRows(reader, name, opts))
                {
                    if (row.Count == 0)
                    {
                        Placeholder();
                        continue;
                    }
                    var where = $"{name}, {row[0].Where.Split(',')[0]}";
                    if (row.Count != placeholders)
                    {
                        if (Options.SkipInvalid)
                        {
                            skipped++;
                            Placeholder();
                        }
                        else
                        {
                            FailInPlace(CalcException.Input($"expected {placeholders} values, got {row.Count}"), where);
                        }
                        continue;
                    }
                    if (row.FirstOrDefault(item => item.Value is null) is { Location: not null } bad)
                    {
                        InPlace(bad);
                        continue;
                    }
                    var values = new Queue<string>(row.Select(item => Word(item.Value!.Value)));
                    RunOne(op, typed, [.. template.Select(w => w == "-" ? values.Dequeue() : w)], flags, where);
                }
            }
            if (passedMissing > 0)
            {
                Note($"{passedMissing} missing value{(passedMissing == 1 ? "" : "s")} (NA, ., empty) gave NA");
            }
            if (skipped > 0)
            {
                Note($"{skipped} value{(skipped == 1 ? "" : "s")} that {(skipped == 1 ? "was missing or isn't a number" : "were missing or aren't numbers")} gave NA (--skip-invalid)");
            }
        }
        finally
        {
            if (owned)
            {
                reader.Dispose();
            }
        }
    }

    private void RunOne(Operation op, string typed, List<string> words, IReadOnlyDictionary<string, string?> flags, string where)
    {
        // Per-item errors continue with the next item: catch through FpGuard (see there).
        Ctx.NextRecord();
        FpGuard.Run(() =>
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            Value result;
            try
            {
                result = Invoke(op, words, flags, typed);
            }
            finally
            {
                Ctx.ChargeTime(System.Diagnostics.Stopwatch.GetElapsedTime(started));
            }
            Print(result);
        }, e => FailInPlace(e, where), e => e is CalcException);
    }

    // ------------------------------------------------------------ expressions and scripts

    /// <summary>
    /// Runs one line of a script or the interactive mode: an operation ("sqrt 2", "fib --sequence 10") or expression
    /// statements ("r = 3; pi * r^2"). Returns the value to print, or null for a line that only assigns.
    /// </summary>
    public Value? RunLine(string line, bool printAssignments)
    {
        // Longer than any expression may be: refused before it is split into words, which took 24–33 times the
        // line's size in memory (a 60 MB line used 2 GB; R6-SEC-4).
        if (line.Length > Limits.ExpressionLength)
        {
            throw CalcException.Usage($"The line is longer than {Limits.Show(Limits.ExpressionLength)} characters");
        }
        var words = Words.Split(line);
        if (words.Count > 0 && !LooksLikeExpression(words, Ctx) && Registry.Find(words[0]) is { } op)
        {
            var parsed = Args.Parse(words.Skip(1).ToList());
            if (parsed.Options.AnySet())
            {
                throw CalcException.Usage("Global options such as -p or -o go on the calcx command line, not inside a script");
            }
            if (parsed.Positionals.Contains("-"))
            {
                throw CalcException.Usage("'-' (piped input) can't be used inside a script");
            }
            // Charged whether it succeeds or fails: a factoring that gives up after a second cost nothing (R6-SEC-1).
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                return Invoke(op, parsed.Positionals, ResolveFlags(op, parsed.OperationFlags), words[0]);
            }
            finally
            {
                Ctx.ChargeTime(System.Diagnostics.Stopwatch.GetElapsedTime(started));
            }
        }
        var statements = Parser.ParseProgram(line, Ctx);
        var value = Evaluator.Run(statements, Ctx, earlier =>
        {
            Print(earlier);
            SetAnswer(earlier);
        });
        return statements[^1] is AssignStatement or FunctionStatement && !printAssignments ? null : value;
    }

    public void SetAnswer(Value value)
    {
        if (value is IntegerValue i)
        {
            Ctx.Variables["ans"] = Number.Of(i.N);
        }
        else if (Core.Format.ToDouble(value) is { } x)
        {
            Ctx.Variables["ans"] = x;
        }
    }

    /// <summary>
    /// Evaluates a script line by line as it arrives, printing one result per line. A line that ends mid-expression
    /// (after an operator or comma, or inside parentheses) continues on the next, as in one argument; a line that
    /// starts with an operator is refused, since its result would silently replace the line above's
    /// (a = 1 / + 2 left a at 1; R5-AERO-3, R5-PU-5).
    /// </summary>
    public void RunScript(TextReader reader, string name)
    {
        var lineNumber = 0;
        var previousStatement = false;
        while (reader.ReadLine() is { } text)
        {
            lineNumber++;
            Ctx.NextRecord();
            var line = text.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }
            // Over-long lines are refused before anything splits them (a line starting with an operator was split
            // into words first, 1.3 GB for 60 MB; R7-SEC-2).
            if (line.Length > Limits.ExpressionLength)
            {
                FailInPlace(CalcException.Usage($"The line is longer than {Limits.Show(Limits.ExpressionLength)} characters"), $"{name}, line {lineNumber}");
                previousStatement = true;
                continue;
            }
            var first = lineNumber;
            if (previousStatement && Lexer.ContinuesLine(line) && !LooksLikeOperationLine(line))
            {
                FailInPlace(CalcException.Usage($"the line starts with '{line[0]}', as if it continued an earlier line; a script runs each line as it is read, so it can't",
                    line[0] is '+' or '-'
                        ? "To continue a line, end it with the operator (total = 100 +) or open a parenthesis; for a signed number, leave out the space (-5)."
                        : "To continue a line, end it with the operator (total = 100 *) or open a parenthesis."),
                    $"{name}, line {lineNumber}");
                continue;
            }
            // Joining is linear: each added line is checked on its own (its parentheses and last token), never the
            // whole joined text again, which was cubic (R6-SEC-2). It stops at the expression length limit, and
            // every line read is charged to the run.
            if (Lexer.EndsIncomplete(line) && !LooksLikeOperationLine(line))
            {
                var joined = new StringBuilder(line);
                var depth = Lexer.ParenDepth(line);
                var open = true;
                while (open && joined.Length <= Limits.ExpressionLength && reader.ReadLine() is { } more)
                {
                    lineNumber++;
                    Ctx.ChargeRun(1 + more.Length / 8);
                    var next = more.Trim();
                    if (next.Length == 0 || next.StartsWith('#'))
                    {
                        continue;
                    }
                    joined.Append('\n').Append(next);
                    depth += Lexer.ParenDepth(next);
                    open = depth > 0 || Lexer.EndsIncomplete(next);
                }
                line = joined.ToString();
            }
            previousStatement = true;
            var at = first == lineNumber ? $"{name}, line {lineNumber}" : $"{name}, lines {first}–{lineNumber}";
            try
            {
                if (RunLine(line, false) is { } value)
                {
                    Print(value);
                    SetAnswer(value);
                }
            }
            catch (Exception e) when (e is CalcException or OutOfMemoryException or InsufficientExecutionStackException)
            {
                var assignment = System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*[A-Za-z_]\w*\s*(\([^)]*\))?\s*=(?!=)");
                if (assignment)
                {
                    Fail(e, at);
                }
                else
                {
                    FailInPlace(e, at);
                }
                // A failed assignment would leave later lines using a stale or default value: stop here.
                if (assignment)
                {
                    Io.Err($"calcx: stopped at {at}: the lines after it may depend on this assignment\n");
                    return;
                }
            }
        }
    }

    /// <summary>A script line that is an operation call (sqrt 16, convert 5 km mi), not an expression.</summary>
    private bool LooksLikeOperationLine(string line)
    {
        var words = Words.Split(line);
        return words.Count > 0 && !LooksLikeExpression(words, Ctx) && Registry.Find(words[0]) is not null;
    }

    /// <summary>Whether words such as ["x", "=", "5"] or ["pi", "/", "2"] form an expression rather than an operation call.</summary>
    public static bool LooksLikeExpression(IReadOnlyList<string> words, Context ctx)
    {
        var first = words[0];
        if (!IsName(first))
        {
            return true;
        }
        if (words.Count > 1 && words[1] == "-" && Registry.Find(first) is not null)
        {
            return false; // calcx convert - F C: '-' is the input placeholder
        }
        if (Functions.Constants.ContainsKey(first) || ctx.Variables.ContainsKey(first) || (Functions.IsFunction(first) && Registry.Find(first) is null))
        {
            return true;
        }
        if (words.Count < 2)
        {
            return false;
        }
        var second = words[1];
        string[] operators = ["**", "==", "!=", "<=", ">=", "&&", "||", "<<", ">>", "-", "+", "*", "/", "^", "%", "=", "<", ">", "&", "|", "!"];
        return operators.Contains(second) || "*/^%=<>&|".Contains(second[0], StringComparison.Ordinal);
    }

    public static bool IsName(string s) =>
        s.Length > 0 && (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-');
}
