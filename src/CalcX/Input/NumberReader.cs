using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using CalcX.Core;

namespace CalcX.Input;

public enum InputFormat
{
    Text,
    Csv,
    Tsv,
    Json,
    Jsonl,
}

public sealed class InputOptions
{
    public InputFormat? Format { get; set; }

    /// <summary>CSV/TSV columns: header names or 1-based numbers, comma-separated for several.</summary>
    public string? Column { get; set; }

    /// <summary>JSON fields for arrays of objects (dots reach into nested objects), comma-separated for several.</summary>
    public string? Field { get; set; }

    /// <summary>Separator for text or CSV input. Text default: any whitespace.</summary>
    public string? Delimiter { get; set; }

    /// <summary>Skip values that aren't numbers instead of failing.</summary>
    public bool SkipInvalid { get; set; }

    /// <summary>Text input: yield an empty record for each blank or comment line (map keeps one output line per line).</summary>
    public bool KeepBlankLines { get; set; }

    /// <summary>Text input: called with the header line's cells when one is read (map binds their names).</summary>
    public Action<IReadOnlyList<string>>? OnHeader { get; set; }

    /// <summary>--header (true) or --no-header (false): whether the first row is a header, instead of the guess.</summary>
    public bool? Header { get; set; }

    /// <summary>Where the reader reports how it read the input (a header it recognised); shown unless -q.</summary>
    public Action<string>? Note { get; set; }

    /// <summary>
    /// --strict: nothing about the input's layout is guessed. A CSV or TSV needs --header or --no-header (text too, when
    /// its first line is all names or --column is given), and every reading that would be a note (a units row, a comment
    /// row, a delimiter found by looking) is refused instead (the caller's Note throws).
    /// </summary>
    public bool Strict { get; set; }
}

/// <summary>
/// One value read from input: a number, a missing value (empty cell, null), or text that isn't a number. Its
/// location is a prefix shared by a line or row ("line 3, item ") and an ordinal, formatted only when an error
/// needs it: building a string per value cost gigabytes on a large single-line input.
/// </summary>
public readonly record struct InputItem(Number? Value, string? Raw, string Location, int Ordinal = -1)
{
    public string Where => Ordinal < 0 ? Location : Location + Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public bool IsMissing => Value is null && Raw is null;

    public bool IsInvalid => Value is null && Raw is not null;
}

/// <summary>
/// Reads numbers from text, CSV/TSV, JSON and JSON Lines, as a stream of records. Input is data, never code: values
/// are parsed with a strict, hand-written number grammar (no regular expressions, no expression evaluation), and
/// every count is enforced while reading. Missing values (empty CSV cells, JSON nulls, short rows) and values that
/// aren't numbers are reported as such, so callers can count them rather than silently dropping them.
/// </summary>
public static class NumberReader
{
    public static InputFormat DetectFormat(string path)
    {
        var lower = path.ToLowerInvariant();
        return lower switch
        {
            _ when lower.EndsWith(".csv", StringComparison.Ordinal) => InputFormat.Csv,
            _ when lower.EndsWith(".tsv", StringComparison.Ordinal) || lower.EndsWith(".tab", StringComparison.Ordinal) => InputFormat.Tsv,
            _ when lower.EndsWith(".json", StringComparison.Ordinal) => InputFormat.Json,
            _ when lower.EndsWith(".jsonl", StringComparison.Ordinal) || lower.EndsWith(".ndjson", StringComparison.Ordinal) => InputFormat.Jsonl,
            _ => InputFormat.Text,
        };
    }

