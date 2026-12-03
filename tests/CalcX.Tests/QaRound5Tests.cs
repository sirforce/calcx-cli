using System.Globalization;
using CalcX.Cli;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 5 (docs/qa/round-5.md). Reference values come from python3, mpmath and R, not
/// from calcx. Timings of the security cases are checked by hand and in docs/qa/round-5.md; here, that they stop.
/// </summary>
public sealed class QaRound5Tests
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
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-r5-").FullName, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    // ---------------------------------------------------------------- calculus

    [Theory] // R5-AERO-1: high-frequency derivatives (python: 1e5·cos(1e5·x))
    [InlineData("derivative \"sin(100000*x)\" 1.2490873017877862", 54556.93907)]
    [InlineData("derivative \"sin(100000*x)\" 1.1", 96247.21047)]
    public void High_frequency_derivatives_are_right(string args, double expected) => Close(args, expected, 1e-9);

    [Theory] // R5-AERO-6: constants and step functions away from their jumps have slope 0
    [InlineData("derivative 5 1")]
    [InlineData("derivative \"floor(x)\" 7.3")]
    [InlineData("derivative \"sign(x)\" 2")]
    [InlineData("derivative \"3 + 0*x\" 1e6")]
    public void Constant_functions_have_slope_zero(string args) => Assert.Equal("0", Run.Value(args));

    [Fact] // R5-AERO-6 kept R4-AERO-2: a full-precision value that only looks constant is still refused
    public void A_slope_hidden_by_rounding_is_still_refused()
    {
        Refuses("derivative \"atan(x)\" 1e15", ExitCodes.CalculationError, "smaller than f's rounding noise");
        Refuses("derivative \"floor(x)\" 2", ExitCodes.CalculationError, "jumps at 2");
    }

    [Theory] // R5-AERO-7: where f underflows the slope can't be measured; refused, not 0 or a false bound
    [InlineData("derivative \"x^2\" 1e-170")]
    [InlineData("derivative \"x^2\" 1e-160")]
    public void Underflowing_f_is_refused(string args) => Refuses(args, ExitCodes.CalculationError, "too small for a double");

    [Fact] // R5-AERO-7: just above the underflow it works (2e-150)
    public void Tiny_x_above_underflow_works() => Close("derivative \"x^2\" 1e-150", 2e-150, 1e-9);

    [Theory] // R5-AERO-2: small simple roots from a far guess and in a bracket
    [InlineData("root \"x^2 - 1e-40\" 1", 1e-20)]
    [InlineData("root \"x^2 - 1e-100\" 1", 1e-50)]
    [InlineData("root \"x^2 - 1e-300\" 1", 1e-150)]
    [InlineData("root \"x^2 - 1e-100\" 0 1", 1e-50)]
    [InlineData("root \"x - 1e-310\" 0 1", 1e-310)]
    public void Small_roots_are_found(string args, double expected) => Close(args, expected, 1e-12);

    [Theory] // R5-AERO-4: even multiplicities
    [InlineData("root \"(x-2)^4\" 1", 2)]
    [InlineData("root \"(x-1.5)^4\" 1.2", 1.5)]
    [InlineData("root \"(x-1.5)^6\" 1", 1.5)]
    [InlineData("root \"(x-2)^2\" 5", 2)]
    public void Even_multiplicity_roots_are_found(string args, double expected) => Close(args, expected, 1e-9);

    [Theory] // R5-AERO-5: multiple roots at 0 round to 0 instead of printing noise
    [InlineData("root \"x^3\" 1")]
    [InlineData("root \"x^4\" 1")]
    [InlineData("root \"x^2\" -3")]
    [InlineData("root \"1 - cos(x)\" 0.5")]
    [InlineData("root \"x - sin(x)\" 0.5")]
    [InlineData("root \"cosh(x) - 1\" 2")]
    [InlineData("root \"x^3\" -1 2")]
    public void Multiple_roots_at_zero_are_zero(string args) => Assert.Equal("0", Run.Value(args));

    [Fact] // R5-AERO-2/4: ordinary roots and refusals unchanged
    public void Ordinary_roots_and_refusals_still_hold()
    {
        Close("root \"x^2-2\" 1", Math.Sqrt(2), 1e-12);
        Close("root \"x - 0.3 sin(x) - 1\" 1", 1.288091313212, 1e-11);
        Refuses("root \"exp(-x)\" 0", ExitCodes.CalculationError, "underflows or cancels");
        Refuses("root \"x^2+1\" 1", ExitCodes.CalculationError, "No root found");
    }

    [Theory] // R5-AERO (missing capability): limits at infinity
    [InlineData("limit \"(1 + 1/x)^x\" inf", Math.E, 1e-7)]
    [InlineData("limit \"(2x+1)/(x-3)\" inf", 2, 1e-9)]
    [InlineData("limit \"atan(x)\" (-inf)", -Math.PI / 2, 1e-9)]
    [InlineData("limit \"sqrt(x^2+x)-x\" inf", 0.5, 1e-9)]
    public void Limits_at_infinity(string args, double expected, double relative) => Close(args, expected, relative);

    [Fact]
    public void Limits_at_infinity_that_dont_exist_are_refused()
    {
        Refuses("limit x inf", ExitCodes.CalculationError, "infinite");
        Refuses("limit \"sin(x)\" inf", ExitCodes.CalculationError, "oscillates");
    }

    [Fact] // R5-AERO-10: an integral that underflows says so, not that f was 0
    public void An_underflowing_integral_says_why()
    {
        var r = Run.Calc("integrate x 0 1e-310");
        Assert.Equal("0", r.Out.Trim());
        Assert.Contains("below the smallest double", r.Err, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- distributions and special functions

    [Theory] // R5-SEC-2: pchisq at huge df (R; mpmath checked Temme's expansion to 5e-14)
    [InlineData("pchisq(1e15, 1e15)", 0.50000000594708, 1e-12)]
    [InlineData("pchisq(19990, 20000)", 0.481386185451977, 1e-13)]
    [InlineData("pchisq(15000, 20000)", 3.55865363657436e-166, 1e-12)]
    [InlineData("qchisq(0.975, 1e5)", 100878.4153056656, 1e-14)]
    [InlineData("qchisq(0.025, 2e4)", 19609.9049345204, 1e-14)]
    [InlineData("qchisq(1e-10, 5e4)", 48014.6031664005, 1e-14)]
    public void Chi_square_at_large_df(string expression, double expected, double relative) => Close($"\"{expression}\"", expected, relative);

    [Fact] // R5-SEC-2: and fast: a recursion of 256 calls finishes well inside a second
    public void Chi_square_at_huge_df_is_constant_time()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("0.50000000594708", Run.Value("'f(x)=if(x<1,pchisq(1e15,1e15),f(x-1)+f(x-1)*0); f(8)'"));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
    }

    [Theory] // R5-PHARMA-6: pt deep tails at large df (mpmath betainc)
    [InlineData("pt(-21.2758659854906, 1e6)", 1.0000000000003905e-100, 1e-12)]
    [InlineData("pt(-11.076865001835902, 352000775.090817)", 8.1231806363240039e-29, 1e-12)]
    [InlineData("pt(1.96, 1e10)", 0.97500210483791516, 1e-14)]
    [InlineData("qt(1e-300, 1e6)", -37.05982087277439518, 1e-12)]
    public void Student_t_tails_at_large_df(string expression, double expected, double relative) => Close($"\"{expression}\"", expected, relative);

    [Theory] // R5-PHARMA-3: a quantile beyond the double range is an overflow error (R: -Inf), not a capped value
    [InlineData("qt(0.001, 0.005)")]
    [InlineData("qt(0.999, 0.005)")]
    [InlineData("qt(0.01, 0.005)")]
    public void Overflowing_t_quantiles_are_errors(string expression) => Refuses($"\"{expression}\"", ExitCodes.CalculationError, "overflow");

    [Fact] // R5-PHARMA-3: representable quantiles at tiny df are unchanged (R)
    public void Representable_t_quantiles_at_tiny_df() => Close("\"qt(0.01, 0.01)\"", -3.96044013715220e168, 1e-12);

    [Theory] // R5-PHARMA-2, R5-PHARMA-7 (mpmath)
    [InlineData("erf(1e-160)", 1.128379167095513e-160, 1e-15)]
    [InlineData("erf(1e-300)", 1.1283791670955126e-300, 1e-15)]
    [InlineData("erf(-1e-200)", -1.1283791670955126e-200, 1e-15)]
    [InlineData("erf(1e-20)", 1.1283791670955126e-20, 1e-15)]
    [InlineData("erfc(26)", 5.663192408856143e-296, 2e-15)]
    [InlineData("erfc(15)", 7.212994172451206e-100, 2e-15)]
    [InlineData("lgamma(2.5)", 0.28468287047291916, 2e-15)]
    [InlineData("lgamma(1.0000001)", -5.772155829918507e-8, 1e-13)]
    public void Special_functions_at_extremes(string expression, double expected, double relative) => Close($"--full-precision \"{expression}\"", expected, relative);

    [Fact] // R5-PHARMA-7
    public void Lgamma_is_zero_at_one_and_two()
    {
        Assert.Equal("0", Run.Value("\"lgamma(1)\""));
        Assert.Equal("0", Run.Value("\"lgamma(2)\""));
    }

    // ---------------------------------------------------------------- headers and data files

    [Fact] // R5-PHARMA-1: text over numbers is a header, with a note
    public void Number_like_headers_are_headers()
    {
        // Round 7 (R7-PHARMA-1, R7-ENG-1): a first row of names and numbers is ambiguous in a file, and refused
        // until --header or --no-header says which; with --header the round 5 answers hold.
        var yr = File("yr.csv", "subj,2023,2024\n1,10,20\n2,30,40\n");
        var r = Run.Calc($"sum -i {yr} --column 3");
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("could be a header or data", r.Err, StringComparison.Ordinal);
        Assert.Equal("60", Run.Value($"sum -i {yr} --column 3 --header"));
        Assert.Equal("20", Run.Value($"mean -i {yr} --column 2 --header"));
        Assert.Equal("60", Run.Value($"sum -i {yr} --column 2024"));
        Assert.Equal("10\n10", Run.Value($"map \"x3 - x2\" -i {yr} --header"));
        Assert.Equal("10", Run.Value($"sum -i {File("pk.csv", "time,0.5,1,2\n1,10,20,30\n")} --column 0.5 --header")); // by name: --column 2 is ambiguous (R7-PHARMA-2)
        Assert.Equal("8", Run.Value($"sum -i {File("t.csv", "Time,1e3\n1,3\n2,5\n")} --column 1e3"));
    }

    [Fact] // R5-PHARMA-1 kept R4-PU-1: numbers over numbers is still data
    public void Numbers_over_numbers_are_data() => Assert.Equal("6", Run.Value("sum --column 2", "1,2\n3,4\n"));

    [Fact] // R5-PU-1: whitespace text with a header row, by number and by name
    public void Text_headers_from_ps_and_df()
    {
        const string ps = "  PID   RSS COMM\n    1  1000 launchd\n    2  2500 kernel\n";
        Assert.Equal("3500", Run.Value("sum --column 2", ps));
        Assert.Equal("3500", Run.Value("sum --column RSS", ps));
        Assert.Equal("60", Run.Value("sum --column 3 --header", "subj 2023 2024\n1 10 20\n2 30 40\n")); // R6-PU-1: text needs --header here
    }

    [Fact] // R5-CLI-5, R5-PU-7: a column or field that doesn't exist is an error
    public void Missing_columns_and_fields_are_errors()
    {
        Refuses("sum --column 5", ExitCodes.Usage, "No line has a column 5", "1 10\n2 20\n");
        Refuses("map x --column 5", ExitCodes.Usage, "No line has a column 5", "1 10 100\n");
        Refuses($"sum -i {File("j.json", "[{\"a\":1},{\"a\":2}]")} --field b", ExitCodes.Usage, "no record has the field 'b'");
        Assert.Equal("1", Run.Value($"sum -i {File("j.jsonl", "{\"a\":1}\n{\"a\":null}\n{\"b\":3}\n")} --field a"));
        Refuses("sum --column 0", ExitCodes.Usage, "numbers start at 1", "1 2\n");
    }

    [Fact] // R5-CLI-4: text with several columns isn't pooled for a single-sample statistic
    public void Text_columns_are_not_pooled() => Refuses("mean --column 1,2", ExitCodes.Usage, "would be pooled", "1 10\n2 20\n");

    [Fact] // R5-ENG-2: semicolon, tab and sep= files
    public void Csv_separators_are_detected()
    {
        var semi = Run.Calc($"sum -i {File("pumps.csv", "Tag;Flow;Head\nP-1;500;120\nP-2;250;80\n")} --column Flow");
        Assert.Equal("750", semi.Out.Trim());
        Assert.Contains("read with ';' as the delimiter", semi.Err, StringComparison.Ordinal);
        Assert.Equal("200", Run.Value($"sum -i {File("tabs.csv", "Flow\tHead\n500\t120\n250\t80\n")} --column Head"));
        Assert.Equal("3\n7", Run.Value($"map \"A+B\" -i {File("sep.csv", "sep=;\nA;B\n1;2\n3;4\n")}"));
    }

    [Fact] // R5-ENG-3, R5-ENG-4: a units row and comment rows are left out
    public void Units_rows_and_comment_rows_are_skipped()
    {
        var units = File("u.csv", "Tag,Flow,Head\n,gpm,ft\nP-1,500,120\nP-2,250,80\n");
        var r = Run.Calc($"sum -i {units} --column Flow");
        Assert.Equal("750", r.Out.Trim());
        Assert.Contains("is read as units", r.Err, StringComparison.Ordinal);
        Assert.Equal("60000\n20000", Run.Value($"map \"Flow*Head\" -i {File("b.csv", "Tag,Flow,Head\n[-],[gpm],[ft]\nP-1,500,120\nP-2,250,80\n")}"));
        var mid = File("mid.csv", "Flow,Head\n10,2\n# pump 2 out\n20,3\n");
        Assert.Equal("30", Run.Value($"sum -i {mid} --column Flow"));
        Assert.Equal("20\nNA\n60", Run.Value($"map \"Flow*Head\" -i {mid}"));
    }

    [Fact] // R5-ENG-5: the decimal-comma hint says how to convert
    public void Decimal_commas_get_a_useful_hint() =>
        Refuses($"map \"Flow*Head\" -i {File("dec.csv", "Flow;Head\n500;36,6\n")}", ExitCodes.Input, "A decimal comma isn't supported");

    // ---------------------------------------------------------------- alignment

    [Fact] // R5-PU-3, R5-CLI-6: per-number operations keep one output line per input line
    public void Per_number_operations_give_na_in_place()
    {
        var r = Run.Calc("sqrt --skip-invalid", "4\nfoo\n\nNA\n9\n");
        Assert.Equal(("2\nNA\nNA\nNA\n3\n", 0), (r.Out, r.Code));
        Assert.Contains("gave NA (--skip-invalid)", r.Err, StringComparison.Ordinal);
        Assert.Equal("{\"result\":2}\n{\"result\":null}\n{\"result\":3}", Run.Value("sqrt --skip-invalid -o json", "4\nfoo\n9\n"));
        var pairs = Run.Calc("distance 0 0 - - --skip-invalid", "3 4\n3\n\n5 x\n6 8\n");
        Assert.Equal("5\nNA\nNA\nNA\n10\n", pairs.Out);
    }

    [Fact] // R5-PHARMA-4: #N/A in text and a quoted empty cell are missing values
    public void Missing_spellings_are_counted()
    {
        Assert.Contains("\"missing\":1", Run.Value("stats -o json", "1\n#N/A\n3\n"), StringComparison.Ordinal);
        Assert.Contains("\"missing\":1", Run.Value($"stats -i {File("q.csv", "conc\n1\n\"\"\n2\n")} -o json"), StringComparison.Ordinal);
    }

    [Fact] // R5-PHARMA-5: map over CSV gives NA for blank and comment rows
    public void Csv_map_keeps_blank_rows_in_place()
    {
        Assert.Equal("3\nNA\n7", Run.Value("map \"a+b\"", "a,b\n1,2\n\n3,4\n"));
        Assert.Equal("2\nNA\nNA\n8", Run.Value("map \"x*2\" --skip-invalid", "x\n1\n\n#c\n4\n"));
    }

    // ---------------------------------------------------------------- statements and lines

    [Fact] // R5-CLI-1, R5-PU-4, R5-PHARMA-8: every statement prints
    public void Every_statement_prints_its_result()
    {
        Assert.Equal("2\n3", Run.Value("\"sqrt(4); sqrt(9)\""));
        Assert.Equal("4\n5", Run.Value(["4\n5"]));
        Assert.Equal("{\"result\":1}\n{\"result\":2}", Run.Value("-o json \"1; 2\""));
        Assert.Equal("9", Run.Value("\"x = 3; x^2\""));
        Assert.Equal("1\n2\n6", Run.Value("", "1; 2\nx=5; x+1\n"));
        var r = Run.Calc("\"2; sqrt(-1)\"");
        Assert.Equal(("2\n", ExitCodes.CalculationError), (r.Out, r.Code));
    }

    [Theory] // R5-CLI-2: continuation inside one argument; a sign continues only with a space
    [InlineData("1\n+ 2", "3")]
    [InlineData("1\n- 2", "-1")]
    [InlineData("100\n+ 20\n- 5", "115")]
    [InlineData("4\n-3", "4\n-3")]
    [InlineData("(1\n+2)", "3")]
    [InlineData("3 *\n4", "12")]
    public void Continuation_in_an_argument(string text, string expected) => Assert.Equal(expected, Run.Value([text]));

    [Fact] // R5-AERO-3, R5-PU-5: scripts continue an incomplete line and refuse a leading operator
    public void Continuation_in_scripts()
    {
        Assert.Equal("122170", Run.Value("", "mf = 25600 +\n 96570\nmf\n"));
        Assert.Equal("3\n2", Run.Value("", "(1 +\n2)\nmax(1,\n2)\n"));
        Assert.Equal("300", Run.Value("-f -", "total = 100 +\n  50\ntotal * 2\n"));
        Assert.Equal("1\n-2\n3", Run.Value("", "1\n-2\n+3\n"));
        var r = Run.Calc("", "a = 1\n+ 2\na\n");
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("as if it continued an earlier line", r.Err, StringComparison.Ordinal);
        Assert.Equal("NA\n1\n", r.Out);
    }

    [Fact] // R5-CLI-8: the interactive mode continues lines and applies a leading operator to ans
    public async Task Interactive_continuation_and_ans()
    {
        var home = Directory.CreateTempSubdirectory("calcx-repl-").FullName;
        var io = new FakeIo(null, new Dictionary<string, string?> { ["CALCX_HOME"] = home }, true);
        var s = new Session(io, new Options());
        var keys = new Queue<char>("(1 +\n2)\n10\n+ 5\n* 2\n:quit\n");
        await Repl.RunAsync(s, new Keys(keys));
        Assert.Contains("3\n10\n15\n30\n", io.Output, StringComparison.Ordinal);
        Assert.Equal("", io.Errors);
    }

    private sealed class Keys(Queue<char> keys) : IKeyConsole
    {
        public ConsoleKeyInfo ReadKey() => keys.Count == 0 ? new('\u0004', ConsoleKey.D, false, false, true)
            : keys.Dequeue() is var c && c == '\n' ? new('\r', ConsoleKey.Enter, false, false, false) : new(c, ConsoleKey.A, false, false, false);

        public void Write(string text)
        {
        }
    }

    [Fact] // R5-PU-6: a value then a signed number is refused, with the spaced form
    public void A_value_and_a_signed_number_are_refused()
    {
        Refuses("5 -3", ExitCodes.Usage, "a value and a signed number");
        Assert.Equal("2", Run.Value("5 - 3"));
        Assert.Equal("-2", Run.Value("-5 + 3"));
        Assert.Equal("-1", Run.Value("max -1 -2"));
    }

    [Fact] // R5-PU-8: '-' in a scalar slot before literal data is refused
    public void A_placeholder_in_the_p_slot_is_refused()
    {
        var data = string.Concat(Enumerable.Range(1, 100).Select(i => $"{i}\n"));
        Refuses("percentile - 95", ExitCodes.Usage, "put '-' last", data);
        Assert.Equal("95.05", Run.Value("percentile 95 -", data));
    }

    // ---------------------------------------------------------------- output, units, messages

    [Theory] // R4-PHARMA-11: -p from 1e15 doesn't print made-up digits
    [InlineData("-p 2 4e15/3", "1.33333333333333e15")]
    [InlineData("-p 2 1e15", "1000000000000000.00")]
    [InlineData("-p 2 1e14/3", "33333333333333.33")]
    public void Precision_above_1e15(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R5-CLI-3, R5-PU-2: operation forms keep big integers exact (python)
    [InlineData("abs 9007199254740993", "9007199254740993")]
    [InlineData("abs -12345678901234567891", "12345678901234567891")]
    [InlineData("floor 12345678901234567891", "12345678901234567891")]
    [InlineData("round 9007199254740993", "9007199254740993")]
    [InlineData("abs 2^63", "9223372036854775808")]
    [InlineData("clamp 12345678901234567891 0 99999999999999999999", "12345678901234567891")]
    public void Operation_forms_stay_exact(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact] // R5-PU-2: per-number streams too
    public void Streamed_big_integers_stay_exact() => Assert.Equal("12345678901234567891", Run.Value("floor", "12345678901234567891\n"));

    [Fact] // R5-AERO-9: stats survives a field that overflows
    public void Stats_with_an_overflowing_field()
    {
        var r = Run.Calc("stats 1 2 3 4 1e300 -o json");
        Assert.Equal(0, r.Code);
        Assert.Contains("\"mean\":2e+299", r.Out.Replace("2E+299", "2e+299", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("\"gcv\":null", r.Out, StringComparison.Ordinal);
        Assert.Contains("overflow", r.Err, StringComparison.Ordinal);
    }

    [Theory] // R5-ENG-1: nothing below absolute zero
    [InlineData("convert -1e-9 K C")]
    [InlineData("convert -459.670000001 F R")]
    public void Below_absolute_zero_is_refused(string args) => Refuses(args, ExitCodes.Usage, "below absolute zero");

    [Theory] // R5-ENG-1: absolute zero itself is fine
    [InlineData("convert -273.15 C K", "0")]
    [InlineData("convert -459.67 F R", "0")]
    public void Absolute_zero_converts(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R5-ENG-6, R5-ENG-7: unit spellings (python: N·m per lbf·ft = 0.7375621492772654)
    [InlineData("convert 1 N.m lbf-ft", 0.7375621492772654)]
    [InlineData("convert 1 kN.m Nm", 1000)]
    [InlineData("convert 1 N⋅m Nm", 1)]
    [InlineData("convert 1 lb·ft Nm", 1.3558179483314004)]
    [InlineData("convert 250 N/mm² ksi", 36.259434432552304)]
    [InlineData("convert 10 m³/h L/s", 2.7777777777777777)]
    [InlineData("convert 14.7 psia kPa", 101.35293220957491)]
    public void Unit_spellings(string args, double expected) => Close(args, expected, 1e-13);

    [Fact] // R5-CLI-7: hints for units in an expression and JSON read as text
    public void Hints_point_to_the_right_tool()
    {
        Refuses("'5 km to mi'", ExitCodes.Usage, "calcx convert <value> km <unit>");
        Refuses($"sum -i {File("jl", "{\"a\":1}\n")}", ExitCodes.Input, "--field <name>");
        Refuses("--bogus 1", ExitCodes.Usage, "Unrecognized option '--bogus'");
    }

    [Fact] // R5-ENG-8: duplicate names are listed, not "(none)"
    public void Duplicate_column_names_are_listed() => Refuses("map Q", ExitCodes.Usage, "T_in (several columns)", "T-in,T_in\n1,2\n");

    // ---------------------------------------------------------------- security

    [Theory] // R5-SEC-1, R5-SEC-8: exact division, mod, lcm and ncr are charged by size, so these stop
    [InlineData("'A = 10^99999; B = 10^49999 + 7; f(x) = if(x < 1, idiv(A, B) % 2, f(x-1) + f(x-1)); f(12)'")]
    [InlineData("'A = 10^99999; B = 10^49999 + 7; f(x) = if(x < 1, floor(A / B) % 2, f(x-1) + f(x-1)); f(12)'")]
    [InlineData("'A = 10^99999; B = 10^49999 + 7; f(x) = if(x < 1, mod(A, B) % 2, f(x-1) + f(x-1)); f(12)'")]
    [InlineData("'f(x)=if(x<1,ncr(1020,510)%2,f(x-1)+f(x-1)); f(23)'")]
    public void Big_integer_division_is_charged(string args)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Refuses(args, ExitCodes.Limit, "evaluation steps");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"took {watch.Elapsed}");
    }

    [Fact] // R5-SEC-4: the unnamed-column check is linear in the row, not the header
    public void Wide_headers_with_short_rows_are_linear()
    {
        var csv = File("trail.csv", "a" + new string(',', 60_000) + "\n" + string.Concat(Enumerable.Repeat("1\n", 20_000)));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("20000", Run.Value($"sum -i {csv}"));
        Assert.Equal(20_000, Run.Value($"map a -i {csv}").Split('\n').Length);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"took {watch.Elapsed}");
    }
}
