using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 1 (docs/qa/round-1.md). Each test names the persona and finding it covers.
/// Reference values come from R 4.6 and SciPy 1.18 (eng/qa/requirements.txt), not from calcx.
/// </summary>
public sealed class QaRound1Tests
{
    private static double Num(string args) => double.Parse(Run.Value(args), CultureInfo.InvariantCulture);

    private static void Close(string args, double expected, double relative = 1e-12) =>
        Assert.True(Math.Abs(Num(args) - expected) <= relative * Math.Max(1, Math.Abs(expected)), $"calcx {args} = {Run.Value(args)}, expected {expected}");

    private static void Refuses(string args, int code, string message)
    {
        var r = Run.Calc(args);
        Assert.Equal(code, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
        Assert.Equal("", r.Out);
    }

    // ---------------------------------------------------------------- integrate (aerospace C1, pharma C1)

    [Theory]
    [InlineData("integrate \"sin(8*x)^2\" 0 pi", Math.PI / 2)]
    [InlineData("integrate \"sin(100*x)^2\" 0 pi", Math.PI / 2)]
    [InlineData("integrate \"cos(16*x)\" 0 pi", 0)]
    [InlineData("integrate \"exp(-(x-7.3)^2*100)\" 0 100", 0.17724538509055160)]
    [InlineData("integrate \"10*(exp(-0.05x)-exp(-5x))\" 0 5000", 198)]
    [InlineData("integrate \"10*(exp(-0.05x)-exp(-5x))\" 0 inf", 198)]
    [InlineData("integrate \"100*exp(-((x-700)/0.5)^2)\" 0 1000", 88.622692545275801)]
    [InlineData("integrate \"5*exp(-0.05x)\" 0 1000", 99.999999999999999)]
    [InlineData("integrate \"exp(-x^2)\" \"(-inf)\" inf", 1.7724538509055160)]
    [InlineData("integrate \"1/sqrt(x)\" 0 1", 2)]
    [InlineData("integrate \"ln(x)\" 0 1", -1)]
    [InlineData("integrate \"exp(-x^2)*cos(50*x)\" -10 10", 0)]
    public void Integrate_is_robust(string args, double expected) => Close(args, expected, 1e-10);

    [Fact]
    public void Integrate_reports_divergence() => Refuses("integrate \"1/x\" 1 inf", ExitCodes.CalculationError, "diverges");

    // ---------------------------------------------------------------- derivative (aerospace C2)

    [Theory]
    [InlineData("derivative \"sin(1000*x)\" 0", 1000)]
    [InlineData("derivative \"sin(1e5*x)\" 0", 1e5)]
    [InlineData("derivative \"x^3\" 1e8", 3e16)]
    [InlineData("derivative \"sin(x)\" 1e6", 0.9367521275331447)]
    public void Derivative_adapts_its_step(string args, double expected) => Close(args, expected, 1e-8);

    [Theory]
    [InlineData("derivative \"1/x\" 0", "undefined")]
    [InlineData("derivative \"1/x^2\" 0", "undefined")]
    [InlineData("derivative \"sign(x)\" 0", "jumps at 0")]
    [InlineData("derivative \"abs(x)\" 0", "slopes from the left and the right differ")]
    public void Derivative_refuses_where_none_exists(string args, string message) => Refuses(args, ExitCodes.CalculationError, message);

    // ---------------------------------------------------------------- root (aerospace C4, engineering D3)

    [Theory]
    [InlineData("root \"tan(x)\" 1 2")]
    [InlineData("root \"1/(x-1.3)\" 1 2")]
    [InlineData("root \"1/(x-1)\" 0 2")]
    public void Root_refuses_poles(string args) => Refuses(args, ExitCodes.CalculationError, "not a root");

    [Theory]
    [InlineData("root \"E - 0.5*sin(E) - 2\" 2", 2.3542427582228)] // any variable name, e.g. Kepler's E
    [InlineData("root \"1/sqrt(f) + 2*log10(4.5e-4/3.7 + 2.51/(199203*sqrt(f)))\" 0.5", 0.018567354104183)] // Colebrook from a poor guess
    [InlineData("root \"x-0.99*sin(x)-0.01\" 0 1", 0.3422703164917752)]
    [InlineData("root \"(x-1)^2\" 0", 1)]
    public void Root_finds_hard_roots(string args, double expected) => Close(args, expected, 1e-9);

    // ---------------------------------------------------------------- units (all three: case collisions and gaps)

    [Theory]
    [InlineData("convert 1 Mg kg", 1000)]
    [InlineData("convert 1 Mm m", 1e6)]
    [InlineData("convert 1 NM m", 1852)]
    [InlineData("convert 1 torr Pa", 133.32236842105263)]
    [InlineData("convert 1 psi kPa", 6.894757293168361)]
    [InlineData("convert 1 lbf N", 4.4482216152605)]
    [InlineData("convert 1 hp W", 745.6998715822701)]
    [InlineData("convert 1 gpm L/min", 3.785411784)]
    [InlineData("convert 1 slug kg", 14.593902937206366)]
    [InlineData("convert 1 ksi MPa", 6.89475729316836)]
    [InlineData("convert 1 BTU/h W", 0.2930710701722222)]
    [InlineData("convert 1 inH2O Pa", 249.08891)]
    [InlineData("convert 1 ftlbf Nm", 1.3558179483314001)]
    [InlineData("convert 10 dF dC", 50.0 / 9)]
    [InlineData("convert 491.67 R C", 0)]
    [InlineData("convert 1 commonyear h", 8760)]
    [InlineData("convert 1 ft in in", 12)]
    public void Units_match_scipy_constants(string args, double expected) => Close(args, expected);

    [Theory]
    [InlineData("convert 1 mb B", "MB (megabyte), Mb (megabit)")]
    [InlineData("convert 1 MS s", "Unknown unit 'MS'")]
    [InlineData("convert 1 c F", "C (celsius)")]
    public void Ambiguous_symbols_are_refused(string args, string message) => Refuses(args, ExitCodes.Usage, message);

    // ---------------------------------------------------------------- rounding (all three)

    [Theory]
    [InlineData("-p 0 2.5", "3")]
    [InlineData("-p 0 -2.5", "-3")]
    [InlineData("-p 2 0.125", "0.13")]
    [InlineData("-p 2 2.675", "2.68")]
    [InlineData("-p 1 mean 1.25 1.25", "1.3")]
    [InlineData("--sig 3 1.6e-19", "1.60e-19")]
    [InlineData("--sig 4 2", "2")] // round 2: exact integers (counts) aren't padded
    [InlineData("--sig 4 2.0", "2.000")] // a decimal is a measurement: padded
    [InlineData("--sig 4 2.5", "2.500")]
    public void Precision_rounds_half_away_from_zero_like_round(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    // ---------------------------------------------------------------- constants and scripts (engineering D2, pharma C7)

    [Fact]
    public void Constants_can_be_reassigned_as_variables()
    {
        Assert.Equal("450", Run.Calc([], "phi = 0.9\nMn = 500\nphi*Mn\n").Out.Trim());
        Assert.Equal("2500", Run.Calc([], "tau = 50e6\nJ=1e-6\nr=0.02\ntau*J/r\n").Out.Trim());
        Assert.Equal("0.0015", Run.Calc([], "e = 0.00015\ne/0.1\n").Out.Trim());
    }

    [Fact]
    public void A_failed_assignment_stops_the_script()
    {
        var r = Run.Calc([], "x = 5\nx = ln(-1)\nx * 2\n");
        Assert.Equal("", r.Out);
        Assert.Contains("stopped at stdin, line 2", r.Err, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.CalculationError, r.Code);
    }

    [Fact]
    public void User_functions_and_if()
    {
        Assert.Equal("16", Run.Calc([], "f(x) = x^2\nf(4)\n").Out.Trim());
        Assert.Equal("9", Run.Calc([], "hyp(a, b) = sqrt(a^2 + b^2)\nhyp(3, 4) + 4\n").Out.Trim());
        Assert.Equal("0", Run.Value("\"if(-1 > 0, ln(-1), 0)\""));
        Assert.Equal(ExitCodes.Limit, Run.Calc([], "f(x) = f(x) + 1\nf(1)\n").Code);
    }

    // ---------------------------------------------------------------- statistics (pharma C3, C4, C5, C6)

    private const string Data = "12.3 25.7 41.2 33.8 18.1 9.4 5.2 38.9 22.4 15.6 10.2 30.1";

    [Fact]
    public void Standard_deviation_is_sample_by_default_like_sas_and_r() =>
        Close($"stddev {Data}", 12.0730698313029, 1e-13);

    [Fact]
    public void Stats_labels_the_definition_and_reports_na()
    {
        Assert.Contains("\"sd\":", Run.Value($"stats -o json {Data}"), StringComparison.Ordinal);
        Assert.Contains("\"sd_definition\":\"population\"", Run.Value($"stats --population -o json {Data}"), StringComparison.Ordinal); // round 2: the key stays "sd"
        Assert.Contains("\"sd\":null", Run.Value("stats -o json 5"), StringComparison.Ordinal);
        Assert.Matches(@"gmean\s+NA\n", Run.Value("stats -o text 1 -2 3"));
    }

    [Theory]
    [InlineData(1, "10.2, 38.9, 41.2")]
    [InlineData(2, "11.25, 38.9, 41.2")]
    [InlineData(3, "10.2, 38.9, 38.9")]
    [InlineData(4, "10.2, 37.88, 39.82")]
    [InlineData(5, "11.25, 39.59, 40.97")]
    [InlineData(6, "10.725, 40.51, 41.2")]
    [InlineData(7, "11.775, 38.39, 39.935")]
    [InlineData(8, "11.075, 39.8966666666667, 41.2")]
    [InlineData(9, "11.11875, 39.82, 41.2")]
    public void Percentile_types_match_r(int type, string expected) =>
        Assert.Equal(expected, Run.Value($"percentile --type {type} 25,90,95 {Data} -o text"));

    [Theory]
    [InlineData(5, 2)]
    [InlineData(4, 6)]
    [InlineData(1, 4)]
    public void Pctldef_matches_the_r_type(int pctldef, int type) =>
        Assert.Equal(Run.Value($"percentile --type {type} 25,90 {Data}"), Run.Value($"percentile --pctldef {pctldef} 25,90 {Data}"));

    [Fact]
    public void Missing_values_are_counted_not_silently_dropped()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-qa-").FullName, "pk.csv");
        File.WriteAllText(path, "id,conc\n1,10\n2,\n3,30\n4,40\n");
        Assert.Matches(@"missing\s+1\n", Run.Value($"stats -i {path} --column conc -o text"));
        var r = Run.Calc($"mean -i {path} --column conc");
        Assert.Equal("26.6666666666667", r.Out.Trim());
        Assert.Contains("1 missing value was left out", r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Auc_from_pairs_and_columns()
    {
        Assert.Equal("279.825", Run.Value("auc 0 0 0.5 12.3 1 25.7 2 41.2 4 33.8 8 18.1 12 9.4"));
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-qa-").FullName, "pk.csv");
        File.WriteAllText(path, "time,conc\n0,0\n0.5,12.3\n1,25.7\n2,41.2\n4,33.8\n8,18.1\n12,9.4\n");
        Assert.Equal("279.825", Run.Value($"auc -i {path} --column time,conc"));
    }

    // ---------------------------------------------------------------- distributions (pharma gap 1)

    [Theory]
    [InlineData("qt(0.975, 11)", 2.2009851600916384)]
    [InlineData("qnorm(0.975)", 1.959963984540054)]
    [InlineData("pt(2.2, 11)", 0.9749569445090979)]
    [InlineData("qchisq(0.95, 1)", 3.8414588206941205)]
    [InlineData("pnorm(-8)", 6.22096057427174e-16)]
    [InlineData("erf(0.5)", 0.5204998778130465)]
    [InlineData("gamma(10.3)", 716430.6890623764)]
    [InlineData("expm1(1e-10)", 1.00000000005e-10)]
    public void Distributions_match_scipy(string expr, double expected) => Close($"--full-precision \"{expr}\"", expected, 1e-13);

    // ---------------------------------------------------------------- numbers (aerospace C5, C6, C8; engineering D6, D10)

    [Fact]
    public void Scientific_notation_is_a_double_not_an_exact_integer()
    {
        Assert.Equal("1e20", Run.Value("1e20+1"));
        Assert.Equal("921.034037197618", Run.Value("\"ln(10^400)\""));
        Assert.Equal("6.02214076e23", Run.Value("6.02214076e23"));
    }

    [Fact]
    public void Implicit_multiplication_binds_tighter_than_division()
    {
        Assert.Equal("1", Run.Calc([], "a = 4\n8/2a\n").Out.Trim()); // 8/(2a)
        Assert.Equal("0.159154943091895", Run.Value("1/2pi"));
    }

    [Fact]
    public void Trig_snaps_only_at_exact_multiples_of_half_pi()
    {
        Assert.Equal("0", Run.Value("\"sin(10*pi)\""));
        Assert.NotEqual("0", Run.Value("--full-precision \"sin(pi+4e-16)\""));
        Assert.Equal("-0.984807753012208", Run.Value("-d \"sin(1e22)\""));
    }
}
