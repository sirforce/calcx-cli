using System.Globalization;
using CalcX.Core;
using CalcX.Input;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 2 (docs/qa/round-2.md). Each test names the finding it covers. Reference values
/// come from R 4.6, SciPy 1.18, mpmath and python3's fractions and decimal modules, not from calcx. AOT-only
/// behaviour (FpGuard, terminal escapes, write failures) is checked against the native binary by eng/smoke-test.sh.
/// </summary>
public sealed class QaRound2Tests
{
    private static double Num(string args, string? stdin = null) => double.Parse(Run.Value(args, stdin), CultureInfo.InvariantCulture);

    private static void Close(string args, double expected, double relative = 1e-12) =>
        Assert.True(Math.Abs(Num(args) - expected) <= relative * Math.Max(Math.Abs(expected), double.Epsilon), $"calcx {args} = {Run.Value(args)}, expected {expected}");

    private static void Refuses(string args, int code, string message, string? stdin = null)
    {
        var r = Run.Calc(args, stdin);
        Assert.Equal(code, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
        Assert.Equal("", r.Out);
    }

    // ---------------------------------------------------------------- the expression language

    [Theory] // R2-ENG-1: a variable or constant before a parenthesis multiplies; the power applies to the parenthesis
    [InlineData("a=10; n1=1750; n2=1450; a (n2/n1)^3", 5.6883965014577259)] // python: 10*(1450/1750)**3
    [InlineData("pi(2)^2", 12.566370614359172)]
    [InlineData("a=10; a(0.5)^3", 1.25)]
    [InlineData("a=3; -a(2)^2", -12)]
    [InlineData("a=10; a(2)!", 20)]
    [InlineData("f(a, x) = a(x + 1); f(2, 3)", 8)]
    public void A_name_before_parentheses_is_a_product_unless_a_function(string expr, double expected) => Close($"\"{expr}\"", expected);

    [Theory] // R2-ENG-4, R2-AERO-6: a spaced implicit product is an ordinary *; a tight one binds tighter than /
    [InlineData("rho=1.2; v=10; 1/2 rho v^2", 60)]
    [InlineData("D=0.1; pi/4 D^2", 0.0078539816339744835)]
    [InlineData("f=0.02; L=100; D=0.1; rho=1000; v=2; f L/D rho v^2/2", 40000)]
    [InlineData("gam=1.2; M=3.5; (1+(gam-1)/2 M^2)^(-gam/(gam-1))", 0.0082417589444457201)] // SciPy
    [InlineData("a=4; 1/2a", 0.125)]
    [InlineData("6/2(1+2)", 1)]
    public void Spaces_end_tight_implicit_multiplication(string expr, double expected) => Close($"\"{expr}\"", expected);

    [Theory] // R2-AERO-4: a signed exponent takes the tight product after it
    [InlineData("x=2; e^-2x", 0.018315638888734179)] // exp(-4)
    [InlineData("2^-1", 0.5)]
    [InlineData("x=3; e^-x", 0.049787068367863944)]
    public void A_signed_exponent_takes_the_product(string expr, double expected) => Close($"\"{expr}\"", expected);

    [Fact] // R2-AERO-4: the round-1 PK command means what a pharmacist writes
    public void Round_one_pk_integral_reads_as_written() => Close("integrate \"10(e^-0.05x - e^-5x)\" 0 5000", 198, 1e-10);

    [Theory] // R2-PU-1: exact integers stay exact through user functions, if(), rounding and comparisons (python)
    [InlineData("if(1, 2^64+1, 0) == 2^64", "false")]
    [InlineData("g(x)=x; g(2^64+1) - 2^64", "1")]
    [InlineData("mask(b) = (1 << b) - 1; mask(60)", "1152921504606846975")]
    [InlineData("m=0xffffffffffffffff; if(m>0,m,0) & 0xff", "255")]
    [InlineData("h(n)=if(n<=1,1,n*h(n-1)); h(25)", "15511210043330985984000000")]
    [InlineData("floor(2^64+1)", "18446744073709551617")]
    [InlineData("2^64+1 == 2^64", "false")]
    [InlineData("2^64+1 > 2^64", "true")]
    public void Integers_stay_exact_through_functions_and_comparisons(string expr, string expected) => Assert.Equal(expected, Run.Value($"\"{expr}\""));

    [Fact] // R2-CLI-13, R2-ENG-11, R2-PU-7: definitions
    public void Function_definitions_are_checked()
    {
        Refuses("\"f(x, x) = x\"", ExitCodes.Usage, "names the parameter 'x' twice");
        Refuses("\"fact(n) = n\"", ExitCodes.Usage, "'fact' is a built-in function");
    }

    [Fact] // R2-PHARMA-8: NA means not available; Avogadro's constant is N_A
    public void Avogadro_is_n_a_not_na()
    {
        Assert.Equal("6.02214076e23", Run.Value("N_A"));
        Refuses("\"NA * 2\"", ExitCodes.Usage, "Unknown name 'NA'");
    }

    // ---------------------------------------------------------------- calculus

    [Fact] // R2-AERO-1 (critical): a user function's name is f, never the variable; a bare unknown name is refused
    public void Calculus_calls_user_functions_by_name()
    {
        var script = "kep(E) = E - 0.3 sin(E) - 1\nroot kep 1\nderivative kep 1\nintegrate kep 0 1\n";
        var lines = Run.Value("", script).Split('\n');
        Assert.Equal(1.28809131321184, double.Parse(lines[0], CultureInfo.InvariantCulture), 1e-11); // mpmath
        Assert.Equal(0.8379093082, double.Parse(lines[1], CultureInfo.InvariantCulture), 1e-9); // 1 - 0.3 cos(1)
        Assert.Equal(-0.63790930824, double.Parse(lines[2], CultureInfo.InvariantCulture), 1e-10); // 0.5 + 0.3(cos 1 - 1) - 1
        Refuses("root foo 1", ExitCodes.Usage, "Unknown function or name 'foo'");
        Close("integrate \"t(1+t)^2\" 0 1", 17.0 / 12, 1e-11);
    }

    [Fact] // R2-AERO-3, revised in round 3 (R3-AERO-5): refused over an infinite range; 0 with a note over a finite one
    public void Integrals_that_saw_only_zeros_are_refused_or_flagged()
    {
        Refuses("integrate \"exp(-(x-3000)^2)\" 0 inf", ExitCodes.CalculationError, "f was 0 at every point sampled");
        var finite = Run.Calc("integrate \"if(abs(x-0.5)<1e-6, 1e6, 0)\" 0 1");
        Assert.Equal(("0", 0), (finite.Out.Trim(), finite.Code));
        Assert.Contains("note: f was 0 at every point sampled", finite.Err, StringComparison.Ordinal);
    }

    [Fact] // R2-AERO-8: a singular upper limit is refused with the substitution that works
    public void A_singular_upper_limit_explains_the_substitution()
    {
        Refuses("integrate \"1/sqrt(1-x)\" 0 1", ExitCodes.CalculationError, "can't get closer to 1");
        Close("integrate \"1/sqrt(t)\" 0 1", 2, 1e-10);
        Close("integrate \"x^2\" 0 3 100", 9, 1e-12); // Simpson's rule still evaluates f at the upper limit
    }

    [Theory] // R2-AERO-5: derivative error control is relative, so small x is right
    [InlineData("derivative \"x^3\" 1e-7", 3e-14)]
    [InlineData("derivative \"x^3\" 1e-10", 3e-20)]
    [InlineData("derivative \"x^3\" 1e-12", 3e-24)]
    [InlineData("derivative \"x^3\" 1e-15", 3e-30)]
    [InlineData("derivative \"sqrt(x)\" 1e-20", 5e9)]
    public void Derivatives_at_small_x(string args, double expected) => Close(args, expected, 1e-9);

    [Theory]
    [InlineData("derivative \"x^3\" 0", "0")]
    [InlineData("root \"x^2\" 1", "0")]
    [InlineData("root \"x - 0.3 sin(x) - 1\" 1", "1.288091313212")] // R2-AERO-9: same digits from a guess as from a range
    [InlineData("root \"x - 0.3 sin(x) - 1\" 0 2", "1.288091313212")]
    public void Results_show_only_trusted_digits(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory] // R2-ENG-3 (the AOT part is in eng/smoke-test.sh): Colebrook from ordinary guesses; SciPy brentq
    [InlineData("0.01")]
    [InlineData("0.1")]
    [InlineData("0.5")]
    [InlineData("2")]
    public void Colebrook_converges_from_any_reasonable_guess(string guess) =>
        Close($"root \"1/sqrt(f) + 2*log10(0.00015/0.1/3.7 + 2.51/(1e5*sqrt(f)))\" {guess}", 0.023735730851909453, 1e-12);

    // ---------------------------------------------------------------- distributions (R 4.6; mpmath where R is off)

    [Theory] // R2-PHARMA-4, R2-PHARMA-5, R2-PHARMA-6
    [InlineData("qchisq(1e-10, 0.5)", 1.3499395786223513e-40)]
    [InlineData("qchisq(1e-5, 0.5)", 1.3499395786223428e-20)]
    [InlineData("qchisq(1e-10, 1)", 1.5707963267948935e-20)]
    [InlineData("qchisq(1e-300, 2)", 1.9999999999999374e-300)]
    [InlineData("qchisq(1e-20, 3)", 1.1223305780454733e-13)]
    [InlineData("qchisq(0.9999999999, 1)", 41.82145620298261)]
    [InlineData("qt(0.9999999999, 3)", 2225.7692232960758)]
    [InlineData("qt(0.9999999999, 1)", 3183098598.4671478)]
    [InlineData("qt(0.999999, 1)", 318309.88617359026)]
    [InlineData("qt(1e-300, 1)", -3.1830988618379092e+299)]
    [InlineData("qt(1e-300, 3)", -1.0331108360446458e100)] // mpmath: R is 2.3e-8 low here
    [InlineData("qt(0.95, 1e6)", 1.644855150722039)]
    [InlineData("pt(1.96, 1e10)", 0.97500210483791516)]
    [InlineData("pt(-1.96, 1e9)", 0.02499789528686485)]
    public void Distribution_tails_match_r(string expr, double expected) => Close($"--full-precision \"{expr}\"", expected, 1e-12);

    [Theory] // R2-PHARMA-6: an infinite quantile says so
    [InlineData("qnorm(0)", "−infinity")]
    [InlineData("qnorm(1)", "+infinity")]
    [InlineData("qt(1, 5)", "+infinity")]
    [InlineData("qchisq(1, 5)", "+infinity")]
    public void Infinite_quantiles_are_named(string expr, string message) => Refuses($"\"{expr}\"", ExitCodes.CalculationError, message);

    // ---------------------------------------------------------------- statistics and data input

    [Fact] // R2-PHARMA-1: a CSV row longer than the header shifts the columns
    public void Long_csv_rows_are_errors() // see also InputTests.Csv_long_rows_are_errors
    {
        var path = Path.Combine(Path.GetTempPath(), $"calcx-r2-{Guid.NewGuid():N}.csv");
        File.WriteAllText(path, "conc\n1,5\n2,5\n12,75\n");
        try
        {
            Refuses($"mean -i {path} --column conc", ExitCodes.Input, "row 2 has 2 fields but the header has 1");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact] // R2-PHARMA-2: several columns aren't pooled into one sample; pairs need exactly two
    public void Column_counts_must_fit_the_operation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"calcx-r2-{Guid.NewGuid():N}.csv");
        File.WriteAllText(path, "time,conc\n0,0\n1,10\n2,5\n4,2\n");
        try
        {
            Refuses($"stats -i {path} --column time,conc", ExitCodes.Usage, "would be pooled into one sample");
            Refuses($"auc -i {path} --column conc", ExitCodes.Usage, "auc takes x y pairs: choose 2 columns");
            Assert.Equal("19.5", Run.Value($"auc -i {path} --column time,conc")); // trapezoids: 5 + 7.5 + 7
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory] // R2-PU-2: spread of large integers, exactly (python statistics with Fractions)
    [InlineData("stddev 9007199254740993 9007199254740995", 1.4142135623730951)]
    [InlineData("stddev --population 9007199254740993 9007199254740995", 1)]
    [InlineData("variance 100000000000000000001 100000000000000000003 100000000000000000005", 4)]
    public void Spread_of_large_integers_is_exact(string args, double expected) => Close(args, expected, 1e-14);

    [Fact] // R2-PU-2, R2-CLI-7, R2-PHARMA-10: stats fields are stable and consistent
    public void Stats_fields_are_stable()
    {
        var json = Run.Value("stats -o json 9007199254740993 9007199254740995");
        Assert.Contains("\"mean\":\"9007199254740994\"", json, StringComparison.Ordinal);
        Assert.Contains("\"invalid\":0", json, StringComparison.Ordinal);
        var population = Run.Value("stats --population -o json 1 2 3 4 6 9");
        Assert.Contains("\"sd\":2.67186992364", population, StringComparison.Ordinal); // R: sqrt(mean((x-mean(x))^2))
        Assert.Contains("\"sd_definition\":\"population\"", population, StringComparison.Ordinal);
        Assert.Contains("\"se\":1.19489655526", population, StringComparison.Ordinal); // sd(x)/sqrt(6): SAS STDERR, VARDEF=DF
        Assert.Contains("\"gcv\":82.0132830989", population, StringComparison.Ordinal); // R: sqrt(exp(mean((l-mean(l))^2)) - 1)*100
        Refuses("stats --population --sample 1 2", ExitCodes.Usage, "contradict");
    }

    [Fact] // R1-30 (still open in round 2): no overflow near 1e308
    public void Spread_and_median_near_the_double_limit()
    {
        Assert.Equal("0", Run.Value("stddev 1e308 1e308"));
        Close("stddev 1e300 -1e300", 1.4142135623730951e300, 1e-14); // sqrt(2) × 1e300
        Assert.Contains("\"median\":1e+308", Run.Value("stats -o json 1e308 1e308"), StringComparison.Ordinal);
    }

    [Theory] // R2-PHARMA-7: percentiles stay within [min, max]
    [InlineData("percentile 90 1e154 1e154", "1e154")]
    [InlineData("percentile 10 96.40937517254555 96.40937517254555", "96.4093751725456")]
    public void Percentiles_stay_within_the_data(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact] // R2-PHARMA-9: duplicate times and negative concentrations are data errors
    public void Auc_rejects_data_errors()
    {
        Refuses("auc 0 0 1 10 1 12 2 5", ExitCodes.Usage, "1 appears twice");
        Refuses("auc --logdown 0 0 1 10 2 -1 4 2", ExitCodes.CalculationError, "negative");
    }

    [Fact] // R2-SEC-9: mode by sorting, with values compared by value
    public void Mode_counts_runs()
    {
        Assert.Equal("2", Run.Value("mode 1 2 2 3"));
        Assert.Equal("2", Run.Value("mode 2 2.0 3"));
        Assert.Equal("1\n2", Run.Value("mode 1 1 2 2 3"));
    }

    [Fact] // R2-SEC-3: lines are counted before they're split; JSON arrays stream
    public void Input_limits_apply_before_allocation()
    {
        var (numbers, _, _) = NumberReader.ReadAll(new StringReader("[1, 2.5, \"3\", null]"), "in", new InputOptions { Format = InputFormat.Json });
        Assert.Equal([1, 2.5, 3], numbers.Select(n => n.Value));
        Assert.Equal("index 3", NumberReader.ReadRows(new StringReader("[1,2,3,null]"), "in", new InputOptions { Format = InputFormat.Json }).Last()[0].Where);
        // R2-SEC-12: 1e999 in JSON is not a finite number, as in text input (it was read as infinity).
        var e = Assert.Throws<CalcException>(() => NumberReader.ReadAll(new StringReader("[1, 1e999]"), "in", new InputOptions { Format = InputFormat.Json }));
        Assert.Equal(ExitCodes.Input, e.ExitCode);
    }

    // ---------------------------------------------------------------- units

    [Theory] // R2-ENG-2, R2-AERO-2: case never changes a prefix
    [InlineData("convert 1 mpa Pa", "mPa (millipascal), MPa (megapascal)")]
    [InlineData("convert 1 mhz Hz", "MHz is megahertz")]
    [InlineData("convert 1 mwh Wh", "MWh is megawatthour")]
    [InlineData("convert 1 Mbar Pa", "mbar is millibar")]
    [InlineData("convert 1 mbit B", "Mbit is megabit")]
    public void Prefix_case_is_never_folded(string args, string message) => Refuses(args, ExitCodes.Usage, message);

    [Theory] // scipy.constants and exact definitions
    [InlineData("convert 1 mPa Pa", 1e-3)]
    [InlineData("convert 1 MPA Pa", 1e6)]
    [InlineData("convert 1 mW W", 1e-3)]
    [InlineData("convert 1 GW W", 1e9)]
    [InlineData("convert 1 mN N", 1e-3)]
    [InlineData("convert 1 MPH km/h", 1.609344)]
    [InlineData("convert 1 inHg mmhg", 25.4)] // R2-ENG-9: both conventional (13595.1 kg/m³ × g0)
    [InlineData("convert 1 N-m lb-ft", 0.73756214927726536)]
    public void Units_added_in_round_two(string args, double expected) => Close(args, expected, 1e-14);

    [Theory] // R2-ENG-5, R2-PU-3: no floating-point noise in common temperature conversions (python, decimal)
    [InlineData("convert 0 C F", "32")]
    [InlineData("convert 68 F C", "20")]
    [InlineData("convert -- -40 C F", "-40")]
    [InlineData("convert 70 F C", "21.1111111111111")]
    [InlineData("convert 37 F C", "2.77777777777778")]
    [InlineData("convert 25 C F", "77")]
    public void Temperatures_convert_without_noise(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    // ---------------------------------------------------------------- output formatting

    [Theory] // R2-PHARMA-3, R2-ENG-6, R2-AERO-7: --sig rounds half away from zero on the decimal digits (decimal HALF_UP)
    [InlineData("--sig 3 1.005", "1.01")]
    [InlineData("--sig 3 2.675", "2.68")]
    [InlineData("--sig 3 9.995", "10.0")]
    [InlineData("--sig 2 0.125", "0.13")]
    [InlineData("--sig 1 0.25", "0.3")]
    [InlineData("--sig 2 -- -0.125", "-0.13")]
    [InlineData("--sig 3 0.0009995", "0.00100")]
    [InlineData("--sig 3 1500", "1500")] // R2-ENG-8: positional up to 1e15
    [InlineData("--sig 3 123456", "123000")]
    [InlineData("--sig 3 1.6e-19", "1.60e-19")]
    [InlineData("-o json --sig 3 1.005", "{\"result\":1.01}")]
    public void Significant_figures_round_like_round(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact] // R2-CLI-8, R2-PU-9: counts aren't padded
    public void Counts_are_not_padded() => Assert.Matches(@"^n\s+4\nmissing\s+0\n", Run.Value("--sig 3 stats -o text 1 2 3 4"));

    [Theory] // R2-CLI-1, R2-ENG-7: --sci is exponent notation for every number
    [InlineData("--sci 1/3", "3.33333333333333e-1")]
    [InlineData("--sci 0.5", "5e-1")]
    [InlineData("--sci 1e-5", "1e-5")]
    [InlineData("--sci -p 2 1234.5", "1.23e3")]
    [InlineData("--sci 2^200", "1.60693804425899e60")]
    public void Scientific_applies_to_every_number(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact] // R2-CLI-2: contradictory options are refused; an environment default gives way
    public void Contradictory_format_options_are_refused()
    {
        Refuses("--sig 3 -p 2 1/3", ExitCodes.Usage, "contradict");
        Refuses("--full-precision --sig 3 1", ExitCodes.Usage, "--full-precision");
        Assert.Equal("0.3333", Run.Value("--sig 4 1/3", env: new() { ["CALCX_PRECISION"] = "2" }));
    }

    // ---------------------------------------------------------------- the command line

    [Fact] // R2-PU-5, R2-ENG missing capability 1, R2-CLI-11: an expression per input record
    public void Map_evaluates_an_expression_per_record()
    {
        Assert.Equal("1.5\n3\n4.5", Run.Value("map \"x * 1.5\"", "1\n2\n3\n"));
        Assert.Equal("5\n13", Run.Value("map \"hypot(x1, x2)\"", "3 4\n5 12\n"));
        Assert.Equal("0.36307305029772", Run.Value("map \"cfm*sp/(6356*eff)\" --input-format csv", "cfm,sp,eff\n1000,1.5,0.65\n")); // python
        Assert.Equal("6\n20", Run.Value("map \"a*b\" --input-format jsonl", "{\"a\":2,\"b\":3}\n{\"a\":4,\"b\":5}\n"));
        var missing = Run.Calc("map \"qty*price\" --input-format csv", "qty,price\n3,0.5\n,1\n");
        Assert.Equal(ExitCodes.Success, missing.Code); // round 7: a missing value is NA with a note, not an error
        Assert.Equal("1.5\nNA", missing.Out.Trim()); // round 3: NA keeps one line per record
        Refuses("map \"qty*cost\" --input-format csv", ExitCodes.Usage, "unknown name 'cost'", "qty,price\n3,0.5\n");
    }

    [Fact] // R2-CLI-3, R2-PU-6: --quiet turns notes off
    public void Quiet_suppresses_notes()
    {
        Assert.Contains("note:", Run.Calc("sum --input-format csv --column a", "a,b\n1,0\n,0\n3,0\n").Err, StringComparison.Ordinal);
        var quiet = Run.Calc("sum -q --input-format csv --column a", "a,b\n1,0\n,0\n3,0\n");
        Assert.Equal("", quiet.Err);
        Assert.Equal("4", quiet.Out.Trim());
    }

    [Fact] // R2-CLI-4: --column without input data is an error; piped input with --column is CSV
    public void Column_options_need_input_data()
    {
        Assert.Equal("6", Run.Value("sum --column b", "a,b\n1,2\n3,4\n"));
        Assert.Equal("6", Run.Value("sum --field v", "{\"v\":1}\n{\"v\":5}\n"));
        Refuses("sum 1 2 --column a", ExitCodes.Usage, "describe input data", null);
    }

    [Fact] // R2-CLI-5: --check needs something to check
    public void Bare_check_on_a_terminal_is_an_error()
    {
        var r = Run.Calc("--check", tty: true);
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("Nothing to evaluate", r.Err, StringComparison.Ordinal);
    }

    [Fact] // R2-CLI-13
    public void Calc_angle_accepts_full_words() =>
        Assert.Equal("1", Run.Value("\"sin(90)\"", env: new() { ["CALCX_ANGLE"] = "degrees" }));

    // ---------------------------------------------------------------- bounded work (security)

    [Fact] // R2-SEC-1: deep nesting through user functions is refused or finishes, never a stack overflow
    public void Nesting_through_user_functions_is_bounded()
    {
        // About 9,500 nested calls. Where the stack runs out depends on the thread's stack size and the platform's
        // frame sizes: macOS test threads refused it while evaluating, Linux and Windows CI finished it, and a
        // 1 MB thread on Windows refused it while parsing. What must hold everywhere is that nothing crashes: the
        // calculation finishes with the right answer or is refused with a reason (a crash would kill the test host).
        var body = string.Concat(Enumerable.Repeat("sin(", 150)) + "f(x-1)" + new string(')', 150);
        string[] args = [$"f(x) = if(x < 1, 0, {body}); f(63)"];
        static void Safe(Result r) => Assert.True(
            (r.Code == 0 && r.Out.Trim() == "0")
            || (r.Code == ExitCodes.Limit && r.Err.Contains("nests too deeply", StringComparison.Ordinal))
            || (r.Code == ExitCodes.Usage && r.Err.Contains("nested more than", StringComparison.Ordinal)),
            $"exit {r.Code}: {r.Out}{r.Err}");
        Result? small = null;
        var thread = new Thread(() => small = Run.Calc(args), maxStackSize: 1024 * 1024);
        thread.Start();
        thread.Join();
        Safe(small!);
        Safe(Run.Calc(args));
        // The call-depth limit itself is exact on every platform.
        var deep = Run.Calc(["f(x) = if(x < 1, 0, f(x-1)); f(100)"]);
        Assert.Equal(ExitCodes.Limit, deep.Code);
        Assert.Contains("more than 64 levels deep", deep.Err, StringComparison.Ordinal);
    }

    [Fact] // R2-SEC-2: work in user functions counts against the evaluation budget
    public void Work_in_user_functions_is_bounded()
    {
        var r = Run.Calc(["f(x) = if(x < 1, 1, f(x-1) + f(x-1)); f(60)"]);
        Assert.Equal(ExitCodes.Limit, r.Code);
        Assert.Contains("evaluation steps", r.Err, StringComparison.Ordinal);
    }

    [Theory] // R2-SEC-4: number theory is bounded in size and time
    [InlineData("modpow 3 10^99999 10^99999+7", "modpow is limited")]
    [InlineData("prevprime 2^4095", "limited to numbers below 2^2048")]
    public void Number_theory_is_bounded(string args, string message) => Refuses(args, ExitCodes.Limit, message);

    [Fact] // R2-SEC-4, R2-SEC-12: frombase is capped, and long echoes are shortened
    public void Frombase_is_capped_and_messages_are_short()
    {
        Refuses($"frombase {new string('1', 400_000)} 2", ExitCodes.Limit, "more than 100,000 digits");
        var r = Run.Calc($"sqrt {new string('x', 5000)}");
        Assert.True(r.Err.Length < 400, $"message is {r.Err.Length} characters");
    }
}
