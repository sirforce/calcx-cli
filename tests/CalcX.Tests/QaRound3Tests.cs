using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 3 (docs/qa/round-3.md). Reference values come from python3 (math, fractions,
/// decimal), mpmath and R, not from calcx. Output to files (R3-CLI-1) is checked against the native binary by
/// eng/smoke-test.sh, since only a real descriptor shows it.
/// </summary>
public sealed class QaRound3Tests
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

    // ---------------------------------------------------------------- map

    [Fact] // R3-CLI-2: one expression; extra arguments aren't joined into x·x + 1
    public void Map_takes_one_expression() => Refuses("map x x+1", ExitCodes.Usage, "map takes one expression", "1\n2\n");

    [Fact] // R3-PHARMA-1, R3-PU-4, R3-ENG-7: one output line per record, NA for a failed one
    public void Map_output_stays_aligned()
    {
        var r = Run.Calc("map \"1/(x-2)\"", "1\n2\n3\n");
        Assert.Equal("-1\nNA\n1", r.Out.Trim());
        Assert.Equal(ExitCodes.CalculationError, r.Code);
        var csv = Run.Calc("map \"wt/(ht/100)^2\" --input-format csv", "id,wt,ht\n1,70,175\n2,,180\n3,BLQ,170\n4,60,165\n");
        Assert.Equal(4, csv.Out.Trim().Split('\n').Length);
        Assert.Equal(ExitCodes.Input, csv.Code);
    }

    [Fact] // R3-PU-5, R3-PHARMA-2: --skip-invalid gives NA without an error
    public void Map_honours_skip_invalid()
    {
        var r = Run.Calc("map \"wt*2\" --input-format csv --skip-invalid", "wt\n70\nBLQ\n60\n");
        Assert.Equal("140\nNA\n120", r.Out.Trim());
        Assert.Equal(0, r.Code);
    }

    [Theory] // R3-PU-2: exact integers in map (python)
    [InlineData("map \"x % 2\"", "9007199254740993", "1")]
    [InlineData("map \"x * 2^64 + 1\"", "3", "55340232221128654849")]
    [InlineData("map \"x == 9007199254740992\"", "9007199254740993", "false")]
    public void Map_keeps_integers_exact(string args, string stdin, string expected) => Assert.Equal(expected, Run.Value(args, stdin));

    [Fact] // R3-CLI-4, R3-CLI-5, R3-PU-6, R3-ENG-5: names, fields, columns and setup statements
    public void Map_names_and_options()
    {
        Refuses("map \"y + 1\"", ExitCodes.Usage, "unknown name 'y'", "1\n2\n");
        Assert.Equal("1.5", Run.Value("map \"qty*price\"", "qty,price\n3,0.5\n")); // round 4: piped CSV is sniffed
        var jsonl = Run.Calc("map \"a*b\" --input-format jsonl", "{\"a\":2,\"b\":3}\n{\"a\":4}\n");
        Assert.Equal(("6\nNA", ExitCodes.Success), (jsonl.Out.Trim(), jsonl.Code)); // a missing field is missing data (NA, round 7)
        Assert.Equal("6", Run.Value("map \"x*2\" --field v.w", "{\"v\":{\"w\":3}}\n"));
        Assert.Equal("200", Run.Value("map \"Flow__cfm * 2\" --input-format csv", "Flow (cfm),Eff %\n100,65\n"));
        Assert.Equal("200", Run.Value("map \"x * 2\" --input-format csv --column \"Flow (cfm)\"", "Flow (cfm),Eff %\n100,65\n"));
        Assert.Equal(2695.7227517200955, Num("map \"g0 = 9.80665; g0 * isp * ln(m0/mf)\" --input-format csv", "stage,isp,m0,mf\n1,300,100,40\n"), 1e-9); // python
        var pi = Run.Calc("map \"pi\" --input-format csv", "pi\n7\n");
        Assert.Equal("7", pi.Out.Trim()); // the column, which hides the constant
        Assert.Contains("hiding the constant pi", pi.Err, StringComparison.Ordinal);
    }

    [Fact] // R3-CLI-3, R3-PU-7, R3-PHARMA-9: map has help
    public void Map_has_help()
    {
        Assert.Contains("Evaluates the expression once per input record", Run.Value("help map"), StringComparison.Ordinal);
        Assert.Contains("map \"<expression>\"", Run.Value("--help"), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- calculus (python math, mpmath, scipy)

    [Theory] // R3-AERO-1: derivatives of oscillating functions at large x
    [InlineData("derivative \"sin(x)\" 1e8", -0.3633850893556906)]
    [InlineData("derivative \"sin(x)\" 1e12", 0.7914463018528903)]
    [InlineData("derivative \"sin(x)\" 1e13", 0.95736371690084)]
    [InlineData("derivative \"exp(x)\" 709", 8.218407461554972e307)] // R3-AERO-7
    [InlineData("derivative \"1/x\" 1e-8", -1e16)]
    [InlineData("derivative \"x^2\" 1e154", 2e154)]
    public void Derivatives_at_extreme_x(string args, double expected) => Close(args, expected, 1e-9);

    [Theory] // R3-AERO-2, R3-AERO-3, R3-AERO-12: root at any scale of f and x
    [InlineData("root \"1e-6*(x-2)\" 0", 2)]
    [InlineData("root \"1e-6*(x-200)\" 0", 200)]
    [InlineData("root \"6.674e-11*(x - 3)\" 0", 3)]
    [InlineData("root \"6.674e-11*5.972e24*7.348e22/x^2 - 1.98e20\" 3e8", 384596191.5799)] // python
    [InlineData("root \"1e20*(x^2-2)\" 1", 1.414213562373)]
    [InlineData("root \"x - 1e300\" 1", 1e300)]
    public void Roots_at_any_scale(string args, double expected) => Close(args, expected, 1e-12);

    [Theory] // R3-AERO-5: genuinely zero integrals over a finite range
    [InlineData("integrate 0 0 1")]
    [InlineData("integrate \"max(0, x-5)\" 0 5")]
    [InlineData("integrate \"if(x>2,1,0)\" 0 1")]
    public void Zero_integrals_are_zero(string args) => Assert.Equal("0", Run.Value(args));

    // ---------------------------------------------------------------- distributions (R 4.6; mpmath where R is off)

    [Theory] // R3-PHARMA-3, R3-PHARMA-4, R3-PHARMA-5
    [InlineData("pt(1e-8, 10)", 0.5000000038910839, 1e-15)]
    [InlineData("pt(1e-8, 1)", 0.5000000031830989, 1e-15)]
    [InlineData("pt(-1e-6, 1e5)", 0.49999960105871699, 1e-15)]
    [InlineData("qt(0.499999999, 10)", -2.5699781052120084e-09, 1e-9)]
    [InlineData("qt(0.5001, 10)", 0.00025699780660486398, 1e-12)]
    [InlineData("qt(1e-50, 0.3)", -1.3958120070682225e+165, 1e-12)]
    [InlineData("qt(1e-300, 0.999)", -6.3470067573536808e+299, 1e-12)]
    [InlineData("qt(0.9999999999, 0.05)", 1.0876026678258655e193, 1e-12)] // mpmath: R is 1.7e-5 off
    [InlineData("qchisq(0.5, 1e8)", 99999999.333333328, 1e-14)]
    [InlineData("qchisq(0.025, 1e12)", 999997228194.24561, 1e-14)]
    public void Distributions_at_the_edges(string expr, double expected, double relative) => Close($"--full-precision \"{expr}\"", expected, relative);

    // ---------------------------------------------------------------- exactness and the expression language

    [Theory] // R3-AERO-9, R3-PU-3 (python int/float semantics)
    [InlineData("if(1 > 0.5, 2^60+1, 0)", "1152921504606846977")]
    [InlineData("2^53 + 1 > 9007199254740992.0", "true")]
    [InlineData("9007199254740993 > 9.007199254740992e15", "true")]
    [InlineData("10^22 + 1 == 1e22", "false")]
    [InlineData("floor((2^64+1)/3)", "6148914691236517205")]
    [InlineData("h(n) = floor(n/2); h(2^64+1)", "9223372036854775808")]
    [InlineData("idiv(2^64+1, 3)", "6148914691236517205")]
    [InlineData("idiv(-7, 2)", "-4")]
    [InlineData("ceil(-7/2)", "-3")]
    [InlineData("2^53 + 0.0", "9007199254740992")] // R3-PU-12
    public void Exactness_holds(string expr, string expected) => Assert.Equal(expected, Run.Value($"\"{expr}\""));

    [Fact] // R3-AERO-6, R3-PU-10, R3-PU-11
    public void Language_ambiguities_are_refused()
    {
        Refuses("\"h=10; h(t) = t + 1\"", ExitCodes.Usage, "'h' is a variable");
        Refuses("\"h(t)=t+1; h=10\"", ExitCodes.Usage, "'h' is a function you defined");
        Refuses("\"3 > 2 > 1\"", ExitCodes.Usage, "Chained comparison");
        Assert.Equal("1152921504606846975", Run.Value(["mask(n)=2^n-1\nmask(60)"])); // a newline separates statements
    }

    // ---------------------------------------------------------------- data, units, statistics

    [Theory] // R3-ENG-5 (R2-ENG-5 completed): temperatures as written, in decimal (python decimal)
    [InlineData("convert 283.15 K F", "50")]
    [InlineData("convert 273.15 K F", "32")]
    [InlineData("convert 250 K F", "-9.67")]
    [InlineData("convert 263.3 K C", "-9.85")]
    [InlineData("convert 523.67 R F", "64")]
    public void Temperatures_from_kelvin_and_rankine_are_exact(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R3-ENG-3, R3-ENG-4: torque spellings, water columns, the food Calorie (scipy.constants)
    [InlineData("convert 50 ft-lb N-m", 67.790897416570)]
    [InlineData("convert 50 ft-lbs N-m", 67.790897416570)]
    [InlineData("convert 1 kN-m N-m", 1000)]
    [InlineData("convert 1 N-mm N-m", 0.001)]
    [InlineData("convert 1 kip-ft kN-m", 1.3558179483314004)]
    [InlineData("convert 1 mmH2O Pa", 9.80665)]
    [InlineData("convert 1 Cal J", 4184)]
    [InlineData("convert 1 MIN s", 60)]
    public void Units_added_in_round_three(string args, double expected) => Close(args, expected, 1e-12);

    [Fact] // R3-ENG-3: the energy/torque mix-up says what to use
    public void Energy_and_torque_mixups_explain() => Refuses("convert 1 footpound N-m", ExitCodes.Usage, "for torque use ft-lb");

    [Fact] // R3-PHARMA-6: statistics format consistently; counts stay bare
    public void Statistics_pad_consistently()
    {
        var text = Run.Value("-p 2 stats -o text 2 4 6 8");
        Assert.Matches(@"n\s+4\n", text);
        Assert.Matches(@"mean\s+5\.00\n", text);
        Assert.Matches(@"q1\s+3\.50\n", text);
        Assert.Equal("3.00", Run.Value("-p 2 mean 2 4"));
    }

    [Fact] // R3-PHARMA-7: a value under an unnamed (Excel-padded) column is a shifted row
    public void Excel_padded_columns_are_checked() =>
        Refuses("mean --input-format csv --column conc", ExitCodes.Input, "a value under a column with no header name", "id,conc,,\n1,2,,\n2,1,5,\n");

    [Fact] // R3-PHARMA-11: NA, . and N/A are missing values, as SAS and R mean them
    public void Missing_value_tokens_count_as_missing() =>
        Assert.Contains("\"missing\":3", Run.Value("stats -o json --column b", "a,b\n1,NA\n2,.\n3,N/A\n4,5\n"), StringComparison.Ordinal);

    [Fact] // R3-PHARMA-12, R3-CLI-6: option conflicts and piped formats
    public void Piped_formats_are_sniffed()
    {
        Refuses("sum 1 --column a --field b", ExitCodes.Usage, "give one of them");
        Assert.Equal("6", Run.Value("sum --column 2", "1 2\n3 4\n"));
        Assert.Equal("6", Run.Value("sum --column b", "a\tb\n1\t2\n3\t4\n"));
        Assert.Equal("3", Run.Value("sum --field v", "[{\"v\":1},{\"v\":2}]"));
        Refuses("sum --field v", ExitCodes.Input, "doesn't start with [ or {", "1\n2\n");
    }

    [Fact] // R3-CLI-7, R3-CLI-4: nothing to check is an error; input options need an operation
    public void Empty_checks_and_stray_options_are_errors()
    {
        Refuses("--check", ExitCodes.Usage, "Nothing to check", "");
        Refuses("--column a", ExitCodes.Usage, "need an operation or map", "");
    }

    // ---------------------------------------------------------------- bounded work (security)

    [Fact] // R3-SEC-2: big-integer work counts against the budget
    public void Big_integer_work_is_budgeted()
    {
        var r = Run.Calc(["f(x)=if(x<1, 0*(7^118000), f(x-1)+f(x-1)); f(12)"]);
        Assert.Equal(ExitCodes.Limit, r.Code);
        Assert.Equal("1", Run.Value("\"7^118000 % 10\"")); // ordinary big-integer work is unaffected
    }

    [Fact] // R3-SEC-7: an empty delimiter is a usage error
    public void Empty_delimiter_is_refused() => Refuses("sum --delimiter \"\"", ExitCodes.Usage, "--delimiter needs a separator", "1 2\n");
}
