using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using CalcX.Core;
using CalcX.Expressions;
using CalcX.Operations;

namespace CalcX.Cli;

public static class Help
{
    private const string Repo = "https://github.com/sirforce/calcx-cli";
    private const int Width = 100;

    private static readonly string[] Topics = ["expressions", "expression", "functions", "syntax", "scripting", "script", "pipes", "exit-codes", "output", "units", "options", "batch", "windows", "map"];

    public static bool IsTopic(string topic) => Topics.Contains(topic.ToLowerInvariant());

    /// <summary>Wraps words to the width, indenting continuation lines.</summary>
    private static string Wrap(string text, int indent)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length > 0 && line.Length + 1 + word.Length > Width - indent)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = line.Length == 0 ? word : line + " " + word;
            }
        }
        if (line.Length > 0)
        {
            lines.Add(line);
        }
        return string.Join("\n" + new string(' ', indent), lines);
    }

    private static string OptionsTable()
    {
        var rows = Args.Specs.Where(o => !o.Hidden).Select(o =>
        {
            var names = (o.Short is { } c ? $"-{c}, " : "    ") + $"--{o.Long}" + (o.Value is null ? "" : $" <{o.Value}>");
            return (names, o.Summary + (o.Env is null ? "" : $" [env: {o.Env}]"));
        }).ToList();
        var width = rows.Max(r => r.names.Length) + 2;
        return string.Join("\n", rows.Select(r => "  " + r.names.PadRight(width) + Wrap(r.Item2, width + 2)));
    }

    private const string ExitCodesText = """
          0    success (with --check: true)
          1    the calculation failed, e.g. division by zero (with --check: false)
          2    invalid usage: unknown operation or option, wrong arguments, missing file
          3    input could not be parsed (malformed CSV or JSON, non-numeric data), or output could not be written
          4    a safety limit was reached (a result, input or amount of work too large)
          130  interrupted (Ctrl+C)
        """;

    public static string Overview()
    {
        var categories = string.Join("\n", Registry.ByCategory().Select(g =>
            "  " + Operation.CategoryName(g.Category).PadRight(20) + Wrap(string.Join(' ', g.Operations.Select(o => o.Name)), 22)));
        return $"""
            calcx {App.Version} — a calculator for the command line, scripts and pipelines

            Usage:
              calcx <expression>               calcx "2 * (3 + 4)"     calcx "sqrt(2) / 2"     calcx 2^64
              calcx <operation> [args...]      calcx mean 2 4 6        calcx convert 5 km mi
              … | calcx <operation>            seq 100 | calcx sum     seq 5 | calcx sqrt
              … | calcx <operation> … - …      cat temps | calcx convert - F C   ('-' marks where input goes)
              … | calcx                        printf '1+1\n2^10\n' | calcx    (one result per line)
              calcx                            interactive mode (on a terminal)

            Operations (calcx list for summaries, calcx help <operation> for details):
            {categories}

            Help topics:
              calcx help expressions           operators, functions and constants
              calcx help scripting             piping, output formats, environment variables
              calcx help windows               quoting in PowerShell and cmd.exe
              calcx units                      every unit for convert

            Options (anywhere on the line; -- ends options):
            {OptionsTable()}

            Commands:
              map "<expression>"              the expression once per input line, CSV row or JSON record
              list [category]                 operations with summaries (-o json for scripts)
              units [category]                units for convert
              completion <shell>              Tab-completion script for bash, zsh, fish or pwsh
              version                         same as --version

            Exit codes:
            {ExitCodesText}
            {Repo}

            """;
    }

    private static string OperationHelp(Operation op)
    {
        var parts = new List<string> { $"calcx {op.Name} — {op.Summary}", "", $"Usage: calcx {op.Usage}" };
        if (op.Details is { } details)
        {
            parts.AddRange(["", Wrap(details, 0)]);
        }
        if (op.Flags.Count > 0)
        {
            parts.AddRange(["", "Options:"]);
            parts.AddRange(op.Flags.Select(f => "  " + string.Join(", ", f.Aliases.Prepend(f.Name).Select(n => "--" + n)).PadRight(20) + f.Summary));
        }
        foreach (var p in op.Params.Where(p => p.Choices is not null))
        {
            parts.AddRange(["", $"<{p.Name}> is one of: {string.Join(", ", p.Choices!)}"]);
        }
        var list = op.ListParam;
        if (list is not null)
        {
            var listIndex = op.Params.ToList().IndexOf(list);
            var example = op.ListTuple == 2
                ? $"calcx {op.Name} {string.Join(' ', op.Params.Take(listIndex).Select(p => $"<{p.Name}>").Append("-"))} -i table.csv --column x,y"
                : listIndex == 0 ? $"seq 10 | calcx {op.Name}" : $"seq 10 | calcx {op.Name} {string.Join(' ', op.Params.Take(listIndex).Select(p => $"<{p.Name}>"))} -";
            parts.AddRange(["", Wrap($"Input: the <{list.Name}> numbers can come from piped stdin ({example}) or a file (--input <file>).", 0)]);
        }
        else if (op.Stdin == StdinMode.Each)
        {
            parts.AddRange(["", $"Input: with no arguments, calcx {op.Name} runs once for each number piped to it."]);
        }
        else if (op.Params.Any(p => p.Kind != ParamKind.Text))
        {
            parts.AddRange(["", "Input: put '-' where each piped number should go."]);
        }
        if (op.Predicate)
        {
            parts.AddRange(["", "Answers true or false. With --check, nothing is printed and the exit code is 0 for true, 1 for false."]);
        }
        parts.AddRange(["", "Examples:"]);
        foreach (var (command, output) in op.Examples)
        {
            parts.Add($"  $ {command}");
            parts.AddRange(output.Split('\n').Select(l => "  " + l));
        }
        if (op.Aliases.Count > 0)
        {
            parts.AddRange(["", $"Also: {string.Join(", ", op.Aliases)}"]);
        }
        return string.Join("\n", parts) + "\n";
    }

    private static string Expressions()
    {
        var width = Functions.All.Max(f => f.Signature.Length) + 2;
        var functions = string.Join("\n", Functions.All.Select(f => "  " + f.Signature.PadRight(width) + f.Summary));
        var constants = string.Join("\n", Functions.ConstantDocs.Select(c => "  " + c.Names.PadRight(width) + c.Description));
        return $"""
            Expressions

              calcx "2 * (3 + 4)"              calcx "2^0.5"            calcx "hypot(3, 4)"
              calcx "r = 3; pi * r^2"          calcx "0xff & 0b1010"    calcx "5! / 3!"
              calcx --check "$LOAD > 2.5" && echo busy

            Numbers: 42  3.14  .5  6.02e23  1_000_000  0xff  0b1010  0o17

            Operators, from lowest to highest precedence:
              ||                              logical or (short-circuit); true is 1, false is 0
              &&                              logical and (short-circuit), tighter than ||
              <  <=  >  >=  ==  !=            comparisons, giving true or false (not chained: write a < b && b < c)
              |                               bitwise or (integers)
              &                               bitwise and, tighter than | (use xor(a, b) for exclusive or)
              <<  >>                          bit shifts
              +  -                            addition, subtraction
              *  /  %                         multiplication, division, remainder (sign of the dividend; not percent)
              2pi  3x  2(1 + 2)  (a+b)(a-b)   implicit multiplication without a space, tighter than * and /:
                                              1/2pi = 1/(2π), a/2b = a/(2b)
              -x  +x  ~x  !x                  negation, bitwise not, logical not
              ^  **                           power, right-associative: 2^3^2 = 2^9; -2^2 = -4 (^ is not xor);
                                              a signed exponent takes the product after it: e^-2x = e^(-2x)
              n!                              factorial

            With a space, implicit multiplication is an ordinary *, as textbooks write formulas:
            1/2 rho v^2 = ρv²/2, pi/4 D^2 = πD²/4, (g - 1)/2 M^2 = (γ − 1)M²/2.
            name(…) calls name when it's a function, and multiplies when it's a variable or constant:
            a(n2/n1)^3 = a·(n2/n1)³, pi(2)^2 = 4π.

            Statements are separated by ';' or a newline. "name = expression" assigns a variable, and a variable can reuse a
            constant's name (e = 0.00015, phi = 0.9). "f(x, y) = expression" defines a function. In interactive mode and
            in scripts, variables and functions last for the whole session and 'ans' holds the previous result.
            if(condition, a, b) evaluates only the branch it picks: if(x > 0, ln(x), 0). A user function can call
            itself (64 levels deep at most), and all evaluation is bounded (100,000,000 steps per calculation).

            Integer-only expressions are exact at any size, including inside user functions, if() and comparisons:
            2^200, 30!, 0xffffffffffffffff + 1, mask(b) = (1 << b) - 1, 2^64 + 1 > 2^64. Numbers written in
            scientific notation (6.02e23, 1e21) are measurements: doubles, not exact integers.

            Functions (angles in radians unless --degrees):
            {functions}

            Constants:
            {constants}

            Results print with 15 significant digits, which hides binary floating-point noise (0.1 + 0.2 prints 0.3).
            Comparisons use the exact values, so 0.1 + 0.2 == 0.3 is false. Use --full-precision to see every digit,
            or round(x, digits) before comparing. Values from 2^53 up that aren't exact print in exponent form.
            -p, --sig and round() all round half away from zero on the decimal digits (2.5 → 3, 1.005 → 1.01), as
            SAS ROUND and Excel do. --sig keeps trailing zeros (2.50) and stays positional from 1e-6 to 1e15 (1500,
            123000); exact integers such as counts are never padded. --sci uses exponent notation for every number
            (-p sets the mantissa's decimals). sin(k·π/2) is exact when the angle is exactly that multiple as a double.
            Distributions (pnorm, qt, …) give lower-tail probabilities, as in R.

            """;
    }

    private static string Scripting() => $"""
        Scripting with calcx

        Input
          calcx <op> 1 2 3                 numbers as arguments; each may be an expression (0.065/12, 2^64)
          seq 100 | calcx sum              with no arguments, a list operation reads every number on stdin
          seq 5 | calcx sqrt               with no arguments, a single-number operation runs once per number
          cat temps | calcx convert - F C  '-' marks where each piped number goes
          cat flows | calcx npv 0.08 -     '-' in the list position: the piped numbers are the list
          cat rates | calcx npv - -100 50 60   '-' first, with the list given: one result per piped number (a sweep)
          printf '0 0\n3 4\n' | calcx distance 1 1 - -   several '-': each line supplies their values
          calcx mean -i data.csv --column price      numbers from a file: text, CSV/TSV, JSON or JSON Lines
          printf 'x = 2\nx^10\n' | calcx   with no operation, each line of stdin is evaluated (# comments)
          calcx -f script.calcx             the same, from a file
          seq 5 | calcx map "x * 1.5"      an expression per input line: x is the first value, x1, x2, … all of them
          calcx map "qty * price" -i sales.csv       per CSV row, with the columns by name (and x1, x2, … by position)

          Arguments are never silently mixed with input: to combine them, mark the input's place with '-'.
          Text input is split on whitespace (--delimiter changes that). Values are read strictly: 12abc or 1,000
          is an error naming its line, unless --skip-invalid. Results stream as input arrives (tail -f … | calcx sqrt).
          Operations that give one result per number (sqrt, convert, map) give one result per input value, in
          place: a missing value (NA, ., empty) gives NA with a note, a value that isn't a number gives NA and an
          error (no error with --skip-invalid), and a blank or # comment line gives NA. A script skips blank and
          comment lines. Summing or counting no numbers gives 0.
          Missing values (empty cells, short rows, JSON nulls) are left out and counted: a note on stderr, or the
          'missing' field of stats; -q/--quiet turns notes off. --column a,b reads several columns: pairs for
          auc/area/interp (which need exactly two), or one row per call with several '-' (calcx multiply - - -i
          fans.csv --column cfm,sp); a single-sample statistic refuses several columns rather than pool them. Piped
          input with --column is sniffed: a tab makes it TSV, a comma CSV, otherwise whitespace-separated text;
          with --field it is JSON. A CSV file whose first row has no commas is read with ';' or tabs (Excel's
          sep=; line works too). A CSV row longer than the header is an error (an unquoted 1,5 would shift columns).
          Headers: in CSV the first row is a header when every cell is a name, and data when it is all numbers. A
          row mixing names and numbers (subj,2023,2024; AHU-1,TBD,1.5) is refused until --header or --no-header
          says which, except piped tool output whose first rows have the same shape (du), which is data. BLQ and
          <LLOQ are data, not names. In whitespace text (ps, df, du, uniq -c) only an all-text line is a header,
          and --column can name its columns; rows one item wider than the header (free) count names from the
          right. A CSV row of units under the header ([gpm], %, GPM, unit names) is left out with a note, and so
          are # comment rows ("# 3,4" too; "#1" is data).
          A column or --field that the data doesn't have is an error, not a column of missing values.

        Scripts
          Each statement prints its result (assignments print nothing in a script): calcx "sqrt(4); sqrt(9)" and a
          script line "1; 2" print both. A line that ends mid-expression (after an operator or comma, or inside
          parentheses) continues on the next line:
              total = 25600 +
                      96570
          In one argument (calcx "$expr"), a line may also start with an operator to continue the one above
          (1⏎+ 2 is 3); a sign needs a space after it (- 5), since -5 on its own line is a negative number. In a
          script or stdin, read line by line, a line that starts like that is an error instead, since the line
          above has already run; in the interactive mode it works on the last result (+ 2 is ans + 2).
          A line that ends with % doesn't continue: % is the remainder operator, and 72% gets that hint.
          An error stops the rest of its argument or line: calcx "1; 1/0; 3" prints 1, then the error.
          A line that fails to assign a variable stops the script, since later lines may depend on it.

        Output (-o / --output)
          auto    text on a terminal, raw when piped (the default)
          text    for people: lists on one line ("2, 3, 5"), points as (x, y); --group adds thousands separators
          raw     for pipes: one list item per line, point coordinates separated by spaces, records as key<TAB>value
          json    one JSON document per result: {"{"}"result": …{"}"}, carrying the exact double; errors are
                  {"{"}"error": "…", "exitCode": n{"}"} on stdout too, so output stays aligned with input. Integers
                  beyond 2^53 − 1 are strings, so no digits are lost: "result" is a number or a string.

          stdout carries only results; errors and hints go to stderr.

        Exit codes
        {ExitCodesText}
          When several lines or numbers are processed, calcx reports each failure, keeps going, and exits with
          the most severe code. With --check, every result must be true for exit code 0.

        Environment
          CALCX_OUTPUT      default for --output
          CALCX_PRECISION   default for --precision (--sig on the command line replaces it)
          CALCX_ANGLE       rad or deg (or radians, degrees)
          CALCX_HOME        folder for interactive history (default: ~/.local/state/calcx, %LOCALAPPDATA%\calcx)
          CALCX_HISTORY     0 to turn off interactive history (or --no-history)
          NO_COLOR         turn off color

        Examples
          total=$(calcx sum -i invoice.csv --column amount -p 2)
          if calcx --check "$used / $total > 0.9"; then echo "almost full"; fi
          for f in *.log; do wc -l < "$f"; done | calcx stats
          calcx fib --sequence 20 | paste -sd+ - | calcx
          du -sk * | cut -f1 | calcx sum | calcx convert - KiB GiB

        """;

    private const string Windows = """
        CalcX on Windows

          PowerShell: quote expressions with single quotes:      calcx '2^64'    calcx '(1 + 2) * 3'
          cmd.exe:    quote with double quotes; ^ is cmd's escape character, so calcx 2^64 receives 264.
                      Write calcx "2^64" or calcx 2**64. In .bat files, write % as %%.

          The command is calcx, so it never collides with Windows' own calc.exe (the Calculator app).

        """;

    private const string Map = """
        calcx map "<expression>" [-i file] [--input-format csv|tsv|jsonl|json] [--column a,b] [--field a,b]

          Evaluates the expression once per input record, with the record's values as names, and prints one result
          per record (awk-style):

            seq 5 | calcx map "x * 1.5"                    text: x is the first value on the line, x1, x2, … all
            printf '3 4\n5 12\n' | calcx map "hypot(x1, x2)"
            calcx map "qty * price * (1 - discount)" -i sales.csv   CSV/TSV: columns by header name (and x1, x2, …)
            calcx map "bytes / ms" -i requests.jsonl       JSON Lines or a JSON array of objects: fields by name

          Header names become names in the expression: A–Z letters, digits and _ are kept, anything else becomes _,
          and _ at either end is dropped ("unit price" → unit_price, "Flow (cfm)" → Flow__cfm, "ΔP (Pa)" → P__Pa,
          "2024" → _2024). A header with nothing left (η) has no name: use its position. x1, x2, … always work by
          position. A column name that hides a constant (pi, e) or a position name gets a note. --column a,b binds only those columns;
          --field a.b,c binds only those fields (by their last part: b, c), and x1, x2, … by that order.

          Output stays aligned with input: a record that fails (a missing or non-numeric value it uses) prints NA
          (an error object in JSON) and an error on stderr, and the exit code is the most severe failure. With --skip-invalid,
          missing and non-numeric values give NA ({"result": null}) without an error. Blank and comment (#) lines
          of text input give NA too, so there is one output line per input line.
          Integers stay exact (9007199254740993 % 2 is 1). The program can have several statements, run for each
          record with its columns as variables; the last gives the result:
          calcx map "q = 0.5 * 1.225 * exp(-alt / 8500) * v^2; q / 1000" -i flight.csv

        """;

    private const string Batch = """
        calcx batch <operation> <file>    (calcx 1.x)

          Runs an operation on the numbers in a file. Still supported; the modern form is
            calcx <operation> --input <file> [--column <name|n>] [--field <name>]
          CSV column numbers start at 1.

        """;

    public static string For(string topic) => topic.ToLowerInvariant() switch
    {
        "expressions" or "expression" or "functions" or "syntax" => Expressions(),
        "scripting" or "script" or "pipes" or "exit-codes" or "output" => Scripting(),
        "units" => ListUnits(null, false),
        "options" => $"Options:\n{OptionsTable()}\n",
        "windows" => Windows,
        "batch" => Batch,
        "map" => Map,
        var t when Registry.Find(t) is { } op => OperationHelp(op),
        _ => throw CalcException.Usage($"No help for '{topic}'", "Run 'calcx list' for operations; topics are expressions, scripting, windows, units and options."),
    };

    private static readonly JsonWriterOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, JsonOptions))
        {
            write(w);
        }
        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    public static string ListOperations(string? category, bool json)
    {
        var groups = Registry.ByCategory().ToList();
        if (category is not null)
        {
            groups = [.. groups.Where(g => Operation.CategoryName(g.Category).StartsWith(category, StringComparison.OrdinalIgnoreCase))];
            if (groups.Count == 0)
            {
                throw CalcException.Usage($"Unknown category '{category}'", $"Categories: {string.Join(", ", Enum.GetValues<Category>().Select(Operation.CategoryName))}");
            }
        }
        var ops = groups.SelectMany(g => g.Operations).ToList();
        if (json)
        {
            return Json(w =>
            {
                w.WriteStartArray();
                foreach (var op in ops)
                {
                    w.WriteStartObject();
                    w.WriteString("name", op.Name);
                    w.WriteStartArray("aliases");
                    foreach (var a in op.Aliases)
                    {
                        w.WriteStringValue(a);
                    }
                    w.WriteEndArray();
                    w.WriteString("category", Operation.CategoryName(op.Category));
                    w.WriteString("summary", op.Summary);
                    w.WriteString("usage", $"calcx {op.Usage}");
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
        }
        var width = ops.Max(op => op.Name.Length) + 2;
        return string.Join("\n\n", groups.Select(g =>
            Operation.CategoryName(g.Category) + "\n" + string.Join("\n", g.Operations.Select(op => "  " + op.Name.PadRight(width) + Wrap(op.Summary, width + 2))))) + "\n";
    }

    public static string ListUnits(string? category, bool json)
    {
        var categories = Enum.GetValues<UnitCategory>().ToList();
        if (category is not null)
        {
            categories = [.. categories.Where(c => c.ToString().StartsWith(category, StringComparison.OrdinalIgnoreCase))];
            if (categories.Count == 0)
            {
                throw CalcException.Usage($"Unknown unit category '{category}'", $"Categories: {string.Join(", ", Enum.GetValues<UnitCategory>().Select(c => c.ToString().ToLowerInvariant()))}");
            }
        }
        var units = Units.All.Where(u => categories.Contains(u.Category)).ToList();
        if (json)
        {
            return Json(w =>
            {
                w.WriteStartArray();
                foreach (var u in units)
                {
                    w.WriteStartObject();
                    w.WriteString("name", u.Name);
                    w.WriteString("category", Units.CategoryName(u.Category));
                    w.WriteString("definition", Units.Definition(u));
                    if (u.Category != UnitCategory.Temperature)
                    {
                        // Machine-readable: 1 <unit> = factor × base.
                        w.WriteNumber("factor", u.Factor);
                        w.WriteString("base", Units.BaseUnit(u.Category));
                    }
                    w.WriteStartArray("aliases");
                    foreach (var a in u.Aliases)
                    {
                        w.WriteStringValue(a);
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
        }
        return string.Join("\n\n", categories.Where(c => units.Any(u => u.Category == c)).Select(c =>
        {
            var inCategory = units.Where(u => u.Category == c).ToList();
            var width = inCategory.Max(u => u.Name.Length) + 2;
            var aliasWidth = inCategory.Max(u => string.Join(", ", u.Aliases).Length) + 2;
            var title = Units.CategoryName(c);
            return char.ToUpperInvariant(title[0]) + title[1..] + "\n"
                + string.Join("\n", inCategory.Select(u => "  " + u.Name.PadRight(width) + string.Join(", ", u.Aliases).PadRight(aliasWidth) + Units.Definition(u)));
        })) + "\n\n" + UnitCase;
    }

    private const string UnitCase = """
        Names and aliases of three or more letters ignore case (CFM, Btu, PSI), unless that would change a prefix:
        m (milli) and M (mega), p and P, z and Z, y and Y are never confused, so mpa is refused (mPa or MPa?) and
        mhz is refused (MHz). Shorter symbols must match exactly (mb is refused: MB or Mb?).

        """;
}
