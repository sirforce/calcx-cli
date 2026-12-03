using System.Globalization;
using System.Text.Json;
using CalcX.Core;
using CalcX.Expressions;
using CalcX.Input;

namespace CalcX.Cli;

/// <summary>
/// calcx map "&lt;expression&gt;": evaluates an expression once per input record, awk-style (see Help: map).
/// Output stays aligned with input: a record that fails prints NA (null in JSON) as well as an error.
/// </summary>
public sealed partial class Session
{
    /// <summary>
    /// A record: its names (positional x1, x2, … included) and a way to get the value for the name at an index,
    /// parsed only when the expression uses it, so a 10,000-column header doesn't cost 10,000 parses a row.
    /// </summary>
    private sealed record MapRecord(IReadOnlyList<string> Names, Func<int, InputItem> Value, string Where, bool Blank = false)
    {
        public MapRecord(IReadOnlyList<string> names, IReadOnlyList<InputItem> values, string where) : this(names, i => values[i], where)
        {
        }
    }

    public void RunMap(IReadOnlyList<string> words)
    {
        if (words.Count == 0)
        {
            throw CalcException.Usage("Usage: calcx map \"<expression>\" [-i file]", "Example: seq 5 | calcx map \"x * 1.5\"");
        }
        if (words.Count > 1)
        {
            // Joining "x" "x+1" would read as x·x + 1: refuse rather than guess.
            throw CalcException.Usage(
                $"map takes one expression, got {words.Count} arguments",
                "Quote the whole expression: calcx map \"x * 2 + 1\". For several results per record, run map once for each.");
        }
        if (Options.File is not null)
        {
            throw CalcException.Usage("map reads records from --input or stdin; it can't be combined with --file");
        }
        var expression = words[0];
        string source;
        if (Options.Input is { } input)
        {
            source = input;
        }
        else if (!Io.StdinIsTerminal)
        {
            source = "-";
        }
        else
        {
            throw CalcException.Usage("map evaluates an expression for each input record, but there is no input", "Pipe data in, or give a file: calcx map \"qty * price\" -i sales.csv");
        }
        _mapping = true;
        var (reader, name, owned) = OpenInput(source);
        try
        {
            var opts = InputOptionsFor(source);
            NumberReader.RequireHeaderApplies(opts);
            var format = opts.Format ?? InputFormat.Text;
            var records = format switch
            {
                InputFormat.Csv => MapCsv(reader, name, opts, ','),
                InputFormat.Tsv => MapCsv(reader, name, opts, '\t'),
                InputFormat.Json => MapJson(reader, name, opts),
                InputFormat.Jsonl => MapJsonLines(reader, name, opts),
                _ => MapText(reader, opts),
            };
            // Parsed once per set of names (once for CSV; once per line width for text), kept for a few sets so
            // input that alternates widths doesn't re-parse every record.
            var parses = new Dictionary<string, Plan>(StringComparer.Ordinal);
            var checkedNames = false;
            var count = 0;
            IReadOnlyList<string>? lastNames = null;
            Plan? lastPlan = null;
            foreach (var record in records)
            {
                Ctx.NextRecord();
                if (++count > Limits.InputValues)
                {
                    throw CalcException.Limit($"{name} has more than {Limits.Show(Limits.InputValues)} records");
                }
                if (record.Blank)
                {
                    // A blank or comment line: NA keeps one output line per input line (paste, awk-style).
                    Print(NoneValue.Instance); // under --check, NA isn't true
                    continue;
                }
                // CSV records share one names list: reuse its plan without joining or hashing 60,000 names per
                // record (R5-SEC-4).
                Plan? plan = ReferenceEquals(record.Names, lastNames) ? lastPlan : null;
                var key = plan is null ? string.Join('\u0001', record.Names) : "";
                if (plan is null && !parses.TryGetValue(key, out plan))
                {
                    // Parsing is work too: text whose widths cycle through more sets than the cache keeps re-parsed a
                    // 10,000-character program on every record, uncharged (R5-SEC-7).
                    // Charged by the time it takes, which a per-character rate underestimated for programs full of
                    // newlines (R5-SEC-7, R6-SEC-3).
                    var started = System.Diagnostics.Stopwatch.GetTimestamp();
                    try
                    {
                        plan = MakePlan(expression, record.Names);
                    }
                    finally
                    {
                        Ctx.ChargeTime(System.Diagnostics.Stopwatch.GetElapsedTime(started));
                    }
                    if (!checkedNames)
                    {
                        // Unknown names: one usage error before any output. (A later JSON record that lacks a field
                        // the first one had is a missing value for that record.)
                        CheckNames(plan, record.Names, format, name);
                        checkedNames = true;
                    }
                    if (parses.Count >= 64)
                    {
                        parses.Clear();
                    }
                    parses[key] = plan;
                }
                (lastNames, lastPlan) = (record.Names, plan);
                var current = plan;
                var printed = false;
                FpGuard.Run(
                    () =>
                    {
                        var value = Evaluate(current, record, opts.SkipInvalid);
                        printed = true;
                        Print(value);
                    },
                    e =>
                    {
                        Fail(e, $"{name}, {record.Where}");
                        if (!printed && Mode != OutputMode.Json && !Options.Check)
                        {
                            Print(NoneValue.Instance); // NA keeps one output line per record
                        }
                    },
                    e => e is CalcException);
            }
            if (_missingRecords > 0)
            {
                Note($"{_missingRecords} record{(_missingRecords == 1 ? " had a missing value and gave" : "s had missing values and gave")} NA");
            }
            if (count == 0 && Options.Check)
            {
                throw CalcException.Usage("Nothing to check: the input has no records");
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

    /// <summary>
    /// A parsed map program for one set of names: its statements, the column names it reads (and where each is in
    /// the record), and the names it uses that nothing defines.
    /// </summary>
    private sealed record Plan(List<Statement> Statements, List<(string Name, int Index)> Columns, List<string> Unknown);

    private Plan MakePlan(string expression, IReadOnlyList<string> names)
    {
        var statements = Parser.ParseProgram(expression, Ctx, names);
        if (statements[^1] is not ExpressionStatement)
        {
            throw CalcException.Usage("map's expression must end with the value to compute", "Example: calcx map \"q = 0.5 * rho * v^2; q / 1000\" -i flight.csv");
        }
        // Names the program defines (variables it assigns, functions and their parameters) aren't columns. Every
        // other name it mentions is read from the record when the record has it: a column named pi or e hides the
        // constant, as its note says.
        var defined = new HashSet<string>(StringComparer.Ordinal);
        var mentioned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case AssignStatement a:
                    mentioned.UnionWith(NamesIn(a.Expression).Where(n => !defined.Contains(n)));
                    defined.Add(a.Name);
                    break;
                case FunctionStatement f:
                    if (names.Contains(f.Name))
                    {
                        throw CalcException.Usage($"map: '{f.Name}' is a column; choose another name for the function");
                    }
                    mentioned.UnionWith(NamesIn((Node)f.Body).Where(n => !f.Parameters.Contains(n) && !defined.Contains(n)));
                    defined.Add(f.Name);
                    break;
                case ExpressionStatement e:
                    mentioned.UnionWith(NamesIn(e.Expression).Where(n => !defined.Contains(n)));
                    break;
            }
        }
        foreach (var noted in mentioned.Where(_mapNotes.ContainsKey).ToList())
        {
            Note(_mapNotes[noted]);
            _mapNotes.Remove(noted);
        }
        // A name an earlier record supplied but this one lacks (a JSON field) is a missing value, never the
        // previous record's value left in the variable.
        var columns = mentioned.Where(n => names.Contains(n) || _fromRecords.Contains(n)).Select(n => (n, IndexOf(names, n))).ToList();
        _fromRecords.UnionWith(columns.Select(c => c.n));
        // (In the order they appear: the error named q for p*q, the last unknown name; R7-CLI-8.)
        var unknown = mentioned.Where(n => !names.Contains(n) && !_fromRecords.Contains(n) && !Ctx.Variables.ContainsKey(n) && !Functions.Constants.ContainsKey(n) && n is not ("true" or "false"))
            .OrderBy(n => System.Text.RegularExpressions.Regex.Match(expression, $@"\b{System.Text.RegularExpressions.Regex.Escape(n)}\b") is { Success: true } m ? m.Index : int.MaxValue).ToList();
        return new Plan(statements, columns, unknown);
    }

    /// <summary>Names the program uses that no record can supply: one usage error, before any output.</summary>
    private void CheckNames(Plan plan, IReadOnlyList<string> names, InputFormat format, string source)
    {
        var unknown = plan.Unknown;
        if (unknown.Count == 0)
        {
            return;
        }
        // Duplicated names are listed too, marked (with two T_in columns the list said "(none)"; R5-ENG-8).
        var available = Core.Format.Elide(string.Join(", ", names.Where(n => !IsPositional(n)).Select(n => n[0] == '\0' ? $"{n[1..]} (several columns)" : n)
            .Distinct().DefaultIfEmpty("(none)")), 300);
        throw format switch
        {
            InputFormat.Csv or InputFormat.Tsv => CalcException.Usage($"map: unknown name '{unknown[0]}'", $"The columns are: {available} (and x1, x2, … by position)."),
            InputFormat.Json or InputFormat.Jsonl => CalcException.Usage($"map: unknown name '{unknown[0]}'", $"The fields in the first record are: {available} (and x1, x2, … in order). Choose fields with --field a,b."),
            _ => CalcException.Usage(
                $"map: unknown name '{unknown[0]}'",
                "Text input gives x (the first value) and x1, x2, …, and with --header line 1's names" + (Options.Column is null
                    ? ". For CSV with a header, add --input-format csv; for JSON Lines, --input-format jsonl."
                    : "; --column chooses which values those are.")),
        };
    }

    private static bool IsPositional(string n) => n == "x" || (n.Length > 1 && n[0] == 'x' && n[1..].All(char.IsAsciiDigit));

    /// <summary>Every plain name in an expression (constants and variables included).</summary>
    private static HashSet<string> NamesIn(Node root)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<Node>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            switch (stack.Pop())
            {
                case NameNode n:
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
                    a.Arguments.ToList().ForEach(stack.Push);
                    break;
            }
        }
        return names;
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
        {
            if (names[i] == name)
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Runs the program for one record: the columns it reads become variables (exact integers stay exact), then
    /// every statement runs, so earlier statements can compute per-record quantities (q = 0.5 * rho * v^2; q).
    /// </summary>
    private Value Evaluate(Plan plan, MapRecord record, bool skipInvalid)
    {
        foreach (var (name, index) in plan.Columns)
        {
            var item = index < 0 ? new InputItem(null, null, record.Where) : record.Value(index);
            if (item.Value is { } n)
            {
                Ctx.Variables[name] = n;
            }
            else if (skipInvalid && !NumberReader.IsCommaNumber(item.Raw))
            {
                return NoneValue.Instance; // --skip-invalid: NA for a missing or non-numeric value, without an error
            }
            else if (item.IsMissing && Options.Strict)
            {
                throw CalcException.Input($"--strict: '{name}' is missing", "Pass --skip-invalid to give NA for missing values (said, not assumed).");
            }
            else if (item.IsMissing)
            {
                // A missing value gives NA, as in the per-number operations (calcx sqrt | calcx map … failed on sqrt's
                // own NA; R7-CLI-2, R7-PHARMA-6). Text that isn't a number is still an error.
                _missingRecords++;
                return NoneValue.Instance;
            }
            else
            {
                throw item.IsMissing
                    ? CalcException.Input($"'{name}' is missing", "Pass --skip-invalid to give NA for missing and non-numeric values.")
                    : CalcException.Input($"'{name}' is '{Core.Format.Elide(item.Raw ?? "", 40)}', not a number",
                        System.Text.RegularExpressions.Regex.IsMatch(item.Raw ?? "", @"^[+-]?\d+,\d+$")
                            ? "A decimal comma isn't supported: convert the file with tr ',' '.' (after choosing --delimiter ';' if needed)."
                            : "Pass --skip-invalid to give NA for such values.");
            }
        }
        return Evaluator.Run(plan.Statements, Ctx);
    }

    private static readonly Dictionary<int, IReadOnlyList<string>> PositionalNames = [];

    private static IReadOnlyList<string> Positional(int count)
    {
        // Cached per width (so the expression is parsed once per width), but only for ordinary widths: a line of
        // millions of values gets its own list rather than a permanent one.
        if (count > 256)
        {
            return [.. Enumerable.Range(1, count).Select(i => $"x{i}"), "x"];
        }
        lock (PositionalNames)
        {
            if (!PositionalNames.TryGetValue(count, out var names))
            {
                names = [.. Enumerable.Range(1, count).Select(i => $"x{i}"), "x"]; // x is the first value again
                PositionalNames[count] = names;
            }
            return names;
        }
    }

    private static IEnumerable<MapRecord> MapText(TextReader reader, InputOptions opts)
    {
        // Values that aren't numbers become per-record errors only if the expression uses them. --column picks
        // fields by number; blank and comment lines come through as empty rows, to keep output aligned.
        // With a header line (--header, or all text with --column), its names are bound too, as for CSV
        // (map 'p*q' --header on whitespace text said "unknown name"; R7-CLI-8).
        List<string>? headerNames = null;
        var lenient = new InputOptions
        {
            Delimiter = opts.Delimiter,
            Column = opts.Column,
            SkipInvalid = true,
            KeepBlankLines = true,
            Note = opts.Note,
            Header = opts.Header,
            Strict = opts.Strict,
            OnHeader = cells => headerNames = [.. cells.Select((c, i) => NumberReader.Identifier(c, i))],
        };
        var named = new Dictionary<int, IReadOnlyList<string>>();
        foreach (var row in NumberReader.ReadRows(reader, "input", lenient))
        {
            if (row.Count == 0)
            {
                yield return new MapRecord([], _ => default, "", Blank: true);
                continue;
            }
            var values = new List<InputItem>(row) { row[0] };
            if (headerNames is { Count: > 0 } header && opts.Column is null)
            {
                if (!named.TryGetValue(row.Count, out var names))
                {
                    names = [.. header.Take(row.Count).Where(n => !n.StartsWith('x') || !int.TryParse(n[1..], out _)), .. Positional(row.Count)];
                    named[row.Count] = names;
                }
                var withNames = new List<InputItem>(row.Take(names.Count - row.Count - 1).Concat(values));
                yield return new MapRecord(names, withNames, row[0].Where.Split(',')[0]);
                continue;
            }
            yield return new MapRecord(Positional(row.Count), values, row[0].Where.Split(',')[0]);
        }
    }

    /// <summary>
    /// The names a header gives, with notes for names that hide a constant or a position name. Duplicates are
    /// left unbound (they're an error only if the expression uses them).
    /// </summary>
    /// <summary>Names that map has bound from records (columns, fields).</summary>
    private readonly HashSet<string> _fromRecords = new(StringComparer.Ordinal);

    /// <summary>Notes about names, shown only if the expression uses the name (a hidden constant, a duplicate).</summary>
    private readonly Dictionary<string, string> _mapNotes = new(StringComparer.Ordinal);

    private int _missingRecords;

    private List<string> HeaderNames(IReadOnlyList<string> headers, IReadOnlyList<int> columns)
    {
        var names = columns.Select(c => NumberReader.Identifier(headers[c], c)).ToList();
        var duplicates = names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        for (var i = 0; i < names.Count; i++)
        {
            var header = headers[columns[i]].Trim();
            if (duplicates.Contains(names[i]))
            {
                _mapNotes[names[i]] = $"in map, several columns are named {names[i]}; use x1, x2, … for them";
                names[i] = "\u0000" + names[i]; // can't be written in an expression
            }
            // (A column named x that is the first column, or x2 that is the second, hides nothing.)
            else if (header.Length > 0 && NumberReader.Identifier(header, -1) == names[i]
                && (Functions.Constants.ContainsKey(names[i]) || (IsPositional(names[i]) && names[i] != (i == 0 ? "x" : "") && names[i] != $"x{i + 1}")))
            {
                _mapNotes[names[i]] = $"in map, the column '{header}' is the name {names[i]}, hiding the {(IsPositional(names[i]) ? "position name" : "constant")} {names[i]}";
            }
        }
        return names;
    }

    private IEnumerable<MapRecord> MapCsv(TextReader reader, string source, InputOptions opts, char defaultSeparator)
    {
        var separator = opts.Delimiter is { Length: 1 } d ? d[0] : defaultSeparator;
        if (opts.Delimiter is null && defaultSeparator == ',')
        {
            (reader, separator) = NumberReader.SniffSeparator(reader, ',', source, opts.Note);
        }
        using var rows = NumberReader.CsvRows(reader, separator, keepBlank: true).GetEnumerator();
        if (!NumberReader.SkipComments(rows, out var leadingComments))
        {
            yield break;
        }
        if (leadingComments > 0)
        {
            opts.Note?.Invoke(NumberReader.LeadingCommentNote(source, leadingComments));
        }
        var header = rows.Current;
        if (opts.Strict && opts.Header is null)
        {
            throw NumberReader.StrictHeader(source, header);
        }
        // (Not read ahead when --no-header settles it: a tail -f of a header-less CSV printed nothing until row 2.
        // With --header the units-row check still looks at row 2.)
        var second = opts.Header != false && rows.MoveNext() ? rows.Current : null;
        var reason = NumberReader.HeaderReason(header, opts.Column, second, opts.Header, piped: source == "stdin", separator: separator);
        if (reason == "ambiguous")
        {
            throw NumberReader.AmbiguousHeader(source, header);
        }
        var hasHeader = reason is not null;
        if (reason == "types")
        {
            opts.Note?.Invoke(NumberReader.HeaderNote(source, header));
        }
        else if (NumberReader.DataNote(source, header, reason, opts.Header) is { } dataNote)
        {
            opts.Note?.Invoke(dataNote);
        }
        var width = header.Count;
        // --column a,b binds only those columns (by header name, expression name, or number).
        IReadOnlyList<int> columns = opts.Column is { } spec
            ? NumberReader.SelectColumns(spec, header, hasHeader, source)
            : [.. Enumerable.Range(0, width)];
        var names = hasHeader ? HeaderNames(header, columns) : [.. columns.Select((_, i) => $"x{i + 1}")];
        var positionals = new List<(string Name, int Index)>();
        var taken = names.ToHashSet(StringComparer.Ordinal); // a set: a 50,000-column header was quadratic with List.Contains
        for (var i = 0; i < columns.Count; i++)
        {
            if (!taken.Contains($"x{i + 1}"))
            {
                positionals.Add(($"x{i + 1}", i));
            }
        }
        if (columns.Count > 0 && !taken.Contains("x"))
        {
            positionals.Add(("x", 0)); // x is the first column, as it is the first value for text
        }
        names.AddRange(positionals.Select(p => p.Name));
        IReadOnlyList<string> fixedNames = names;
        var afterHeader = hasHeader ? NumberReader.AfterHeader(rows, second, source, opts.Note) : null;
        IEnumerable<List<string>> Remaining()
        {
            if (!hasHeader)
            {
                yield return header;
                if (second is not null)
                {
                    yield return second;
                }
            }
            else
            {
                foreach (var row in afterHeader!)
                {
                    yield return row;
                }
            }
            while (rows.MoveNext())
            {
                yield return rows.Current;
            }
        }
        var unitsRow = afterHeader is not null && second is not null && (afterHeader.Count == 0 || !ReferenceEquals(afterHeader.Peek(), second));
        var rowNumber = hasHeader ? (unitsRow ? 2 : 1) : 0;
        foreach (var row in Remaining())
        {
            rowNumber++;
            if (row.Count == 0 || NumberReader.IsComment(row))
            {
                // A blank or comment row: NA in its place, as for text (CSV had dropped blank rows; R5-PHARMA-5).
                yield return new MapRecord([], _ => default, "", Blank: true);
                continue;
            }
            NumberReader.CheckRowWidth(row, header, hasHeader, rowNumber, source, separator);
            var location = $"row {rowNumber}, column ";
            var cells = row;
            InputItem Cell(int i)
            {
                // Names after the columns are x1, x2, …: the same columns by position.
                var c = columns[i < columns.Count ? i : positionals[i - columns.Count].Index];
                var cell = c < cells.Count ? cells[c] : "";
                return string.IsNullOrWhiteSpace(cell) || NumberReader.IsMissingToken(cell)
                    ? new InputItem(null, null, location, c + 1)
                    : NumberReader.ParseToken(cell, data: true) is { } n ? new InputItem(n, null, location, c + 1) : new InputItem(null, cell, location, c + 1);
            }
            yield return new MapRecord(fixedNames, Cell, $"row {rowNumber}");
        }
    }

    private static MapRecord JsonRecord(JsonElement element, string where, InputOptions opts)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw CalcException.Input($"{where}: map needs JSON objects, so each value has a name");
        }
        var names = new List<string>();
        var values = new List<InputItem>();
        if (opts.Field is { } spec)
        {
            foreach (var path in spec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                var current = element;
                var found = true;
                foreach (var key in path.Split('.'))
                {
                    if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(key, out current))
                    {
                        found = false;
                        break;
                    }
                }
                names.Add(NumberReader.Identifier(path.Split('.')[^1], names.Count));
                values.Add(found ? JsonItem(current, where) : new InputItem(null, null, where));
            }
        }
        else
        {
            foreach (var property in element.EnumerateObject().Where(p => p.Value.ValueKind is JsonValueKind.Number or JsonValueKind.Null or JsonValueKind.String))
            {
                names.Add(NumberReader.Identifier(property.Name, names.Count));
                values.Add(JsonItem(property.Value, where));
            }
        }
        var count = names.Count;
        var taken = names.ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < count; i++)
        {
            if (taken.Add($"x{i + 1}"))
            {
                names.Add($"x{i + 1}");
                values.Add(values[i]);
            }
        }
        if (count > 0 && !taken.Contains("x"))
        {
            names.Add("x");
            values.Add(values[0]);
        }
        return new MapRecord(names, values, where);
    }

    private static InputItem JsonItem(JsonElement e, string where) => e.ValueKind switch
    {
        JsonValueKind.Number when NumberReader.ParseToken(e.GetRawText(), data: true) is { } n => new InputItem(n, null, where),
        JsonValueKind.String when NumberReader.ParseToken(e.GetString()!, data: true) is { } s => new InputItem(s, null, where),
        JsonValueKind.Null => new InputItem(null, null, where),
        JsonValueKind.String when NumberReader.IsMissingToken(e.GetString()) => new InputItem(null, null, where),
        JsonValueKind.String => new InputItem(null, e.GetString(), where),
        _ => new InputItem(null, e.GetRawText(), where),
    };

    private static IEnumerable<MapRecord> MapJsonLines(TextReader reader, string name, InputOptions opts)
    {
        var lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 64 });
            }
            catch (JsonException)
            {
                throw CalcException.Input($"{name}: line {lineNumber} is not valid JSON");
            }
            using (document)
            {
                yield return JsonRecord(document.RootElement, $"line {lineNumber.ToString(CultureInfo.InvariantCulture)}", opts);
            }
        }
    }

    private static IEnumerable<MapRecord> MapJson(TextReader reader, string name, InputOptions opts)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(reader.ReadToEnd(), new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException e)
        {
            throw CalcException.Input($"{name} is not valid JSON: {e.Message}");
        }
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw CalcException.Input($"{name}: map needs a JSON array of objects, or JSON Lines");
            }
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                yield return JsonRecord(element, $"index {index++}", opts);
            }
        }
    }
}
