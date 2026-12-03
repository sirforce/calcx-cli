using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 6 (docs/qa/round-6.md). Reference values come from python3, mpmath and R, not
/// from calcx.
/// </summary>
public sealed class QaRound6Tests
{
    private static double Num(string args, string? stdin = null) => double.Parse(Run.Value(args, stdin), CultureInfo.InvariantCulture);

    private static void Close(string args, double expected, double relative = 1e-12) =>
        Assert.True(Math.Abs(Num(args) - expected) <= relative * Math.Max(Math.Abs(expected), double.Epsilon), $"calcx {args} = {Run.Value(args)}, expected {expected}");

    private static void Refuses(string args, int code, string message, string? stdin = null)
    {
        var r = Run.Calc(args, stdin);
        Assert.Equal(code, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
    }

    private static string File(string name, string content)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-r6-").FullName, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    // ---------------------------------------------------------------- headers and rows

    [Theory] // R6-PU-1: whitespace tool output keeps its first row (awk)
    [InlineData("296 assets\n100 2024\n52 2025\n", "448")]
    [InlineData("      3 admin\n      2 1001\n", "5")]
    [InlineData("42 notes\n17 2024\n", "59")]
    public void Tool_output_keeps_its_first_row(string input, string sum) => Assert.Equal(sum, Run.Value("sum --column 1", input));

    [Fact] // R6-PU-1: --header and --no-header settle it
    public void Header_options_override_the_guess()
    {
        Assert.Equal("60", Run.Value("sum --column 3 --header", "subj 2023 2024\n1 10 20\n2 30 40\n"));
        Assert.Equal("27", Run.Value("sum --column 2 --no-header", "web,12\n10,15\n"));
        Assert.Equal("13", Run.Value("sum --header", "value\n4\n9\n"));
        Refuses("--header 2+2", ExitCodes.Usage, "need an operation or map");
    }

    [Fact] // R6-PHARMA-1, R6-ENG-3: rising numeric headers over data rows (python means)
    public void Rising_numeric_headers_are_headers()
    {
        // Round 7 (R7-PHARMA-1, R7-ENG-2): the "rising numbers" guess lost or kept rows by chance; such a file now
        // asks, and --header gives the round 6 answers.
        var wide = File("wide.csv", "subject,0.5,1,2,4\nS001,12.1,20.3,15.2,8.1\nS002,10.4,18.9,14.0,7.7\n");
        Assert.Contains("could be a header or data", Run.Calc($"mean -i {wide} --column 3").Err, StringComparison.Ordinal);
        Assert.Equal("19.6", Run.Value($"mean -i {wide} --column 3 --header"));
        Assert.Equal("1019.1", Run.Value($"mean -i {File("dens.csv", "fluid,20,40,60\nwater,998.2,992.2,983.2\nglycol30,1040,1030,1020\n")} --column 2 --header"));
    }

    [Fact] // R6-PHARMA-1: a mixed first row read as data says so
    public void A_mixed_first_row_read_as_data_gets_a_note()
    {
        // Round 8: piped comma CSV is read as the same file would be, so this is refused (R8-PHARMA-1); only tab or
        // space tool output that starts with a number (du) is read as data without a note (R7-PU-3).
        Assert.Contains("could be a header or data", Run.Calc("sum --column 2", "pump,1,2\nA,10,20\nB,30,40\n").Err, StringComparison.Ordinal);
        var r = Run.Calc("sum --column 1", "1,src\n2,lib\n".Replace(',', '\t'));
        Assert.Equal(("3", ""), (r.Out.Trim(), r.Err));
        Assert.Contains("could be a header or data", Run.Calc($"sum -i {File("p.csv", "pump,1,2\nA,10,20\nB,30,40\n")} --column 2").Err, StringComparison.Ordinal);
    }

    [Fact] // R6-PHARMA-2, R6-ENG-4: data rows aren't units rows
    public void Data_rows_are_not_units_rows()
    {
        var u6 = File("u6.csv", "subj,conc\nS001,BLQ\nS002,12\nS003,20\n");
        Assert.Contains("\"invalid\":1", Run.Value($"stats -i {u6} --column conc --skip-invalid -o json"), StringComparison.Ordinal);
        Assert.Equal("NA\n12\n20", Run.Value($"map conc -i {u6} --skip-invalid"));
        Assert.Equal("12", Run.Value("sum --column 2 --skip-invalid", "0,BLQ\n0.5,12\n"));
        Refuses($"sum -i {File("q.csv", "a,b\n\"1,000\",\"2,000\"\n3,4\n")} --column a", ExitCodes.Input, "'1,000'");
        Assert.Equal("500", Run.Value($"sum -i {File("units.csv", "Tag,Flow,Head\n,gpm,ft\nP-1,500,120\n")} --column Flow"));
    }

