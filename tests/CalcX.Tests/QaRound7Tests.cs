using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 7 (docs/qa/round-7.md). Reference values come from python3, mpmath and R, not
/// from calcx.
/// </summary>
public sealed class QaRound7Tests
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
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-r7-").FullName, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    // ---------------------------------------------------------------- headers and rows

    [Theory] // R7-PHARMA-1, R7-ENG-1/2/3: a first row of names and numbers in a file asks
    [InlineData("S001,0,1.5,4.1,8.2\nS002,0,1.1,5.1,4.4\nS003,0,2.2,3.3,1.1\n")]
    [InlineData("subject,0.5,1,2,4\nS001,1,5,10,20\nS002,3,2,1,0.5\n")]
    [InlineData("AHU-1,TBD,1.5\nAHU-2,2400,2.0\nAHU-3,800,0.75\n")]
    [InlineData("sch,2,3,4\nSTD,0.154,0.216,0.237\nXS,0.218,0.300,0.337\n")]
    [InlineData("P-101,10,20,30\nP-102,30,20,10\nP-103,12,11,9\n")]
    [InlineData("S001,BLQ\nS002,12\n")]
    public void Ambiguous_first_rows_ask(string csv) =>
        Refuses($"sum -i {File("a.csv", csv)} --column 2", ExitCodes.Usage, "could be a header or data");

    [Fact] // R7-PHARMA-1, R7-ENG-1: the answer once asked (python sums)
    public void Header_options_settle_ambiguous_rows()
    {
        var y1 = File("y1.csv", "AHU-1,TBD,1.5\nAHU-2,2400,2.0\nAHU-3,800,0.75\n");
        Assert.Equal("4.25", Run.Value($"sum -i {y1} --column 3 --no-header"));
        var wide = File("wide.csv", "subject,0.5,1,2,4\nS001,1,5,10,20\nS002,3,2,1,0.5\n");
        Assert.Equal("2", Run.Value($"mean -i {wide} --column 0.5 --header"));
    }

    [Fact] // R7-PU-3: piped tool output of the same shape is data, silently
    public void Piped_tool_output_is_data()
    {
        var r = Run.Calc("sum --column 1", "100\tsrc\n52\tzz\n");
        Assert.Equal(("152", ""), (r.Out.Trim(), r.Err));
    }

    [Fact] // R7-PHARMA-2: a numeric --column that is also another column's name
    public void Numeric_column_names_are_ambiguous()
    {
        var wide = File("w.csv", "subject,0.5,1,2,4\nS001,12,20,15,8\n");
        Refuses($"mean -i {wide} --column 4 --header", ExitCodes.Usage, "--column 4 is ambiguous");
        Assert.Equal("8", Run.Value($"mean -i {wide} --column _4 --header"));
        Assert.Equal("999.8", Run.Value($"sum -i {File("z.csv", "fluid,0,20\nwater,999.8,998.2\n")} --column 0 --header"));
    }

    [Fact] // R7-PHARMA-4/5, R7-ENG-6: comment rows
    public void Comment_rows()
    {
        var r = Run.Calc("sum --column 2", "time,conc\n1,2\n# 3,4\n");
        Assert.Equal("2", r.Out.Trim());
        Assert.Contains("# comment rows are left out", r.Err, StringComparison.Ordinal);
        Refuses($"count -i {File("h.csv", "flow\n10\n#50\n20\n")}", ExitCodes.Input, "'#50'");
        Assert.Equal("1", Run.Value($"sum -i {File("e.csv", "# exported, rev B\nflow,head\n1,2\n")} --column flow"));
    }

    [Theory] // R7-ENG-5: units rows in any case, and with a tag cell
    [InlineData("Tag,Flow,Head\n,GPM,FT\nP-1,500,120\n")]
    [InlineData("Tag,Flow,Head\ntag,gpm,ft\nP-1,500,120\n")]
    [InlineData("Tag,Flow,Head\n-,gpm,ft\nP-1,500,120\n")]
    public void Units_rows_are_recognised(string csv) => Assert.Equal("500", Run.Value($"sum -i {File("u.csv", csv)} --column Flow"));

    [Fact] // R7-ENG-4: decimal commas between semicolons are refused, not misread
    public void Decimal_commas_with_semicolons_are_refused() =>
        Refuses($"sum -i {File("dc.csv", "10,5;30,2\n20,5;28,1\n")} --column 1", ExitCodes.Input, "decimal commas separated by ';'");

    [Fact] // R7-PU-1: rows one item wider than the header count names from the right (free; awk $3)
    public void Free_style_headers_align_from_the_right()
    {
        const string free = "               total        used        free\nMem:        16316412     2830500    10101020\nSwap:        2097148           0     2097148\n";
        Assert.Equal("2830500", Run.Value("sum --column used", free));
    }

    [Fact] // R7-PU-2: no width note on ps-style output
    public void No_width_noise() =>
        Assert.Equal("", Run.Calc("sum --column RSS", "  PID   RSS COMM\n 1 1000 /bin/a -x -y\n 2 2500 b\n").Err);

    [Fact] // R7-CLI-4/5, R7-PHARMA-9, R7-ENG-8: header options are consistent
    public void Header_options_are_consistent()
    {
        Refuses("--header --no-header sum", ExitCodes.Usage, "contradict each other", "v\n1\n");
        Refuses("--header", ExitCodes.Usage, "need an operation or map", "1\n2\n");
        Refuses("--header sqrt 4", ExitCodes.Usage, "describe input data", null);
        Refuses("sum --field a --header", ExitCodes.Usage, "JSON has no header row", "[{\"a\":1}]");
        Refuses("--skip-invalid", ExitCodes.Usage, "need an operation or map", "1\n");
    }

    [Fact] // R7-CLI-8: map binds whitespace header names with --header, and names the first unknown name
    public void Map_uses_text_header_names()
    {
        Assert.Equal("6\n20", Run.Value("map \"p*q\" --header", "p q\n2 3\n4 5\n"));
        Refuses("map \"p*q\"", ExitCodes.Usage, "unknown name 'p'", "p q\n2 3\n");
    }

    // ---------------------------------------------------------------- NA and --check

    [Theory] // R7-CLI-1: NA fails --check
    [InlineData("isprime --check", "NA\n")]
    [InlineData("--check sqrt", "4\nNA\n")]
    [InlineData("--check sqrt --skip-invalid", "foo\n")]
    public void Na_is_not_true(string args, string input) => Assert.Equal(ExitCodes.CalculationError, Run.Calc(args, input).Code);

    [Fact] // R7-CLI-2, R7-PHARMA-6: map gives NA for a missing value, as sqrt does
    public void Map_passes_missing_values_through()
    {
        var r = Run.Calc("map \"x^2\"", "1\nNA\n3\n");
        Assert.Equal(("1\nNA\n9\n", 0), (r.Out, r.Code));
        Assert.Contains("had a missing value and gave NA", r.Err, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- calculus

    [Theory] // R7-AERO-1, -5, -8, -9: limits (python, mpmath)
    [InlineData("limit \"5 + 1e9/x\" inf", 5, 1e-9)]
    [InlineData("limit \"1 + 1e14/x\" inf", 1, 1e-9)]
    [InlineData("limit \"(cos(x)-1+x^2/2)/x^4\" 0", 1.0 / 24, 1e-4)]
    [InlineData("limit \"(cosh(x)-1-x^2/2)/x^4\" 0", 1.0 / 24, 1e-4)]
    [InlineData("limit \"(x - sin(x) - x^3/6)/x^5\" 0", -1.0 / 120, 1e-4)]
    [InlineData("limit \"x^(1/ln(x))\" 0 right", Math.E, 1e-9)]
    [InlineData("limit \"tanh(x)\" inf", 1, 0)]
    [InlineData("limit \"tanh(x)\" (-inf)", -1, 0)]
    [InlineData("limit \"1 - exp(-x)\" inf", 1, 1e-12)]
    [InlineData("limit \"2 - exp(x)\" (-inf)", 2, 1e-12)]
    [InlineData("limit \"3 + 2*sin(x/7)/(x/7)\" inf", 3, 1e-9)]
    [InlineData("limit \"(x^2+3*x)/(x^2+100*sqrt(x))\" inf", 1, 1e-6)]
    [InlineData("limit \"-1230.7 - 6.67*sin(x/90)/(x/90)\" inf", -1230.7, 1e-9)]
    [InlineData("limit \"-0.0057226 + -9.5*sqrt(abs((x-45.44)/0.314))\" 45.44", -0.0057226, 1e-12)]
    [InlineData("limit \"(exp(x)-1-x)/x^2\" 0", 0.5, 1e-9)]
    [InlineData("limit \"(1+x)^(1/x)\" 0", Math.E, 1e-6)]
    [InlineData("limit \"(2^x-1)/x\" 0", 0.6931471805599453, 1e-6)]
    public void Limits(string args, double expected, double relative) => Close(args, expected, relative);

    [Fact] // R7-AERO-5: slow logarithmic approaches are refused, not "infinite"
    public void Slow_limits_are_refused_honestly() =>
        Refuses("limit \"1 + 1/ln(x)\" 0 right", ExitCodes.CalculationError, "converges too slowly");

    [Theory] // R7-AERO-2: roots aren't rounded to non-roots (mpmath: 636620π, …)
    [InlineData("root \"sin(x)\" 2e6", 2000000.715128, 1e-12)]
    [InlineData("root \"sin(x)\" 1e6", 999990.9327862, 1e-12)]
    [InlineData("root \"sin(x/1000)\" 1e9", 999990932.7862, 1e-12)]
    public void Roots_far_out(string args, double expected, double relative) => Close(args, expected, relative);

    [Theory] // R7-AERO-6: double roots within rounding are accepted, with a note
    [InlineData("root \"(x^2-2)^2\" 1", 1.4142135623730951)]
    [InlineData("root \"(exp(x)-3)^2\" 1", 1.0986122886681098)]
    [InlineData("root \"(x^3-10)^2\" 1", 2.154434690031884)]
    public void Double_roots_within_rounding(string args, double expected)
    {
        var r = Run.Calc(args);
        Assert.True(Math.Abs(double.Parse(r.Out.Trim(), CultureInfo.InvariantCulture) - expected) <= 1e-7 * expected, r.Out);
        Assert.Contains("a double root to within rounding", r.Err, StringComparison.Ordinal);
    }

    [Theory] // R7-AERO-7: staircases and cancellation aren't precise roots (true root 0; for cosh(x) − 1 − 1e-20, whose
    // root 1.4e-10 is lost in f's rounding, see QaRound8CalculusTests: refused, not 0)
    [InlineData("root \"(1+x)^3 - 1 - 3*x - 3*x^2\" 0.1")]
    public void Staircase_roots_are_zero_to_their_precision(string args) => Assert.Equal("0", Run.Value(args));

    [Theory] // R7-AERO-3: derivatives through cancellation (mpmath)
    [InlineData("derivative \"1 - cos(x)\" 1e-4", 9.99999998e-5, 1e-8)]
    [InlineData("derivative \"ln(1 + (x/3400.0)^2)\" 0.0503147", 8.70496540e-9, 1e-6)]
    [InlineData("derivative \"sqrt(1+x^2) - 1\" 1e-4", 9.99999995e-5, 1e-8)]
    public void Derivatives_through_cancellation(string args, double expected, double relative) => Close(args, expected, relative);

    [Fact] // R7-AERO-10, R7-SEC-3: saturation refused at any distance; a constant far out is 0
    public void Saturation_and_far_constants()
    {
        Refuses("derivative \"tanh(x)\" 60", ExitCodes.CalculationError, "smaller than f's rounding noise");
        Assert.Equal("0", Run.Value("derivative 5 1e301"));
    }

    [Fact] // kinks keep their own message after the round 7 noise probes
    public void Kinks_still_name_both_slopes() =>
        Refuses("derivative \"abs(x-16.37)\" 16.37", ExitCodes.CalculationError, "slopes from the left and the right differ");

    // ---------------------------------------------------------------- numbers and output

    [Fact] // R7-PHARMA-3 (R): pt at exactly df = 1e4 uses Hill's expansion
    public void Student_t_at_the_hill_boundary() => Close("--full-precision \"pt(-5, 10000)\"", 2.9151633068313211e-07, 1e-13);

    [Fact] // R7-PHARMA-7: an overflowing sum says overflow
    public void Sum_overflow_is_named() => Refuses("sum 1.79e308 1.78e308", ExitCodes.CalculationError, "overflow");

    [Theory] // R7-PU-5 (python)
    [InlineData("pv 1000 0.01 70700", 3.01212899845979e-303, 1e-12)]
    [InlineData("pv 1000 0.05 10", 613.9132535407591, 1e-12)]
    public void Present_values_at_long_terms(string args, double expected, double relative) => Close(args, expected, relative);

    [Theory]
    [InlineData("fv 1000 0.01 72000")]
    [InlineData("compound 1000 0.05 1e5")]
    public void Future_values_overflow_honestly(string args) => Refuses(args, ExitCodes.CalculationError, "overflow");

    [Fact] // R7-ENG-10 (python Fraction 5/9)
    public void Rankine_to_kelvin_is_exact() => Assert.Equal("0.5555555555555556", Run.Value("--full-precision convert 1 R K"));

    // ---------------------------------------------------------------- messages

    [Fact] // R7-CLI-3, R7-CLI-7, R7-ENG-9
    public void Messages()
    {
        var r = Run.Calc(["72%\n3"]);
        Assert.Contains("end of line", r.Err, StringComparison.Ordinal);
        Assert.Contains("'%' is the remainder operator", r.Err, StringComparison.Ordinal);
        Refuses("1e3 / 2 -1", ExitCodes.Usage, "calcx \"1e3 / 2 - 1\"");
        Assert.Equal("2", Run.Value(["5", "- 3"]));
    }

    // ---------------------------------------------------------------- security

    [Fact] // R7-SEC-1: heavy built-ins are charged by time, so this stops at the step limit
    public void Heavy_builtins_are_charged()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Refuses("\"f(n)=if(n<1, qchisq(1e-300, 1e-3+x), f(n-1)+f(n-1)); x=0.1; f(22)\"", ExitCodes.Limit, "evaluation steps");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(60), $"took {watch.Elapsed}");
    }

    [Fact] // R7-SEC-2: an over-long script line starting with an operator is refused before it is split
    public void Long_operator_lines_are_refused() =>
        Refuses("", ExitCodes.Usage, "longer than 10,000 characters", "1\n" + string.Concat(Enumerable.Repeat("+ 1 ", 5_000)) + "\n");

    [Fact] // R7-SEC-4: line and paragraph separators are escaped in messages
    public void Line_separators_are_escaped() =>
        Assert.Contains("\\u2028", Run.Calc("sum --column 2", "x\u2028y,5\n1,2\n").Err, StringComparison.Ordinal);
}
