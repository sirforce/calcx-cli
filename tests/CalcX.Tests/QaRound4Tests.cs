using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 4 (docs/qa/round-4.md). Reference values come from python3, mpmath, SciPy and R,
/// not from calcx. A closed stdin is checked by eng/smoke-test.sh on the native binary.
/// </summary>
public sealed class QaRound4Tests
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

    // ---------------------------------------------------------------- calculus

    [Theory] // R4-AERO-1: smooth functions at ordinary points aren't kinks (python: exact derivatives)
    [InlineData("derivative \"x^2\" 16.37", 32.74)]
    [InlineData("derivative \"7*x^2+3\" 14.4", 201.6)]
    [InlineData("derivative \"1000*sqrt(x)\" 6000", 6.454972243679028)]
    [InlineData("derivative \"sqrt(398600.4418*(2/x-1/26600))\" 6578", -0.0008938681284)]
    [InlineData("derivative \"sin(1000*x)\" 1.1", 903.6534795)]
    [InlineData("derivative \"gamma(x)\" 2.5", 0.9347345216)] // mpmath
    public void Smooth_points_are_differentiable(string args, double expected) => Close(args, expected, 1e-8);

    [Fact] // R4-AERO-1: real kinks are still caught
    public void Kinks_are_still_refused()
    {
        Refuses("derivative \"abs(x-16.37)\" 16.37", ExitCodes.CalculationError, "slopes from the left and the right differ");
        Refuses("derivative \"max(x, 2x-16.37)\" 16.37", ExitCodes.CalculationError, "slopes from the left and the right differ");
    }

    [Theory] // R4-AERO-2, R4-AERO-7: below the rounding noise, or beyond the precision of x, it says so
    [InlineData("derivative \"tanh(x)\" 18", "smaller than f's rounding noise")]
    [InlineData("derivative \"atan(x)\" 1e15", "smaller than f's rounding noise")]
    [InlineData("derivative \"sin(x)\" 1e15", "doubles near x are 0.125 apart")]
    public void Unresolvable_slopes_are_explained(string args, string message) => Refuses(args, ExitCodes.CalculationError, message);

    [Theory] // R4-AERO-3: small roots from a far guess
    [InlineData("root \"x - 3e-20\" 1", 3e-20)]
    [InlineData("root \"x - 1e-100\" 1", 1e-100)]
    [InlineData("root \"x - 1e-300\" 1", 1e-300)]
    public void Small_roots_from_far_guesses(string args, double expected) => Close(args, expected, 1e-12);

    [Theory] // R4-AERO-4: zeros that are only underflow or cancellation aren't roots
    [InlineData("root \"exp(-x)\" 0")]
    [InlineData("root \"exp(-x)\" 1 1000")]
    [InlineData("root \"1 - 1/(1+exp(-x))\" 0")]
    public void Underflow_is_not_a_root(string args) => Refuses(args, ExitCodes.CalculationError, "underflows or cancels");

    [Fact]
    public void Multiple_roots_still_round_to_zero() => Assert.Equal("0", Run.Value("root \"x^2\" 1"));

    // ---------------------------------------------------------------- distributions (R 4.6; mpmath where R is off)

    [Theory] // R4-PHARMA-1, R4-PHARMA-2, R4-PHARMA-6
    [InlineData("pt(-8.930, 1000)", 1.0017394725504031e-18, 1e-11)]
    [InlineData("qt(1e-18, 1000)", -8.9302076015186778, 1e-12)]
    [InlineData("qt(1e-300, 1000)", -54.291388553051739, 1e-12)]
    [InlineData("qt(1e-17, 1e5)", -8.4953466507719781, 1e-10)]
    [InlineData("qt(1-1e-14, 100)", 8.9476906033314112, 1e-12)]
    [InlineData("qt(0.3, 0.01)", -768454187044717985792.0, 1e-12)]
    [InlineData("qt(0.3, 0.005)", -8.3003166760523923e+42, 1e-12)]
    [InlineData("qt(0.6, 0.005)", 853782679967662080.0, 1e-12)]
    [InlineData("qchisq(0.5, 1e7)", 9999999.3333333414, 1e-14)]
    [InlineData("qchisq(0.025, 5e6)", 4993803.9442002969, 1e-14)]
    [InlineData("pchisq(9999999.33333, 1e7)", 0.49999999970192505, 1e-10)]
    [InlineData("pchisq(250, 200)", 0.99062086833117391, 1e-13)]
    public void Distributions_match_r(string expr, double expected, double relative) => Close($"--full-precision \"{expr}\"", expected, relative);

    // ---------------------------------------------------------------- input

    [Fact] // R4-PU-1: a first row with a number in it is data, not a header
    public void First_rows_with_numbers_are_data()
    {
        Assert.Equal("616", Run.Value("sum --column 1", "260\t./docs\n356\t./src\n"));
        Assert.Equal("2", Run.Value("count --column 1", "1\t./a\n2\t./b\n"));
    }

    [Fact] // R4-PHARMA-4: R's write.csv and pandas' to_csv index columns are fine; trailing padding is still checked
    public void Index_columns_are_not_padding()
    {
        Assert.Equal("12", Run.Value("sum --column conc", "\"\",\"time\",\"conc\"\n\"1\",0,5\n\"2\",1,7\n"));
        Assert.Equal("5\n8", Run.Value("map \"t+c\" --input-format csv", ",t,c\n0,0,5\n1,1,7\n"));
        Refuses("mean --column conc", ExitCodes.Input, "a value under a column with no header name", "id,conc,,\n1,2,,\n2,1,5,\n");
    }

    [Fact] // R4-CLI-5, R4-PHARMA-9, R4-PU-4: one sniffing rule, for map too, past comments, with --delimiter
    public void Sniffing_is_shared()
    {
        Assert.Equal("12", Run.Value("sum --column c", "# units\nt,c\n0,5\n1,7\n"));
        Assert.Equal("1.5\n1.5", Run.Value("map \"qty*price\"", "qty,price\n3,0.5\n2,0.75\n"));
        Assert.Equal("4\n6", Run.Value("map \"a*2\"", "{\"a\":2}\n{\"a\":3}\n"));
        Assert.Equal("12", Run.Value("sum --column c --delimiter \";\"", "t;c\n0;5\n1;7\n"));
        Assert.Equal("11", Run.Value("sum --column conc", "conc\n5\n6\n"));
    }

    [Fact] // R4-PHARMA-7: more missing-value spellings, in text too
    public void Missing_value_spellings()
    {
        Assert.Contains("\"missing\":3", Run.Value("stats -o json --column b", "a,b\n1,#N/A\n2,.A\n3,na\n4,5\n"), StringComparison.Ordinal);
        Assert.Equal("4", Run.Value("sum -q", "1\n.\n3\n"));
    }

    [Fact] // R4-PHARMA-3: script lines and per-number values keep their place with NA
    public void Streams_keep_their_place()
    {
        Assert.Equal("1\nNA\n2", Run.Calc("", "1\n1/0\n2\n").Out.Trim());
        Assert.Equal("2\nNA\n3", Run.Calc("sqrt", "4\nfoo\n9\n").Out.Trim());
    }

    // ---------------------------------------------------------------- map

    [Fact] // R4-CLI-1: --column picks fields of text input
    public void Map_column_picks_text_fields() => Assert.Equal("2\n4", Run.Value("map x --column 2", "1 2\n3 4\n"));

    [Fact] // R4-PU-2, R4-PU-3, R4-CLI-6, R4-PHARMA-8: NA for blank lines, missing and invalid values with --skip-invalid
    public void Map_keeps_one_line_per_input_line()
    {
        Assert.Equal("20\nNA\nNA\n40\nNA\n60", Run.Value("map \"x*2\" --skip-invalid", "10\n\n#note\n20\nabc\n30\n"));
        var csv = Run.Calc("map \"a+b\" --skip-invalid --input-format csv", "a,b\n1,\n2,n/a\n3,4\n");
        Assert.Equal(("NA\nNA\n7", 0), (csv.Out.Trim(), csv.Code));
    }

    [Fact] // R4-AERO-6, R4-AERO-8: statements run per record; a function can't shadow a column; absent fields are missing
    public void Map_programs_run_per_record()
    {
        Assert.Equal("61.25\n21780.739252368", Run.Value("map \"q = 0.5*1.225*exp(-alt/8500)*v^2; q\" --input-format csv", "alt,v\n0,10\n1000,200\n"));
        Refuses("map \"h(x)=x^2; h(3)\" --input-format csv", ExitCodes.Usage, "'h' is a column", "h,y\n1,2\n");
        var jsonl = Run.Calc("map \"a*b\" --input-format jsonl", "{\"a\":2,\"b\":3}\n{\"a\":4}\n");
        Assert.Equal(("6\nNA", ExitCodes.Success), (jsonl.Out.Trim(), jsonl.Code)); // not 12 from the previous record's b (NA, round 7)
    }

    [Fact] // R4-CLI-7: map --check reports the real failure
    public void Map_check_reports_failures()
    {
        Refuses("map \"1/x>0\" --check", ExitCodes.Usage, "Division by zero", "6\n0\n7\n"); // --check: an error is 2 or more
        Assert.Equal(0, Run.Calc("map \"x>0\" --check", "6\n7\n").Code);
    }

    // ---------------------------------------------------------------- the expression language and the command line

    [Fact] // R4-CLI-3, R4-AERO-9: parenthesised comparisons are explicit
    public void Grouped_comparisons_are_allowed()
    {
        Assert.Equal("true", Run.Value("\"(1 > 2) == (3 > 4)\""));
        Assert.Equal("true", Run.Value("\"(1<2)<3\""));
        Refuses("\"3 > 2 > 1\"", ExitCodes.Usage, "Chained comparison");
    }

    [Theory] // R4-CLI-8, R4-AERO-5: a newline continues an unfinished expression
    [InlineData("1\n+ 2", "3")]
    [InlineData("(1+\n2)", "3")]
    [InlineData("1+\n2", "3")]
    [InlineData("x=1\n-x", "-1")]
    public void Newlines_continue_unfinished_expressions(string expr, string expected) => Assert.Equal(expected, Run.Value([expr]));

    [Fact] // R4-PHARMA-5: separate arguments that would multiply are refused
    public void Arguments_that_would_multiply_are_refused()
    {
        Refuses("sqrt(4) sqrt(9)", ExitCodes.Usage, "separate arguments");
        Assert.Equal("4", Run.Value("2 + 2"));
    }

    [Fact] // R4-PU-6: a negative expression is a value
    public void Negative_expressions_are_values() => Assert.Equal("0x8000000000000000", Run.Value(["--hex", "--bits", "64", "-(2^63)"]));

    [Fact] // R4-CLI-10: input options with a plain expression are refused the same way
    public void Input_options_need_an_operation()
    {
        Refuses("--skip-invalid 1+1", ExitCodes.Usage, "need an operation or map");
        Refuses("--delimiter , 1+1", ExitCodes.Usage, "need an operation or map");
    }

    [Fact] // R4-PHARMA-11: a rounded value from 1e15 up doesn't look like an exact integer
    public void Rounded_large_values_use_exponent_form() => Assert.Equal("2.25179981368525e15", Run.Value("9007199254740990/4"));

    // ---------------------------------------------------------------- units (scipy.constants)

    [Fact] // R4-ENG-1: CAL is ambiguous (cal or Cal, ×1000)
    public void Cal_in_capitals_is_refused() => Refuses("convert 1 CAL J", ExitCodes.Usage, "Unknown unit 'CAL'");

    [Theory] // R4-ENG-2, R4-ENG-8: tiny temperatures and differences exactly
    [InlineData("convert 1e-27 K R", 1.8e-27)]
    [InlineData("convert 1e-22 R K", 5.555555555555556e-23)]
    [InlineData("convert 0.3 dC dF", 0.54)]
    public void Temperatures_at_the_extremes(string args, double expected) => Close($"--full-precision {args}", expected, 1e-15);

    [Theory] // R4-ENG-3, R4-ENG-5
    [InlineData("convert 1 kN·m N-m", 1000)]
    [InlineData("convert 1 ft·lbf N-m", 1.3558179483314004)]
    [InlineData("convert 1 in-oz N-m", 0.0070615518142195)]
    [InlineData("convert 1 kgf-cm N-m", 0.0980665)]
    [InlineData("convert 1 iwc Pa", 249.08891)]
    [InlineData("convert 1 MBH kW", 0.2930710701722222)]
    [InlineData("convert 1 MGD m3/s", 0.04381263638888889)]
    [InlineData("convert 1 kgf/cm2 kPa", 98.0665)]
    public void Units_added_in_round_four(string args, double expected) => Close(args, expected, 1e-12);

    [Fact] // R4-ENG-4: squared prefixes count (Mm² isn't mm²)
    public void Squared_prefixes_are_checked() => Refuses("convert 1 Mm2 m2", ExitCodes.Usage, "Unknown unit 'Mm2'");

    // ---------------------------------------------------------------- bounded work (security)

    [Fact] // R4-SEC-1: big-integer built-ins are charged; ncr knows its size before computing
    public void Big_integer_builtins_are_charged()
    {
        Refuses("\"ncr(332000, 166000)\"", ExitCodes.CalculationError, "digits, too large for an expression");
        var r = Run.Calc(["a = 2^65535-1; b = 3^41000; f(n) = if(n<1, sign(gcd(a,b)), f(n-1)+f(n-1)); f(40)"]);
        Assert.Equal(ExitCodes.Limit, r.Code);
    }

    [Fact] // R4-SEC-4: ordinary work per record never runs out
    public void Long_streams_keep_working()
    {
        var expr = string.Join("+", Enumerable.Repeat("x", 4900));
        var input = string.Concat(Enumerable.Range(1, 1500).Select(i => $"{i}\n"));
        var r = Run.Calc(["map", expr], input);
        Assert.Equal(0, r.Code);
        Assert.Equal(1500, r.Out.Trim().Split('\n').Length);
    }
}