    [Fact] // R6-ENG-1: # cells are data unless the row is only a comment (python sums)
    public void Hash_cells_are_data()
    {
        Assert.Equal("600", Run.Value($"sum -i {File("f.csv", "pump,flow\n#1,100\n#2,200\n#3,300\n")} --column flow"));
        var e = File("e.csv", "eff,flow\n0.7,100\n#DIV/0!,200\n0.8,300\n");
        Assert.Equal("600", Run.Value($"sum -i {e} --column flow"));
        Refuses($"sum -i {e} --column eff", ExitCodes.Input, "'#DIV/0!'");
    }

    [Fact] // R6-ENG-5, R6-PHARMA-10: separator detection
    public void Separator_detection_checks_the_next_line()
    {
        Assert.Equal("60", Run.Value($"sum -i {File("fs.csv", "Flow; design gpm\n10\n20\n30\n")}"));
        Assert.Equal("3.5", Run.Value($"sum -i {File("st.csv", "sep=\t\ntime\tconc\n0\t1.5\n1\t2\n")} --column conc"));
    }

    [Fact] // R6-PHARMA-7: one column whose first value is missing
    public void One_column_with_a_missing_first_value()
    {
        Assert.Contains("\"n\":2,\"missing\":1", Run.Value($"stats -i {File("c1.csv", "conc\nNA\n2\n4\n")} -o json"), StringComparison.Ordinal);
        Assert.Contains("\"n\":2,\"missing\":1", Run.Value($"stats -i {File("c2.csv", "conc\n\"\"\n2\n4\n")} -o json"), StringComparison.Ordinal);
    }

    [Fact] // R6-PU-2: a short first line is a missing value; a column no line has is an error
    public void Short_first_lines_are_missing_values()
    {
        Assert.Equal("153", Run.Value("sum --column 5", "total 24\n-rw 1 a b 100\n-rw 1 a b 53\n"));
        Refuses("sum --column 7", ExitCodes.Usage, "No line has a column 7", "1 2\n3 4\n");
    }

    // ---------------------------------------------------------------- streams

    [Fact] // R6-CLI-1: NA passes through per-number operations
    public void Na_passes_through_per_number_operations()
    {
        var first = Run.Value("sqrt", "# r\n4\n\n9\n");
        var r = Run.Calc("sqrt", first + "\n");
        Assert.Equal((0, "NA\n1.4142135623731\nNA\n1.73205080756888\n"), (r.Code, r.Out));
        Assert.Contains("missing value", r.Err, StringComparison.Ordinal);
    }

    [Fact] // R6-CLI-4: CSV per-number operations keep blank and comment rows in place
    public void Csv_per_number_rows_stay_in_place() =>
        Assert.Equal("NA\n2\nNA\n3", Run.Value($"sqrt -i {File("cn.csv", "a\n# c\n4\n\n9\n")} --column a"));

    [Fact] // R6-PU-3: round reads piped numbers
    public void Round_reads_stdin()
    {
        Assert.Equal("3", Run.Value("round", "2.5\n"));
        Assert.Equal("2.56\n3.14", Run.Value("round - 2", "2.555\n3.14159\n"));
    }

    [Fact] // R6-CLI-3: '-' first with a full list is a sweep (npv at several rates; python)
    public void Placeholder_sweeps_with_a_full_list() =>
        Assert.Equal("2.04081632653061\n-4.95867768595042", Run.Value("npv - -100 50 60", "0.05\n0.1\n"));

    // ---------------------------------------------------------------- continuation

    [Fact] // R6-CLI-2: a comment line inside a continuation is skipped
    public void Comments_dont_end_continuation()
    {
        Assert.Equal("3", Run.Value(["1\n# c\n+ 2"]));
        Assert.Equal("1\n2", Run.Value(["1\n# c\n2"]));
    }

    [Fact] // R6-ENG-2: a trailing % doesn't swallow the next line
    public void A_trailing_percent_doesnt_continue()
    {
        var r = Run.Calc("", "eta = 72%\n0.9\neta\n");
        Assert.Contains("'%' is the remainder operator", r.Err, StringComparison.Ordinal);
        Assert.DoesNotContain("0.8999", r.Out, StringComparison.Ordinal);
    }

    [Fact] // R6-CLI-9: comments in the interactive mode
    public async Task Interactive_comments_are_ignored()
    {
        var home = Directory.CreateTempSubdirectory("calcx-repl-").FullName;
        var io = new FakeIo(null, new Dictionary<string, string?> { ["CALCX_HOME"] = home }, true);
        var s = new CalcX.Cli.Session(io, new CalcX.Cli.Options());
        await CalcX.Cli.Repl.RunAsync(s, new Keys(new Queue<char>("# note\n2+2\n:quit\n")));
        Assert.Contains("4\n", io.Output, StringComparison.Ordinal);
        Assert.Equal("", io.Errors);
    }

    private sealed class Keys(Queue<char> keys) : CalcX.Cli.IKeyConsole
    {
        public ConsoleKeyInfo ReadKey() => keys.Count == 0 ? new('\u0004', ConsoleKey.D, false, false, true)
            : keys.Dequeue() is var c && c == '\n' ? new('\r', ConsoleKey.Enter, false, false, false) : new(c, ConsoleKey.A, false, false, false);

        public void Write(string text)
        {
        }
    }

    // ---------------------------------------------------------------- calculus

    [Theory] // R6-AERO-1: derivatives at large |x| (mpmath)
    [InlineData("derivative \"7000*cos(2*pi*x/5400)\" 3.15e7", -7.05366419, 2e-9)]
    [InlineData("derivative \"7000*cos(2*pi*x/5400)\" 1e7", 6.53318900, 2e-9)]
    [InlineData("derivative \"sin(x/1000)\" 1e7", -0.000952155368, 1e-9)]
    [InlineData("derivative \"sin(x/1000)\" 5e6", 0.000154668406, 1e-8)]
    [InlineData("derivative \"cos(x/100)\" 1e6", 0.00305614389, 1e-8)]
    [InlineData("derivative \"sin(10.91*x)\" -- -217.979345", -10.9047632976, 1e-8)]
    [InlineData("derivative \"sqrt(x^2+1.037)*sin(0.6984*x)\" -- -175.429241", -122.51918, 1e-7)]
    [InlineData("derivative \"sin(x)\" 1e14", -0.977828288, 1e-7)]
    public void Derivatives_at_large_x(string args, double expected, double relative) => Close(args, expected, relative);

    [Theory] // R6-AERO-4: saturated smooth functions are refused, step functions still give 0
    [InlineData("derivative \"tanh(x)\" 20")]
    [InlineData("derivative \"tanh(x)\" 25")]
    [InlineData("derivative \"1+exp(-x)\" 50")]
    [InlineData("derivative \"1 + 1e-20*x\" 3")]
    public void Saturated_functions_are_refused(string args) => Refuses(args, ExitCodes.CalculationError, "smaller than f's rounding noise");

    [Theory]
    [InlineData("derivative \"floor(x)\" 7.3")]
    [InlineData("derivative \"sign(x)\" 2")]
    [InlineData("derivative \"if(x<10,1,2)\" 3")]
    public void Step_functions_still_have_slope_zero(string args) => Assert.Equal("0", Run.Value(args));

    [Theory] // R6-AERO-2: limits (python, mpmath)
    [InlineData("limit \"exp(20*x)\" 0", 1)]
    [InlineData("limit \"1/(1+20*x)\" 0", 1)]
    [InlineData("limit \"(3+2*x)/(1+7*x)\" 0", 3)]
    [InlineData("limit \"(exp(30*x)-1)/x\" 0", 30)]
    [InlineData("limit \"(3*x+2)/(x+7)\" inf", 3)]
    [InlineData("limit \"3+23/(x-7)\" inf", 3)]
    [InlineData("limit \"x^(1/x)\" inf", 1)]
    [InlineData("limit \"(1-cos(x))/x^2\" 0", 0.5)]
    [InlineData("limit \"(1+x)^(1/x)\" 0", Math.E)]
    [InlineData("limit \"sqrt(x^2+x)-x\" inf", 0.5)]
    [InlineData("limit \"(2^x-1)/x\" 0", 0.6931471805599453)]
    public void Limits(string args, double expected) => Close(args, expected, 1e-6); // round 7: digits as rounding allows

    [Theory] // R6-AERO-2: limits of 0 (by envelope, monotone decay, or one-sided domain)
    [InlineData("limit \"ln(x)/x\" inf")]
    [InlineData("limit \"ln(x)/sqrt(x)\" inf")]
    [InlineData("limit \"sin(x)/x\" inf")]
    [InlineData("limit \"cos(x)/x^2\" inf")]
    [InlineData("limit \"exp(-1/x^2)\" 0")]
    [InlineData("limit \"x*ln(x)\" 0")]
    [InlineData("limit \"x*sin(1/x)\" 0")]
    [InlineData("limit \"sqrt(x)\" 0")]
    public void Limits_of_zero(string args) => Assert.Equal("0", Run.Value(args));

    [Fact] // R6-AERO-2: refusals stay
    public void Limits_that_dont_exist()
    {
        Refuses("limit \"ln(x)\" inf", ExitCodes.CalculationError, "infinite");
        Refuses("limit \"sin(1/x)\" 0", ExitCodes.CalculationError, "oscillates");
        Refuses("limit \"abs(x)/x\" 0", ExitCodes.CalculationError, "does not exist");
        Refuses("limit \"1/ln(x)\" inf", ExitCodes.CalculationError, "converges too slowly");
    }

    [Theory] // R6-AERO-3: closest approaches aren't roots
    [InlineData("root \"cosh(x) - 1 + 1e-20\" 1")]
    [InlineData("root \"cosh(x) - 1 + 1e-17\" 1")]
    public void Near_misses_are_not_roots(string args) => Refuses(args, ExitCodes.CalculationError, "doesn't reach it");

    [Theory] // R6-AERO-3, R6-AERO-5: real multiple roots still found
    [InlineData("root \"(x-2)^4\" 1", "2")]
    [InlineData("root \"(x-1)^3\" 3", "1")]
    [InlineData("root \"(x-2)^9\" 1", "2")]
    [InlineData("root \"x^3\" 0.5", "0")]
    [InlineData("root \"1 - cos(x)\" 0.5", "0")]
    public void Multiple_roots_still_found(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    // ---------------------------------------------------------------- distributions and functions

    [Theory] // R6-PHARMA-3, R6-PHARMA-5, R6-SEC-6 (R, mpmath)
    [InlineData("pt(-1, 4e5)", 0.1586555563946738, 1e-13)]
    [InlineData("qt(0.75, 2e4)", 0.67450201714111357, 1e-13)]
    [InlineData("qt(0.5+1e-16, 1e300)", 2.7829164278117427e-16, 1e-12)]
    [InlineData("qchisq(1e-300, 1e8)", 99476988.866833836, 1e-14)]
    [InlineData("qchisq(0.975, 1e8)", 100027719.97074424, 1e-14)]
    [InlineData("qchisq(1e-10, 3e7)", 29950751.573301598, 1e-14)]
    [InlineData("lgamma(-1.9999999999999998)", 35.3505062085572110, 1e-14)]
    [InlineData("lgamma(-2.0000000000000004)", 34.6573590279972651, 1e-14)]
    [InlineData("lgamma(5e-324)", 744.440071921381262, 1e-14)]
    [InlineData("lgamma(1e-310)", 713.801378828154165, 1e-14)]
    public void Distributions_and_functions(string expression, double expected, double relative) => Close($"--full-precision \"{expression}\"", expected, relative);

    [Fact] // R6-SEC-6
    public void Lgamma_overflow_says_so() => Refuses("\"lgamma(1e308)\"", ExitCodes.CalculationError, "overflow");

    [Theory] // R6-PHARMA-4 (R)
    [InlineData("median -- -1e308 1e308", "0")]
    [InlineData("percentile 10 -- -1e308 1e308", "-8e307")]
    [InlineData("median 1e308 1.5e308", "1.25e308")]
    public void Percentiles_dont_overflow(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R6-PHARMA-6 (python Decimal on the shortest form)
    [InlineData("-p 2 123456789012345.67", "123456789012345.67")]
    [InlineData("-p 3 123456789012345.67", "123456789012345.670")]
    [InlineData("-p 2 1.005", "1.01")]
    public void Precision_rounds_in_decimal(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R6-PU-4 (python: P·r / (1 − (1 + r)^−n))
    [InlineData("pmt 1000 0.01 100000", 10)]
    [InlineData("pmt 1000 1 2000", 1000)]
    public void Payments_on_long_terms(string args, double expected) => Close(args, expected, 1e-12);

    // ---------------------------------------------------------------- messages and units

    [Fact] // R6-CLI-6, R6-ENG-7, R5-CLI-7
    public void Messages()
    {
        Refuses("5 -(3)", ExitCodes.Usage, "a value and a signed number");
        Refuses("5 -3", ExitCodes.Usage, "calcx \"5 - 3\""); // round 7: double quotes work in cmd too
        Refuses("5 km to mi", ExitCodes.Usage, "calcx convert 5 km mi");
        Refuses("convert 1 psig kPa", ExitCodes.Usage, "gauge pressure");
        Refuses("sum", ExitCodes.Input, "If line 1 is a header, pass --header", "value\n4\n");
    }

    [Fact] // R6-ENG-8, R5-CLI-3
    public void Units_and_exact_clamp()
    {
        Assert.Equal("5", Run.Value("convert 5 μm um"));
        Assert.Equal("9007199254740993", Run.Value("clamp 9007199254740993 0 1e20"));
    }

    // ---------------------------------------------------------------- security

    [Fact] // R6-SEC-2: joining continued lines is linear
    public void Joining_continued_lines_is_linear()
    {
        var script = "(\n" + string.Concat(Enumerable.Repeat("1+\n", 3300)) + "1)\n";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("3301", Run.Value("", script));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Fact] // R6-SEC-4: an over-long script line is refused before it is split
    public void Long_script_lines_are_refused() =>
        Refuses("", ExitCodes.Usage, "longer than 10,000 characters", string.Concat(Enumerable.Repeat("1 ", 20_000)) + "\n");
}