    /// <summary>
    /// Strictly parses one numeric token. Data (CSV, JSON) accepts plain decimals only: 42, -3.5, .25, 1e3. Text
    /// input also accepts 0x1F, 0b101 and 0o17 (as found in logs). "12abc", "1,5" and "" are not numbers. Integer
    /// tokens keep their exact value.
    /// </summary>
    public static Number? ParseToken(ReadOnlySpan<char> token, bool data = false)
    {
        token = token.Trim();
        if (token.Length == 0 || token.Length > Limits.TokenLength)
        {
            return null;
        }
        var negative = token[0] == '-';
        if (token[0] is '-' or '+')
        {
            token = token[1..];
        }
        if (!data && token.Length > 2 && token[0] == '0' && token[1] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O')
        {
            var radix = token[1] is 'x' or 'X' ? 16 : token[1] is 'b' or 'B' ? 2 : 8;
            if (Integers.FromBase(token[2..].ToString(), radix) is not { } n)
            {
                return null;
            }
            return Number.Of(negative ? -n : n);
        }
        // Decimal: digits [. digits] [e [+-] digits].
        var i = 0;
        var intDigits = 0;
        var fracDigits = 0;
        while (i < token.Length && char.IsAsciiDigit(token[i]))
        {
            intDigits++;
            i++;
        }
        var isInteger = true;
        if (i < token.Length && token[i] == '.')
        {
            isInteger = false;
            i++;
            while (i < token.Length && char.IsAsciiDigit(token[i]))
            {
                fracDigits++;
                i++;
            }
        }
        if (intDigits + fracDigits == 0)
        {
            return null;
        }
        if (i < token.Length && token[i] is 'e' or 'E')
        {
            isInteger = false;
            i++;
            if (i < token.Length && token[i] is '+' or '-')
            {
                i++;
            }
            var start = i;
            while (i < token.Length && char.IsAsciiDigit(token[i]))
            {
                i++;
            }
            if (i == start)
            {
                return null;
            }
        }
        if (i != token.Length)
        {
            return null;
        }
        var text = token.ToString();
        if (isInteger)
        {
            var n = BigInteger.Parse(text, CultureInfo.InvariantCulture);
            return Number.Of(negative ? -n : n);
        }
        var value = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
        return double.IsFinite(value) ? new Number(negative ? -value : value) : null;
    }

    /// <summary>Counts values and enforces the count limit.</summary>
    private sealed class Counter(string name)
    {
        private int _count;

        public void Add(int n)
        {
            _count += n;
            if (_count > Limits.InputValues)
            {
                throw CalcException.Limit($"{name} has more than {Limits.Show(Limits.InputValues)} values");
            }
        }
    }

    /// <summary>
    /// Data-file spellings of a missing value: NA (R), . (SAS), N/A. They count as missing, like an empty cell,
    /// not as invalid (which needs --skip-invalid and lumps them with BLQ).
    /// </summary>
    public static bool IsMissingToken(ReadOnlySpan<char> token)
    {
        token = token.Trim();
        // NA (R), . and .A–.Z (SAS), #N/A (Excel), N/A.
        return token is "NA" or "na" or "." or "N/A" or "n/a" or "#N/A" || (token.Length == 2 && token[0] == '.' && (char.IsAsciiLetterUpper(token[1]) || token[1] == '_'));
    }

    private static InputItem Item(string token, string where, bool data, int ordinal = -1) =>
        IsMissingToken(token) ? new InputItem(null, null, where, ordinal)
        : ParseToken(token, data) is { } n ? new InputItem(n, null, where, ordinal) : new InputItem(null, token, where, ordinal);

    private static InputItem Item(ReadOnlySpan<char> token, string where, bool data, int ordinal) =>
        IsMissingToken(token) ? new InputItem(null, null, where, ordinal)
        : ParseToken(token, data) is { } n ? new InputItem(n, null, where, ordinal) : new InputItem(null, token.ToString(), where, ordinal);

    /// <summary>The records of the input: one per text line, CSV row, or JSON element, with the selected values.</summary>
    public static IEnumerable<IReadOnlyList<InputItem>> ReadRows(TextReader reader, string name, InputOptions opts)
    {
        var counter = new Counter(name);
        RequireHeaderApplies(opts);
        if (opts.Format == InputFormat.Csv && opts.Delimiter is null)
        {
            (reader, var separator) = SniffSeparator(reader, ',', name, opts.Note);
            opts.Delimiter = separator.ToString();
        }
        var rows = (opts.Format ?? InputFormat.Text) switch
        {
            InputFormat.Csv => Csv(reader, name, opts, opts.Delimiter ?? ","),
            InputFormat.Tsv => Csv(reader, name, opts, opts.Delimiter ?? "\t"),
            InputFormat.Json => Json(reader, name, opts),
            InputFormat.Jsonl => JsonLines(reader, name, opts),
            _ => Text(reader, opts),
        };
        // A --field that no record has is a typo, not a column of missing values that sums to 0 (R5-CLI-5).
        var fields = opts.Format is InputFormat.Json or InputFormat.Jsonl ? Fields(opts) : null;
        var seen = fields is null ? null : new bool[fields.Count];
        var records = 0;
        foreach (var row in rows)
        {
            counter.Add(row.Count);
            records++;
            if (seen is not null && row.Count == seen.Length)
            {
                for (var i = 0; i < seen.Length; i++)
                {
                    seen[i] |= row[i].Ordinal != AbsentField;
                }
            }
            yield return row;
        }
        if (seen is not null && records > 0 && Array.IndexOf(seen, false) is var never and >= 0)
        {
            throw CalcException.Usage($"{name}: no record has the field '{string.Join(".", fields![never])}'",
                "Field names are case-sensitive; dots reach into nested objects (--field a.b).");
        }
    }

    // The ordinal of an InputItem for a field the record doesn't have (as opposed to one that is null).
    private const int AbsentField = -2;

    private static IEnumerable<IReadOnlyList<InputItem>> Text(TextReader reader, InputOptions opts)
    {
        // --column with text input picks items by number, or by name from a header line: ps, df and similar print
        // one (PID RSS %CPU …), which failed as "'RSS' is not a number" (R5-PU-1).
        var spec = opts.Column is null ? null : SplitSpec(opts.Column);
        List<int>? columns = null;
        var commentLines = 0;
        var pending = new Queue<(List<InputItem> Row, int Line)>();
        var lineNumber = 0;
        List<InputItem>? NextData(out int at)
        {
            while (reader.ReadLine() is { } line)
            {
                lineNumber++;
                var trimmed = line.Trim();
                // A comment line, but #N/A is Excel's missing value (it vanished as a comment; R5-PHARMA-4).
                if (trimmed.Length == 0 || (trimmed.StartsWith('#') && !IsMissingToken(trimmed)))
                {
                    // Comment lines are left out with a note, as in CSV (they never had one in text; R8-PHARMA-5).
                    if (trimmed.Length > 0 && commentLines++ == 0 && !opts.KeepBlankLines)
                    {
                        opts.Note?.Invoke($"# comment lines are left out (the first is line {lineNumber})");
                    }
                    if (opts.KeepBlankLines)
                    {
                        at = lineNumber;
                        return [];
                    }
                    continue;
                }
                if (trimmed.Contains('\0', StringComparison.Ordinal))
                {
                    throw CalcException.Input("The input looks like a binary file, not text");
                }
                at = lineNumber;
                return opts.Delimiter is null ? Words(trimmed, lineNumber) : Fields(trimmed, opts.Delimiter, lineNumber);
            }
            at = lineNumber;
            return null;
        }
        var decided = spec is null && opts.Header != true;
        var (headerWidth, widthNoted, namedColumns) = (0, false, false);
        var widest = 0;
        while (true)
        {
            List<InputItem>? row;
            int at;
            if (pending.TryDequeue(out var queued))
            {
                (row, at) = queued;
            }
            else if ((row = NextData(out at)) is null)
            {
                // A column that no line has is an error, not a column of missing values summing to 0 (R5-CLI-5).
                // Decided at the end: a short first line (ls -l's "total 24") is one missing value (R6-PU-2).
                if (columns is { Count: > 0 } && widest > 0 && columns.Max() >= widest)
                {
                    throw CalcException.Usage($"No line has a column {columns.Max() + 1}: the widest has {widest} item{(widest == 1 ? "" : "s")}",
                        widest == 1 ? "The lines hold one value each; leave out --column." : null);
                }
                yield break;
            }
            if (!decided && row.Count > 0)
            {
                // The first line with items is a header only if it is all text (PID RSS COMM), or --header says
                // so. Whitespace output from du, uniq -c or wc has names next to numbers (296 2024): text over
                // numbers there is data, and round 5's rule dropped such rows (R6-PU-1).
                decided = true;
                static string Cell(InputItem i) => i.Raw ?? (i.Value is { } n ? (n.Exact?.ToString(CultureInfo.InvariantCulture) ?? Format.Shortest(n.Value)) : "");
                var cells = row.Select(Cell).ToList();
                var allText = cells.All(c => c.Length > 0 && ParseToken(c, data: true) is null && !IsMissingToken(c));
                if (opts.Strict && opts.Header is null && (allText || spec is not null))
                {
                    throw StrictHeader("the input", cells);
                }
                var header = opts.Header ?? (allText || (spec is not null && HeaderReason(cells, opts.Column, null, opts.Header) == "column"));
                if (spec is not null)
                {
                    columns = TextColumns(spec, cells, header, at);
                    namedColumns = header && spec.Any(part => !(part.All(char.IsAsciiDigit) && part.Length is > 0 and < 7));
                }
                if (header)
                {
                    headerWidth = cells.Count;
                    opts.OnHeader?.Invoke(cells);
                    continue;
                }
            }
            widest = Math.Max(widest, row.Count);
            // The first data line has exactly one item more than the header: the rows start with a label the header
            // doesn't name (free's "Mem:"), so names count from the right, as R's read.table does (--column used
            // read the total; R7-PU-1). (Round 6 noted every width mismatch, which was noise on ps, df and
            // netstat, whose extra items come after the named ones; R7-PU-2.)
            if (headerWidth > 0 && !widthNoted && row.Count > 0)
            {
                widthNoted = true;
                if (row.Count == headerWidth + 1 && namedColumns && columns is not null)
                {
                    columns = [.. columns.Select(c => c + 1)];
                    opts.Note?.Invoke($"line {at} has one item more than the header: the names are counted from the right (the first item is a row label)");
                }
            }
            yield return columns is null ? row : [.. columns.Select(c => c < row.Count ? row[c] : new InputItem(null, null, $"line {at}, item ", c + 1))];
        }
    }

    /// <summary>
    /// The items --column picks from text, by number or by name in the header line. A column the first line
    /// doesn't have is an error, not a run of missing values that sums to 0 (R5-CLI-5).
    /// </summary>
    private static List<int> TextColumns(List<string> spec, List<string> first, bool header, int line)
    {
        var columns = new List<int>();
        foreach (var part in spec)
        {
            int index;
            if (part.All(char.IsAsciiDigit) && part.Length is > 0 and < 7 && !(header && int.Parse(part, CultureInfo.InvariantCulture) > first.Count && first.Any(h => SameName(h, part))))
            {
                index = int.Parse(part, CultureInfo.InvariantCulture) - 1;
                if (index < 0)
                {
                    throw CalcException.Usage("--column numbers start at 1");
                }
            }
            else if (!header)
            {
                throw CalcException.Usage($"The input has no header line, so --column takes numbers (got '{part}')",
                    "A header line is one of names over the numbers (PID RSS over 1 2048).");
            }
            else
            {
                var matches = first.Select((h, i) => (h, i)).Where(x => SameName(x.h, part)).Select(x => x.i).ToList();
                if (matches.Count == 0)
                {
                    matches = [.. first.Select((h, i) => (h, i)).Where(x => x.h.Equals(part, StringComparison.OrdinalIgnoreCase)).Select(x => x.i)];
                }
                if (matches.Count == 0)
                {
                    matches = [.. first.Select((h, i) => (Identifier(h, i), i)).Where(x => x.Item1 == part).Select(x => x.i)];
                }
                index = matches.Count switch
                {
                    0 => throw CalcException.Usage($"The input has no column '{part}'",
                        $"Line 1 was read as a header (all text): {Format.Elide(string.Join(", ", first), 300)}. If it is data, pass --no-header and number the columns."),
                    1 => matches[0],
                    _ => throw CalcException.Usage($"The input has {matches.Count} columns named '{part}'; choose one by number ({string.Join(" or ", matches.Select(m => m + 1))})"),
                };
            }
            if (header && index >= first.Count)
            {
                throw CalcException.Usage($"The header (line {line}) has {first.Count} column{(first.Count == 1 ? "" : "s")}, so there is no column {index + 1}");
            }
            columns.Add(index);
        }
        return columns;
    }

    /// <summary>
    /// RFC 4180 CSV records. A blank line is left out, or comes through as an empty row with keepBlank (map keeps
    /// one output line per line); a quoted empty cell ("") is a row with one empty cell, a missing value (the
    /// one-column file conc / 1 / "" / 2 had dropped it; R5-PHARMA-4).
    /// </summary>
    public static IEnumerable<List<string>> CsvRows(TextReader reader, char separator, bool keepBlank = false)
    {
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        var rowQuoted = false;
        var fieldStarted = false;
        const int maxField = 100_000;
        while (true)
        {
            var c = reader.Read();
            if (c < 0)
            {
                break;
            }
            var ch = (char)c;
            if (ch == '\0')
            {
                throw CalcException.Input("The input looks like a binary file, not text");
            }
            if (quoted)
            {
                if (ch == '"')
                {
                    if (reader.Peek() == '"')
                    {
                        reader.Read();
                        field.Append('"');
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    field.Append(ch);
                }
            }
            else if (ch == '"' && !fieldStarted)
            {
                quoted = true;
                fieldStarted = true;
                rowQuoted = true;
            }
            else if (ch == separator)
            {
                row.Add(field.ToString());
                field.Clear();
                fieldStarted = false;
            }
            else if (ch == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                fieldStarted = false;
                if (!(row.Count == 1 && string.IsNullOrWhiteSpace(row[0])) || rowQuoted)
                {
                    yield return row;
                }
                else if (keepBlank)
                {
                    yield return [];
                }
                row = [];
                rowQuoted = false;
            }
            else if (ch != '\r')
            {
                field.Append(ch);
                fieldStarted |= !char.IsWhiteSpace(ch);
            }
            if (field.Length > maxField || row.Count > maxField)
            {
                throw CalcException.Input("The CSV has a field or row that is too long");
            }
        }
        if (quoted)
        {
            throw CalcException.Input("The CSV has an unterminated quoted field");
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (!(row.Count == 1 && string.IsNullOrWhiteSpace(row[0])) || rowQuoted)
            {
                yield return row;
            }
        }
    }

    /// <summary>A column header as a name usable in an expression: "unit price" → unit_price, "2024" → _2024.</summary>
    public static string Identifier(string header, int index)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in header.Trim())
        {
            sb.Append(char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_');
        }
        var id = sb.ToString().Trim('_');
        return id.Length == 0 ? $"x{index + 1}" : char.IsAsciiDigit(id[0]) ? "_" + id : id;
    }

    /// <summary>
    /// Whether the first row is a header:
    /// - every non-empty cell is text;
    /// - --column names a column (by a name that isn't a plain number, or by a number that is one of the row's
    ///   cells and too big to be a position: --column 2024 for subj,2023,2024);
    /// - or the row has text over numbers: a cell that isn't a number above one that is, in the next row
    ///   (subj,2023,2024 over 1,10,20; time,0.5,1,2 over 1,10,20,30). Those headers were read as data, adding
    ///   2024 into a sum (R5-PHARMA-1).
    /// A first row of numbers over numbers is data (du's "260\t./docs" was dropped as a header, QA round 4).
    /// </summary>
    public static bool IsHeader(IReadOnlyList<string> row, string? columnSpec, IReadOnlyList<string>? next = null) =>
        HeaderReason(row, columnSpec, next, null) is not null and not "ambiguous";

    /// <summary>Why the first row is a header (see <see cref="IsHeader"/>), or null when it is data.</summary>
    public static string? HeaderReason(IReadOnlyList<string> row, string? columnSpec, IReadOnlyList<string>? next, bool? forced, bool piped = false, char separator = ',')
    {
        // --header / --no-header settle it (a guess either way can be wrong: R6-PU-1).
        if (forced is { } given)
        {
            return given ? "given" : null;
        }
        static bool IsText(string c) => !string.IsNullOrWhiteSpace(c) && ParseToken(c, data: true) is null && !IsMissingToken(c);
        // A name: text that isn't a data value (BLQ, <LLOQ, ND are values; 0,BLQ over 0.5,12 is data; R6-PHARMA-2).
        static bool IsName(string c) => IsText(c) && !IsDataWord(c);
        var cells = row.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (cells.Count > 0 && cells.All(IsName))
        {
            return "text";
        }
        if (columnSpec is not null)
        {
            var hasNames = cells.Any(IsName);
            foreach (var part in SplitSpec(columnSpec))
            {
                var position = part.All(char.IsAsciiDigit) && part.Length is > 0 and < 7;
                var inRow = row.Any(c => SameName(c, part));
                var byName = !position || (int.Parse(part, CultureInfo.InvariantCulture) > row.Count && inRow);
                // A row of numbers only, and --column names one of them (101,102,103 with --column 101): the row is
                // the header only if the selector says so, while --column 1 read the same row as data. Which it is
                // can't be told from the numbers, so the reader asks (R8-PHARMA-7).
                if (byName && inRow && !hasNames)
                {
                    return "ambiguous";
                }
                if (byName)
                {
                    return "column";
                }
            }
        }
        // Names beside numbers or data values: subj,2023,2024 is a header, AHU-1,TBD,1.5 is data, and
        // subject,0.5,1,2,4 over S001,… could be either: every guess from the values lost or invented rows in some
        // ordinary table (R6-PU-1, R7-PHARMA-1, R7-ENG-1, R7-ENG-2, R7-ENG-3). So the reader asks, except for piped
        // tool output whose first two rows have the same shape (du's 100⇥src over 52⇥zz), which is data.
        if (next is not null && cells.Any(IsName) && cells.Any(c => !IsName(c)))
        {
            static int Kind(string c) => string.IsNullOrWhiteSpace(c) || IsMissingToken(c) ? 0 : ParseToken(c, data: true) is not null ? 1 : 2;
            var sameShape = row.Count == next.Count && row.Zip(next, (a, b) => Kind(a) == Kind(b) || Kind(a) == 0 || Kind(b) == 0).All(same => same);
            // Only tab- or space-separated output that starts with a number (du, uniq -c, wc): piped comma CSV with
            // text IDs (USUBJID,0,0.5 over ABC-001,0,1.2) has the same shape, and its header was read as data
            // (R8-PHARMA-1). Piped CSV is now read exactly as the same file would be.
            var toolOutput = piped && separator is '\t' or ' ' && Kind(row[0]) == 1;
            return toolOutput && sameShape ? null : "ambiguous";
        }
        return null;
    }

    /// <summary>Words that are data values in lab and engineering files, not names: BLQ, ND, &lt;LLOQ, &gt;100.</summary>
    public static bool IsDataWord(string cell)
    {
        var c = cell.Trim();
        return c.Length > 0 && (c[0] is '<' or '>' || c.ToUpperInvariant() is "BLQ" or "BQL" or "BLOQ" or "LLOQ" or "ULOQ" or "ND" or "NQ" or "NR" or "NS"
            or "NC" or "BLD" or "TRACE" or "NAN" or "INF" or "-INF" or "+INF" or "INFINITY");
    }

    /// <summary>
    /// The separator of a CSV file without --delimiter: Excel's "sep=;" first line, or, when the first row has no
    /// commas, a semicolon or tab (European Excel exports and tab-separated data saved as .csv were one column, and
    /// sum --column 1 --skip-invalid printed 0; R5-ENG-2). The lines read are replayed, except sep=.
    /// </summary>
    public static (TextReader Reader, char Separator) SniffSeparator(TextReader reader, char fallback, string name, Action<string>? note)
    {
        var replay = new StringBuilder();
        string? line;
        // At most a megabyte of a line: a 60 MB first row was read whole to look for commas (630 MB; R6-SEC-9).
        string? ReadCapped()
        {
            var text = new StringBuilder();
            int c;
            while ((c = reader.Read()) >= 0)
            {
                if (c == '\n')
                {
                    return text.ToString().TrimEnd('\r');
                }
                text.Append((char)c);
                if (text.Length >= 1 << 20)
                {
                    replay.Append(text); // decided from this much; the rest of the line follows unread
                    return null;
                }
            }
            return text.Length > 0 ? text.ToString() : null;
        }
        while ((line = ReadCapped()) is not null && replay.Length < 1 << 20)
        {
            if (line.Trim().Length > 0 && !line.TrimStart().StartsWith('#'))
            {
                break;
            }
            replay.Append(line).Append('\n');
        }
        if (line is null)
        {
            return (new PrefixedReader(replay.ToString(), reader), fallback);
        }
        var trimmed = line.TrimStart('\uFEFF').TrimEnd('\r', '\n', ' ');
        if (trimmed.Length == 5 && trimmed.StartsWith("sep=", StringComparison.OrdinalIgnoreCase)) // sep=⇥ too (R6-PHARMA-10)
        {
            return (new PrefixedReader(replay.ToString(), reader), trimmed[4]);
        }
        replay.Append(line).Append('\n');
        // Semicolons between numbers written with decimal commas (10,5;30,2): read with commas, the values would be
        // split wrongly and silently (R7-ENG-4).
        if (fallback == ',' && line.Contains(';', StringComparison.Ordinal)
            && line.Split(';').All(c => System.Text.RegularExpressions.Regex.IsMatch(c.Trim(), @"^[+-]?\d+(,\d+)?$"))
            && line.Split(';').Any(c => c.Contains(',', StringComparison.Ordinal)))
        {
            throw CalcException.Input($"{name}: the values look like decimal commas separated by ';' ({Format.Elide(line, 40)}), which calcx doesn't read",
                "Convert them first: tr ',;' '.,' < file");
        }
        var separator = fallback;
        if (!line.Contains(fallback, StringComparison.Ordinal))
        {
            separator = line.Contains(';', StringComparison.Ordinal) ? ';' : line.Contains('\t', StringComparison.Ordinal) ? '\t' : fallback;
            if (separator != fallback && ReadCapped() is { } next)
            {
                // The next line must be separated the same way: a one-column file whose header is "Flow; design
                // gpm" isn't semicolon-separated (R6-ENG-5).
                replay.Append(next).Append('\n');
                if (next.Trim().Length > 0 && !next.Contains(separator, StringComparison.Ordinal))
                {
                    separator = fallback;
                }
            }
            if (separator != fallback)
            {
                note?.Invoke($"{name}: read with {(separator == '\t' ? "tabs" : "';'")} as the delimiter: the first row has no '{fallback}'");
            }
        }
        return (new PrefixedReader(replay.ToString(), reader), separator);
    }

    /// <summary>
    /// The rows after a header, replayed: a units row right under it (,gpm,ft,% or [-],[gpm],[ft]: all text, over
    /// numbers in the next row) is left out with a note. It failed every operation as "'gpm' is not a number"
    /// (R5-ENG-3).
    /// </summary>
    public static Queue<List<string>> AfterHeader(IEnumerator<List<string>> rows, List<string>? second, string name, Action<string>? note)
    {
        static bool IsText(string c) => ParseToken(c, data: true) is null && !IsMissingToken(c);
        // A unit: [gpm], (ft), %, or a unit calcx knows. S001,BLQ and 10 gpm,100 ft are data, and were dropped as
        // units (R6-PHARMA-2, R6-ENG-4).
        static bool IsUnit(string c)
        {
            var t = c.Trim();
            if (t is "%" || (t.Length >= 2 && ((t[0] == '[' && t[^1] == ']') || (t[0] == '(' && t[^1] == ')'))))
            {
                return true;
            }
            if (t.Length == 0 || char.IsAsciiDigit(t[0]) || IsDataWord(t))
            {
                return false;
            }
            foreach (var spelling in new[] { t, t.ToLowerInvariant(), t.Replace("deg", "°", StringComparison.OrdinalIgnoreCase) })
            {
                try
                {
                    Units.Find(spelling);
                    return true;
                }
                catch (CalcException)
                {
                }
            }
            // Words that are units in engineering tables but not calcx units.
            return t.ToLowerInvariant().TrimEnd('.') is "ach" or "in. w.g" or "in wc" or "in. wc" or "ft h2o" or "usgpm" or "kw/ton" or "cp" or "°c" or "°f" or "degc" or "degf" or "rpm" or "hz" or "-" or "--";
        }
        var pending = new Queue<List<string>>();
        if (second is null)
        {
            return pending;
        }
        // Units in any case (GPM, FT), and a row where at least half the cells are units and none is a number or a
        // data value (tag,gpm,ft; ,ACH,ft) (R7-ENG-5).
        var cells = second.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (cells.Count > 0 && cells.All(c => IsText(c) && !IsDataWord(c)) && 2 * cells.Count(IsUnit) >= cells.Count && !IsComment(second))
        {
            var third = rows.MoveNext() ? rows.Current : null;
            // -,S1 over 3,S2 is a record, not units: its only "unit" is a dash, and S1 over S2 is an ID over an ID (a
            // label such as tag over P-1 has no digits). The S1 record vanished as a units row (R8-PHARMA-6).
            var record = !cells.Any(c => IsUnit(c) && c.Trim() is not ("-" or "--"))
                || (third is not null && Enumerable.Range(0, Math.Min(second.Count, third.Count))
                    .Any(i => !string.IsNullOrWhiteSpace(second[i]) && !IsUnit(second[i]) && second[i].Any(char.IsAsciiDigit)
                        && !string.IsNullOrWhiteSpace(third[i]) && IsText(third[i])));
            if (third is not null && !record && Enumerable.Range(0, Math.Min(second.Count, third.Count))
                .Any(i => !string.IsNullOrWhiteSpace(second[i]) && IsText(second[i]) && ParseToken(third[i], data: true) is not null))
            {
                note?.Invoke($"{name}: row 2 ({Format.Elide(string.Join(", ", second.Select(c => c.Trim())), 60)}) is read as units, not data: it is text over numbers");
                pending.Enqueue(third);
                return pending;
            }
            pending.Enqueue(second);
            if (third is not null)
            {
                pending.Enqueue(third);
            }
            return pending;
        }
        pending.Enqueue(second);
        return pending;
    }

    /// <summary>
    /// The note for a first row of text and numbers that is read as data: it may be a header the guess missed, and
    /// the reader should know which it was (R6-PHARMA-1, R6-ENG-3).
    /// </summary>
    public static string? DataNote(string name, IReadOnlyList<string> row, string? reason, bool? forced) =>
        reason is null && forced is null && name != "stdin" && row.Any(c => !string.IsNullOrWhiteSpace(c) && ParseToken(c, data: true) is null && !IsMissingToken(c) && !IsDataWord(c))
            && row.Any(c => ParseToken(c, data: true) is not null)
            ? $"{name}: row 1 ({Format.Elide(string.Join(", ", row.Select(h => h.Trim())), 80)}) is read as data; if it is a header, pass --header"
            : null;

    /// <summary>--header and --no-header mean nothing for JSON, which has no header row: refused, as --column is.</summary>
    public static void RequireHeaderApplies(InputOptions opts)
    {
        if (opts.Header is not null && opts.Format is InputFormat.Json or InputFormat.Jsonl)
        {
            throw CalcException.Usage("--header and --no-header are for CSV, TSV and text input; JSON has no header row"); // (R7-CLI-4)
        }
    }

    /// <summary>
    /// The parts of --column: comma-separated, and a name with a comma in it is quoted: --column '"Time, h",conc'
    /// (such a column couldn't be chosen by name; R8-PHARMA-9).
    /// </summary>
    public static List<string> SplitSpec(string spec)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < spec.Length; i++)
        {
            var c = spec[i];
            if (c == '"')
            {
                if (quoted && i + 1 < spec.Length && spec[i + 1] == '"')
                {
                    part.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (c == ',' && !quoted)
            {
                parts.Add(part.ToString().Trim());
                part.Clear();
            }
            else
            {
                part.Append(c);
            }
        }
        if (quoted)
        {
            throw CalcException.Usage($"--column {spec}: a quote is not closed", "Quote a name that has a comma in it: --column '\"Time, h\"'.");
        }
        parts.Add(part.ToString().Trim());
        return [.. parts.Where(p => p.Length > 0)];
    }

    /// <summary>Whether a header cell is the name a --column part gives: the same text, or the same number (2 and 2.0).</summary>
    public static bool SameName(string cell, string part)
    {
        var c = cell.Trim();
        return c == part || (ParseToken(c, data: true) is { } a && ParseToken(part, data: true) is { } b && a.Value == b.Value);
    }

    /// <summary>A number written with a comma (12,5 or 1,234): a format error that --skip-invalid doesn't pass over (R8-PHARMA-4).</summary>
    public static bool IsCommaNumber(string? raw) =>
        raw is not null && raw.Contains(',', StringComparison.Ordinal) // most cells: no regex (CSV reading was 14% slower)
        && System.Text.RegularExpressions.Regex.IsMatch(raw.Trim(), @"^[+-]?\d+(,\d+)+(\.\d+)?$");

    /// <summary>The header's names for a hint, quoted when they hold a comma, so the list can be read back.</summary>
    public static string ColumnList(IReadOnlyList<string> header)
    {
        static string Show(string h) => h.Contains(',', StringComparison.Ordinal) || h.Contains('"', StringComparison.Ordinal) ? $"\"{h.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : h;
        var list = $"Columns: {Format.Elide(string.Join(", ", header.Select(h => Show(h.Trim()))), 300)}";
        var withComma = header.Select((h, i) => (h.Trim(), i)).FirstOrDefault(x => x.Item1.Contains(',', StringComparison.Ordinal));
        return withComma.Item1 is { } named
            ? $"{list}. A name with a comma is chosen quoted (--column '{Show(named)}') or as {Identifier(named, withComma.i)}."
            : list;
    }

    /// <summary>--strict's refusal when the input doesn't say whether its first row is a header.</summary>
    public static CalcException StrictHeader(string name, IReadOnlyList<string> row) =>
        CalcException.Usage(
            $"--strict: {name} doesn't say whether row 1 ({Format.Elide(string.Join(", ", row.Select(h => h.Trim())), 80)}) is a header",
            "Say which: --header (row 1 names the columns) or --no-header (row 1 is data).");

    /// <summary>The refusal for a first row that could be a header or data (see <see cref="HeaderReason"/>).</summary>
    public static CalcException AmbiguousHeader(string name, IReadOnlyList<string> row) =>
        CalcException.Usage(
            $"{name}: row 1 ({Format.Elide(string.Join(", ", row.Select(h => h.Trim())), 80)}) could be a header or data",
            "Say which: --header (row 1 names the columns) or --no-header (row 1 is data).");

    /// <summary>The note for a header recognised by text over numbers, which is easy to get wrong either way.</summary>
    public static string HeaderNote(string name, IReadOnlyList<string> header) =>
        $"{name}: row 1 ({Format.Elide(string.Join(", ", header.Select(h => h.Trim())), 80)}) is read as a header: it has a name over a number";

    /// <summary>Moves past leading comment rows (# …) and blank rows; false when nothing is left.</summary>
    public static bool SkipComments(IEnumerator<List<string>> rows) => SkipComments(rows, out _);

    /// <summary>As <see cref="SkipComments(IEnumerator{List{string}})"/>, counting the comment rows passed over.</summary>
    public static bool SkipComments(IEnumerator<List<string>> rows, out int comments)
    {
        comments = 0;
        while (rows.MoveNext())
        {
            if (!IsComment(rows.Current) && rows.Current.Count > 0)
            {
                return true;
            }
            if (rows.Current.Count > 0)
            {
                comments++;
            }
        }
        return false;
    }

    /// <summary>
    /// The note for comment rows before the header: a row-1 comment vanished without one, and a commented-out header
    /// (NONMEM's # ID,TIME,DV) left the first data row as the column names (R8-PHARMA-5).
    /// </summary>
    public static string LeadingCommentNote(string name, int comments) =>
        $"{name}: # comment rows are left out (the first is row 1{(comments > 1 ? $"; {comments} before the first row read" : "")}); if row 1 is a commented-out header, remove its #";

    /// <summary>
    /// A comment row: a # line with nothing in the other cells. #1,100 is data, and so is an Excel error such as
    /// #DIV/0! (a value that isn't a number): rows were dropped silently as comments (R6-ENG-1).
    /// </summary>
    /// A # followed by a space is a comment whatever follows: "# 3,4" is a sample taken out (R7-PHARMA-4).
    /// A # then a digit (#50, #1) is a value or tag, not a comment, even alone in its row (R7-ENG-6).
    public static bool IsComment(IReadOnlyList<string> row) =>
        row.Count > 0 && row[0].StartsWith('#') && !IsMissingToken(row[0]) && !IsExcelError(row[0])
        && !(row[0].Length > 1 && char.IsAsciiDigit(row[0][1]))
        && (row.Skip(1).All(string.IsNullOrWhiteSpace) || (row[0].Length > 1 && char.IsWhiteSpace(row[0][1])));

    private static bool IsExcelError(string cell) =>
        cell.Trim().ToUpperInvariant() is "#DIV/0!" or "#VALUE!" or "#REF!" or "#NAME?" or "#NUM!" or "#NULL!" or "#SPILL!" or "#CALC!" or "#GETTING_DATA" or "#FIELD!" or "#BLOCKED!";

    /// <summary>The index of the last header cell with a name (-1 if none).</summary>
    private static int LastNamed(IReadOnlyList<string> header)
    {
        for (var i = header.Count - 1; i >= 0; i--)
        {
            if (!string.IsNullOrWhiteSpace(header[i]))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// Refuses a row whose columns have shifted: longer than the header (an unquoted 1,5 or 1,234), or with a value
    /// under a header cell that's empty (Excel pads exports with unnamed columns at the end, so 2,1,5 under id,conc,, is
    /// a shifted 1,5). An unnamed first column is an index (R's write.csv, pandas' to_csv), not padding. A short row is fine: its missing cells are missing values.
    /// </summary>
    private static readonly ConditionalWeakTable<IReadOnlyList<string>, StrongBox<int>> LastNamedCache = [];

    public static void CheckRowWidth(IReadOnlyList<string> row, IReadOnlyList<string> header, bool hasHeader, int rowNumber, string name, char separator)
    {
        var width = header.Count;
        var shifted = row.Count > width && row.Skip(width).Any(cell => !string.IsNullOrWhiteSpace(cell));
        if (!shifted && hasHeader)
        {
            // Only the cells under unnamed trailing columns; the header's last name is found once, not per row (a
            // header of 'a' and 60,000 commas made every row cost 60,000 steps; R5-SEC-4).
            var lastNamed = LastNamedCache.GetValue(header, h => new StrongBox<int>(LastNamed(h))).Value;
            for (var i = lastNamed + 1; i < Math.Min(width, row.Count) && !shifted; i++)
            {
                shifted = !string.IsNullOrWhiteSpace(row[i]);
            }
        }
        if (shifted)
        {
            throw CalcException.Input(
                row.Count > width
                    ? $"{name}: row {rowNumber} has {row.Count} fields but the {(hasHeader ? "header has" : "first row has")} {width}"
                    : $"{name}: row {rowNumber} has a value under a column with no header name",
                separator == ',' ? "An unquoted comma inside a number (1,5 or 1,234) splits it into two fields: quote the value, or use --delimiter ';'." : null);
        }
    }

    /// <summary>Columns by header name (as written, or as an expression name: Flow__cfm), or by number from 1.</summary>
    public static List<int> SelectColumns(string spec, IReadOnlyList<string> header, bool hasHeader, string name)
    {
        var columns = new List<int>();
        foreach (var part in SplitSpec(spec))
        {
            if (part.All(char.IsAsciiDigit) && part.Length is > 0 and < 7
                && !(hasHeader && int.Parse(part, CultureInfo.InvariantCulture) > header.Count && header.Any(h => SameName(h, part))))
            {
                var index = int.Parse(part, CultureInfo.InvariantCulture) - 1;
                if (index < 0 && hasHeader && header.Count(h => SameName(h, part)) == 1)
                {
                    columns.Add(header.ToList().FindIndex(h => SameName(h, part))); // a column named 0 (a temperature)
                    continue;
                }
                if (index < 0)
                {
                    throw CalcException.Usage("--column numbers start at 1");
                }
                // A number that is also a column's name, elsewhere (time points 0.5,1,2,4: --column 4 is position 4,
                // the 2 h column, or the column named 4?). Picking one silently gave the wrong time point (R7-PHARMA-2).
                // Names are compared as numbers: --column 2 beside a column named 2.0 (SAS and Excel write time points
                // so) is just as ambiguous (R8-PHARMA-2).
                var named = hasHeader ? header.Select((h, i) => (h, i)).Where(x => SameName(x.h, part) && x.i != index).Select(x => x.i).ToList() : [];
                if (named.Count > 0)
                {
                    throw CalcException.Usage(
                        $"--column {part} is ambiguous: column {part} by position is '{(index < header.Count ? header[index].Trim() : "")}', but column {named[0] + 1} is named {header[named[0]].Trim()}",
                        index < header.Count
                            ? $"For the column named {header[named[0]].Trim()}, write --column {Identifier(header[named[0]], named[0])}; for column {part} by position, use its name: --column {Identifier(header[index], index)}."
                            : $"For the column named {header[named[0]].Trim()}, write --column {Identifier(header[named[0]], named[0])}.");
                }
                if (index >= header.Count)
                {
                    throw CalcException.Usage($"{name} has {header.Count} column{(header.Count == 1 ? "" : "s")}, so there is no column {part}");
                }
                columns.Add(index);
                continue;
            }
            if (!hasHeader)
            {
                throw CalcException.Usage($"{name} has no header row, so choose columns by number");
            }
            var exact = header.Select((h, i) => (h, i)).Where(x => SameName(x.h, part)).Select(x => x.i).ToList();
            var matches = exact.Count > 0 ? exact : header.Select((h, i) => (h.Trim(), i)).Where(x => x.Item1.Equals(part, StringComparison.OrdinalIgnoreCase)).Select(x => x.i).ToList();
            if (matches.Count == 0)
            {
                matches = [.. header.Select((h, i) => (Identifier(h, i), i)).Where(x => x.Item1 == part).Select(x => x.i)];
            }
            if (matches.Count == 0)
            {
                throw CalcException.Usage($"{name} has no column '{part}'", ColumnList(header));
            }
            if (matches.Count > 1)
            {
                throw CalcException.Usage($"{name} has {matches.Count} columns named '{part}'; choose one by number ({string.Join(" or ", matches.Select(m => m + 1))})");
            }
            columns.Add(matches[0]);
        }
        return columns;
    }

    private static IEnumerable<IReadOnlyList<InputItem>> Csv(TextReader reader, string name, InputOptions opts, string separator)
    {
        if (separator.Length != 1)
        {
            throw CalcException.Usage("The CSV delimiter must be a single character");
        }
        using var rows = CsvRows(reader, separator[0], keepBlank: opts.KeepBlankLines).GetEnumerator();
        if (!SkipComments(rows, out var leadingComments))
        {
            yield break;
        }
        if (leadingComments > 0)
        {
            opts.Note?.Invoke(LeadingCommentNote(name, leadingComments));
        }
        var header = rows.Current;
        if (opts.Strict && opts.Header is null)
        {
            throw StrictHeader(name, header);
        }
        // (Not read ahead when --no-header settles it: a tail -f of a header-less CSV printed nothing until row 2.
        // With --header the units-row check still looks at row 2.)
        var second = opts.Header != false && rows.MoveNext() ? rows.Current : null;
        var reason = HeaderReason(header, opts.Column, second, opts.Header, piped: name == "stdin", separator: separator[0]);
        if (reason == "ambiguous")
        {
            throw AmbiguousHeader(name, header);
        }
        var hasHeader = reason is not null;
        if (reason == "types")
        {
            opts.Note?.Invoke(HeaderNote(name, header));
        }
        else if (DataNote(name, header, reason, opts.Header) is { } dataNote)
        {
            opts.Note?.Invoke(dataNote);
        }
        Queue<List<string>> pending;
        if (hasHeader)
        {
            pending = AfterHeader(rows, second, name, opts.Note);
        }
        else
        {
            pending = new Queue<List<string>>([header]);
            if (second is not null)
            {
                pending.Enqueue(second);
            }
        }
        var unitsRow = hasHeader && second is not null && (pending.Count == 0 || !ReferenceEquals(pending.Peek(), second));
        var rowNumber = hasHeader ? (unitsRow ? 2 : 1) : 0;
        List<int> columns;
        if (opts.Column is { } spec)
        {
            columns = SelectColumns(spec, header, hasHeader, name);
        }
        else
        {
            // The only numeric column; with several, picking one would be a guess.
            if (!pending.TryPeek(out var first))
            {
                yield break;
            }
            // One column is the column, whatever its first row holds (a # comment under the header was "no numeric column").
            var numeric = header.Count == 1 ? [0] : first.Select((cell, i) => (cell, i)).Where(x => ParseToken(x.cell, data: true) is not null).Select(x => x.i).ToList();
            if (numeric.Count == 0 && header.Count == 1 && (string.IsNullOrWhiteSpace(first[0]) || IsMissingToken(first[0])))
            {
                numeric = [0]; // one column whose first value is missing (a pre-dose sample): still the column (R6-PHARMA-7)
            }
            if (numeric.Count == 0)
            {
                throw CalcException.Input($"{name}: no numeric column found", "Choose one with --column <name or number>.");
            }
            if (numeric.Count > 1)
            {
                var names = hasHeader ? $": {string.Join(", ", header.Select(h => h.Trim()))}" : "";
                throw CalcException.Usage($"{name} has several numeric columns", $"Choose one with --column <name or number>{names}.");
            }
            columns = numeric;
        }

        IEnumerable<List<string>> Remaining()
        {
            while (pending.TryDequeue(out var row))
            {
                yield return row;
            }
            while (rows.MoveNext())
            {
                yield return rows.Current;
            }
        }

        var width = header.Count;
        var commentRows = leadingComments;
        foreach (var row in Remaining())
        {
            rowNumber++;
            if (IsComment(row) || row.Count == 0)
            {
                // Comment rows are left out with a note, as help says (R7-PHARMA-5); in place (NA) for per-number ones.
                if (row.Count > 0 && commentRows++ == 0 && !opts.KeepBlankLines)
                {
                    opts.Note?.Invoke($"{name}: # comment rows are left out (the first is row {rowNumber})");
                }
                // A comment after the header (# pump 2 out of service) was read as data (R5-ENG-4). For per-number
                // operations, blank and comment rows give an empty record (NA), as for text (R6-CLI-4).
                if (opts.KeepBlankLines)
                {
                    yield return [];
                }
                continue;
            }
            var number = rowNumber;
            CheckRowWidth(row, header, hasHeader, number, name, separator[0]);
            var location = $"row {number}, column ";
            foreach (var c in columns)
            {
                if (c < row.Count && IsCommaNumber(row[c]))
                {
                    throw NotANumber(name, new InputItem(null, row[c], location, c + 1));
                }
            }
            yield return [.. columns.Select(c => c >= row.Count || string.IsNullOrWhiteSpace(row[c])
                ? new InputItem(null, null, location, c + 1) // a missing value
                : Item(row[c], location, data: true, c + 1))];
        }
    }

    private static JsonElement? Pick(JsonElement element, string[] path)
    {
        foreach (var key in path)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(key, out var next))
            {
                return null;
            }
            element = next;
        }
        return element;
    }

    private static InputItem FromJson(JsonElement element, string where, bool skipInvalid)
    {
        return element.ValueKind switch
        {
            // 1e999 isn't a finite double: invalid, as in text input (GetDouble would give infinity).
            JsonValueKind.Number => ParseToken(element.GetRawText(), data: true) is { } n ? new InputItem(n, null, where) : new InputItem(null, element.GetRawText(), where),
            JsonValueKind.String => Item(element.GetString()!, where, data: true),
            JsonValueKind.Null or JsonValueKind.Undefined => new InputItem(null, null, where),
            _ => new InputItem(null, element.GetRawText(), where),
        };
    }

    /// <summary>
    /// The whitespace-separated values of a line, scanned in place. The count is checked before anything is
    /// allocated, so one huge line can't use memory far beyond the value limit.
    /// </summary>
    private static List<InputItem> Words(string line, int lineNumber)
    {
        var count = 0;
        for (var i = 0; i < line.Length; i++)
        {
            if (!char.IsWhiteSpace(line[i]) && (i == 0 || char.IsWhiteSpace(line[i - 1])) && ++count > Limits.InputValues)
            {
                throw CalcException.Limit($"Line {lineNumber} has more than {Limits.Show(Limits.InputValues)} values");
            }
        }
        var items = new List<InputItem>(count);
        var location = count == 1 ? $"line {lineNumber}" : $"line {lineNumber}, item ";
        var span = line.AsSpan();
        var start = -1;
        for (var i = 0; i <= span.Length; i++)
        {
            var space = i == span.Length || char.IsWhiteSpace(span[i]);
            if (!space && start < 0)
            {
                start = i;
            }
            else if (space && start >= 0)
            {
                items.Add(Item(span[start..i], location, data: false, count == 1 ? -1 : items.Count + 1));
                start = -1;
            }
        }
        return items;
    }

    private static List<InputItem> Fields(string line, string delimiter, int lineNumber)
    {
        var count = 1;
        for (var at = line.IndexOf(delimiter, StringComparison.Ordinal); at >= 0; at = line.IndexOf(delimiter, at + delimiter.Length, StringComparison.Ordinal))
        {
            if (++count > Limits.InputValues)
            {
                throw CalcException.Limit($"Line {lineNumber} has more than {Limits.Show(Limits.InputValues)} values");
            }
        }
        var items = new List<InputItem>(count);
        var location = count == 1 ? $"line {lineNumber}" : $"line {lineNumber}, item ";
        var span = line.AsSpan();
        while (true)
        {
            var at = span.IndexOf(delimiter.AsSpan(), StringComparison.Ordinal);
            var field = (at < 0 ? span : span[..at]).Trim();
            var ordinal = count == 1 ? -1 : items.Count + 1;
            items.Add(field.Length == 0 ? new InputItem(null, null, location, ordinal) : Item(field, location, data: false, ordinal));
            if (at < 0)
            {
                return items;
            }
            span = span[(at + delimiter.Length)..];
        }
    }

    private static IReadOnlyList<InputItem> JsonRecord(JsonElement element, string where, List<string[]>? fields, bool skipInvalid)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (fields is null)
            {
                throw CalcException.Usage("The JSON holds objects; choose numeric fields with --field <name>");
            }
            return [.. fields.Select(f => Pick(element, f) is { } v ? FromJson(v, where, skipInvalid) : new InputItem(null, null, where, AbsentField))];
        }
        return [FromJson(element, where, skipInvalid)];
    }

    private static List<string[]>? Fields(InputOptions opts) =>
        opts.Field?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('.')).ToList();

    private static IEnumerable<IReadOnlyList<InputItem>> Json(TextReader reader, string name, InputOptions opts)
    {
        // The input is at most 64 MiB. A large top-level array is streamed element by element, so a huge array of
        // numbers doesn't build a whole document first; { "values": [...] } and other shapes are parsed whole.
        var bytes = System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd());
        var fields = Fields(opts);
        var options = new JsonReaderOptions { MaxDepth = 64 };
        var first = new Utf8JsonReader(bytes, options);
        bool isArray;
        try
        {
            isArray = first.Read() && first.TokenType == JsonTokenType.StartArray;
        }
        catch (JsonException e)
        {
            throw CalcException.Input($"{name} is not valid JSON: {e.Message}");
        }
        // Up to 8 MiB, one document is faster and its memory is small; above that, stream the array.
        if (!isArray || bytes.Length <= 8 << 20)
        {
            foreach (var record in JsonWhole(bytes, name, fields, opts.SkipInvalid))
            {
                yield return record;
            }
            yield break;
        }
        var state = default(JsonReaderState);
        var offset = 0L;
        var index = 0;
        var started = false;
        while (true)
        {
            var (record, done) = NextElement(bytes, ref state, ref offset, ref started, name, options, index, fields, opts.SkipInvalid);
            if (done)
            {
                yield break;
            }
            index++;
            yield return record!;
        }
    }

    /// <summary>The next element of a top-level JSON array (the reader can't live across yield, so it resumes here).</summary>
    private static (IReadOnlyList<InputItem>? Record, bool Done) NextElement(byte[] bytes, ref JsonReaderState state, ref long offset, ref bool started,
        string name, JsonReaderOptions options, int index, List<string[]>? fields, bool skipInvalid)
    {
        var reader = started ? new Utf8JsonReader(bytes.AsSpan((int)offset), true, state) : new Utf8JsonReader(bytes, options);
        try
        {
            if (!started)
            {
                reader.Read(); // [
                started = true;
            }
            if (!reader.Read())
            {
                throw new JsonException("unexpected end of data");
            }
            if (reader.TokenType == JsonTokenType.EndArray)
            {
                if (reader.Read())
                {
                    throw new JsonException("unexpected data after the array");
                }
                return (null, true);
            }
            IReadOnlyList<InputItem> record;
            if (reader.TokenType is JsonTokenType.Number or JsonTokenType.String or JsonTokenType.Null)
            {
                // A plain value: read it in place, without a document.
                record = [reader.TokenType switch
                {
                    JsonTokenType.Null => new InputItem(null, null, "index ", index),
                    JsonTokenType.String => Item(reader.GetString()!, "index ", data: true, index),
                    _ => Item(System.Text.Encoding.UTF8.GetString(reader.ValueSpan), "index ", data: true, index),
                }];
            }
            else
            {
                using var element = JsonDocument.ParseValue(ref reader);
                record = JsonRecord(element.RootElement, $"index {index}", fields, skipInvalid);
            }
            offset += reader.BytesConsumed;
            state = reader.CurrentState;
            return (record, false);
        }
        catch (JsonException e)
        {
            throw CalcException.Input($"{name} is not valid JSON: {e.Message}");
        }
    }

    private static IEnumerable<IReadOnlyList<InputItem>> JsonWhole(byte[] bytes, string name, List<string[]>? fields, bool skipInvalid)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        }
        catch (JsonException e)
        {
            throw CalcException.Input($"{name} is not valid JSON: {e.Message}");
        }
        using (document)
        {
            var root = document.RootElement;
            // { "values": [...] } with --field values: use that array.
            if (root.ValueKind != JsonValueKind.Array && fields is [var single] && Pick(root, single) is { ValueKind: JsonValueKind.Array } inner)
            {
                root = inner;
                fields = null;
            }
            if (root.ValueKind != JsonValueKind.Array)
            {
                throw CalcException.Input($"{name}: expected a JSON array of numbers or objects");
            }
            var i = 0;
            foreach (var element in root.EnumerateArray())
            {
                yield return JsonRecord(element, $"index {i++}", fields, skipInvalid);
            }
        }
    }

    private static IEnumerable<IReadOnlyList<InputItem>> JsonLines(TextReader reader, string name, InputOptions opts)
    {
        var fields = Fields(opts);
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
                yield return JsonRecord(document.RootElement, $"line {lineNumber}", fields, opts.SkipInvalid);
            }
        }
    }

    /// <summary>The error for a value that isn't a number.</summary>
    public static CalcException NotANumber(string name, InputItem item)
    {
        var raw = item.Raw ?? "";
        var shown = raw.Length > 40 ? raw[..40] + "…" : raw;
        var hint = raw.StartsWith('{') || raw.StartsWith('[')
            ? "The input looks like JSON: choose a field with --field <name> (add --input-format jsonl or json if the file name doesn't say)."
            : System.Text.RegularExpressions.Regex.IsMatch(raw, @"^\d{1,3}(,\d{3})+(\.\d+)?$")
            ? "Thousands separators aren't supported; remove them (e.g. tr -d ','). --skip-invalid doesn't pass over them: they are numbers in the wrong format, not missing values."
            : raw.Contains(',', StringComparison.Ordinal)
                ? "A decimal comma isn't supported: convert it first (tr ',' '.'), and to split on commas use --delimiter ','. --skip-invalid doesn't pass over it: dropping it would change the result."
                : "Pass --skip-invalid to pass over values that are not numbers without an error (NA in their place for one-per-value operations).";
        if ((item.Location.StartsWith("line 1,", StringComparison.Ordinal) || item.Location == "line 1") && hint.StartsWith("Pass --skip-invalid", StringComparison.Ordinal))
        {
            hint = "If line 1 is a header, pass --header (or --column with its name). Otherwise pass --skip-invalid to pass over values that are not numbers.";
        }
        return CalcException.Input($"{name}: '{shown}' at {item.Where} is not a number", hint);
    }

    /// <summary>
    /// All numbers in the input, for list operations. Missing values are counted; values that aren't numbers are an
    /// error, or counted and skipped with --skip-invalid.
    /// </summary>
    public static (List<Number> Numbers, int Missing, int Invalid) ReadAll(TextReader reader, string name, InputOptions opts, int columnsPerRecord = 1)
    {
        var numbers = new List<Number>();
        int missing = 0, invalid = 0;
        foreach (var row in ReadRows(reader, name, opts))
        {
            // With several columns (x y pairs), a record with any value missing is left out whole.
            var bad = row.FirstOrDefault(item => item.IsInvalid);
            if (bad.IsInvalid)
            {
                // A number with a comma is a format error, not a value to skip (R8-PHARMA-4).
                var comma = row.FirstOrDefault(item => IsCommaNumber(item.Raw));
                if (comma.Raw is not null)
                {
                    throw NotANumber(name, comma);
                }
                if (!opts.SkipInvalid)
                {
                    throw NotANumber(name, bad);
                }
                invalid += row.Count(item => item.IsInvalid);
                if (columnsPerRecord > 1)
                {
                    continue;
                }
            }
            if (columnsPerRecord > 1 && row.Any(item => item.IsMissing))
            {
                missing += row.Count(item => item.IsMissing);
                continue;
            }
            foreach (var item in row)
            {
                if (item.Value is { } n)
                {
                    numbers.Add(n);
                }
                else if (item.IsMissing)
                {
                    missing++;
                }
            }
        }
        return (numbers, missing, invalid);
    }
}

/// <summary>A read-only stream that fails once more than a set number of bytes has been read.</summary>
public sealed class LimitedStream(Stream inner, long limit, string name) : Stream
{
    private long _read;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = inner.Read(buffer, offset, count);
        _read += n;
        return _read > limit ? throw CalcException.Limit($"{name} is larger than {limit / 1024 / 1024} MiB") : n;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }
        base.Dispose(disposing);
    }
}
