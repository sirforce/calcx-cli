using System.Globalization;
using CalcX.Cli;
using CalcX.Core;
using CalcX.Operations;

namespace CalcX.Tests;

public sealed class OperationTests
{
    private static void Close(string args, double expected, int digits = 9) =>
        Assert.Equal(expected, double.Parse(Run.Value(args), CultureInfo.InvariantCulture), digits);

    private static void FailsWith(string args, string message)
    {
        var r = Run.Calc(args);
        Assert.NotEqual(0, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Registry_is_consistent()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var op in Registry.Operations)
        {
            foreach (var name in op.Aliases.Prepend(op.Name))
            {
                Assert.True(seen.Add(name), name);
                Assert.Matches("^[a-z][a-z0-9]*$", name);
                Assert.DoesNotContain(name, Registry.Commands);
            }
            Assert.True(op.Summary.Length > 5, op.Name);
            Assert.NotEmpty(op.Examples);
            Assert.StartsWith(op.Name, op.Usage, StringComparison.Ordinal);
            Assert.True(op.Params.Count(p => p.Variadic) <= 1);
            if (op.Params.Any(p => p.Variadic))
            {
                Assert.True(op.Params[^1].Variadic, op.Name);
            }
        }
        Assert.Contains("sqrt", Registry.Similar("sqrtt"));
        Assert.Contains("fibonacci", Registry.Similar("fibonaci"));
        Assert.Empty(Registry.Similar("zzzzzz"));
    }

    [Theory]
    [InlineData("subtract 10 4 2", "4")]
    [InlineData("divide 1 3", "0.333333333333333")]
    [InlineData("idiv 7 -2", "-4")]
    [InlineData("mod 7 -3", "1")]
    [InlineData("pow 2 0.5", "1.4142135623731")]
    [InlineData("median 4 1 3 2", "2.5")]
    [InlineData("mode 3 3 1 1 2", "1, 3")]
    [InlineData("variance --sample 1 2 3 4", "1.66666666666667")]
    [InlineData("range -5 5", "10")]
    [InlineData("percentile 0 5 1 3", "1")]
    [InlineData("percentile 100 5 1 3", "5")]
    [InlineData("nthroot -27 3", "-3")]
    [InlineData("log 100", "4.60517018598809")]
    [InlineData("round -2.5", "-3")]
    [InlineData("whatpercent 20 50", "40")]
    public void Arithmetic_and_statistics(string args, string expected) => Assert.Equal(expected, Run.Value(args, tty: true));

    [Fact]
    public void Sums_are_accurate()
    {
        var stdin = string.Join('\n', Enumerable.Repeat("0.1", 100_000));
        Assert.Equal("10000", Run.Value("sum", stdin));
        Assert.Equal("10000", Run.Value("--full-precision sum", stdin));
    }

    [Fact]
    public void Pow_takes_two_arguments() => Assert.Equal(ExitCodes.Usage, Run.Calc("pow 2 3 2").Code);

    [Fact]
    public void Finance()
    {
        var pmt = Run.Value("--full-precision pmt 10000 0.01 24");
        Close($"fv -10000 0.01 24 {pmt}", 0, 6);
        Close("pv 1628.89462677744 0.05 10", 1000, 8);
        Assert.Equal("100", Run.Value("pmt 1200 0 12"));
        Assert.Equal("220", Run.Value("fv 100 0 12 10"));
        Close("apy 0.05 365", 0.0512674964674, 12);
        var irr = Run.Value("--full-precision irr -500 200 200 200");
        Close($"npv {irr} -500 200 200 200", 0, 8);
        FailsWith("irr 1 2 3", "negative and one positive");
        Close("--full-precision compound 1 1e-12 1 1", 1.000000000001, 15);
    }

    [Theory]
    [InlineData("gcd 0 5", "5")]
    [InlineData("lcm 0 5", "0")]
    [InlineData("modinv 7 26", "15")]
    [InlineData("congruent 5 1 4", "true")]
    [InlineData("divisors 1", "1")]
    [InlineData("totient 1", "1")]
    [InlineData("factor 1", "")]
    [InlineData("nextprime 2^61-1", "2305843009213693967")]
    [InlineData("tobinary -5", "-101")]
    [InlineData("tohex 3735928559", "deadbeef")]
    [InlineData("fromhex -0x10", "-16")]
    [InlineData("frombinary 0b1_0000", "16")]
    [InlineData("tobase 255 2", "11111111")]
    [InlineData("frombase -- -ZZ 36", "-1295")]
    [InlineData("permute 5 0", "1")]
    [InlineData("combine 0 0", "1")]
    [InlineData("fib 0", "0")]
    [InlineData("triangular 0", "0")]
    [InlineData("fibonaccisum 0", "0")]
    public void Integer_operations(string args, string expected) => Assert.Equal(expected, Run.Value(args, tty: true));

    [Theory]
    [InlineData("frombinary 102", "not a valid binary number")]
    [InlineData("fromhex xyz", "hexadecimal")]
    [InlineData("tobase 10 1", "between 2 and 36")]
    [InlineData("combine 2 3", "cannot be greater")]
    [InlineData("isprime 1.5", "integer")]
    [InlineData("factor 0", "positive")]
    [InlineData("crt 1 2 3", "at least 4")]
    [InlineData("crt 1 2 3 4 5", "pairs")]
    [InlineData("crt 1 4 2 6", "no common solution")]
    [InlineData("modpow 2 3 0", "zero")]
    public void Integer_operation_errors(string args, string message) => FailsWith(args, message);

    [Fact]
    public void Primes_count() => Assert.Equal("7919", Run.Value("primes --count 1000").Split('\n')[999]);

    [Theory]
    [InlineData("arithmetic 1 0.5 3", "2")]
    [InlineData("geometric 3 -2 4", "-24")]
    [InlineData("sumgeometric 5 1 4", "20")]
    [InlineData("series geometric 1 0.5 10", "1.998046875")]
    [InlineData("series arithmetic 10 -2 1", "30")]
    [InlineData("series squares -2 2", "10")]
    [InlineData("series cubes -2 3", "27")]
    [InlineData("taylor cos 0 5", "1")]
    [InlineData("taylor ln 0.5 60", "0.405465108108164")]
    [InlineData("zeta 4", "1.08232323371114")]
    [InlineData("zeta 2 100000", "1.64493406684823")]
    [InlineData("harmonic 10000000", "16.6953113658599")]
    [InlineData("distance 0 0 0 1 2 2", "3")]
    [InlineData("midpoint 0 0 0 2 4 6 -o text", "(1, 2, 3)")]
    [InlineData("area 0 0 1 0 1 1 0 1", "1")]
    [InlineData("perimeter 0 0 1 0 1 1 0 1", "4")]
    public void Sequences_and_geometry(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory]
    [InlineData("zeta 1", "s > 1")]
    [InlineData("taylor ln 2 5", "converges")]
    [InlineData("taylor tan 1 5", "one of exp, sin, cos, ln")]
    [InlineData("series arithmetic 1 0 5", "step cannot be zero")]
    [InlineData("arithmetic 1 1 0", "at least 1")]
    [InlineData("distance 0 0 1 1 1", "4 numbers")]
    [InlineData("slope 1 1 1 5", "vertical")]
    [InlineData("area 0 0 1 1 2 2 3", "odd number")]
    [InlineData("circlearea -1", "negative")]
    public void Sequence_and_geometry_errors(string args, string message) => FailsWith(args, message);

    [Theory]
    [InlineData(1, "mile", "km", 1.609344)]
    [InlineData(1, "inch", "cm", 2.54)]
    [InlineData(1, "lb", "kg", 0.45359237)]
    [InlineData(1, "gal", "L", 3.785411784)]
    [InlineData(1, "cup", "floz", 8)]
    [InlineData(1, "acre", "ft2", 43560)]
    [InlineData(1, "KiB", "B", 1024)]
    [InlineData(1, "MB", "Mb", 8)]
    [InlineData(1, "MB", "kB", 1000)]
    [InlineData(1, "Kb", "B", 125)]
    [InlineData(1, "Gbit", "MB", 125)]
    [InlineData(0, "C", "F", 32)]
    [InlineData(-40, "F", "C", -40)]
    [InlineData(100, "kph", "mph", 62.13711922373339)]
    [InlineData(180, "deg", "rad", Math.PI)]
    [InlineData(1, "year", "day", 365.2425)]
    public void Units_convert(double value, string from, string to, double expected) =>
        Assert.Equal(expected, CalcX.Units.Convert(value, from, to), 9);

    [Fact]
    public void Units_round_trip_and_validate()
    {
        foreach (var unit in CalcX.Units.All)
        {
            var other = CalcX.Units.All.First(u => u.Category == unit.Category && u != unit);
            Assert.Equal(3, CalcX.Units.Convert(CalcX.Units.Convert(3, unit.Name, other.Name), other.Name, unit.Name), 9);
        }
        Assert.Throws<CalcException>(() => CalcX.Units.Convert(-500, "F", "C"));
        FailsWith("convert 1 kilo m", "kilometer");
    }

    [Theory]
    [InlineData("derivative \"x^2\" 3", 6)]
    [InlineData("derivative \"ln(x)\" 2", 0.5)]
    [InlineData("derivative \"exp(x)\" 1", Math.E)]
    [InlineData("integrate \"1/x\" 1 e", 1)]
    [InlineData("integrate \"4/(1+x^2)\" 0 1", Math.PI)]
    [InlineData("integrate \"x^2\" 3 0", -9)]
    [InlineData("integrate \"x^2\" 0 3 100", 9)]
    [InlineData("root \"x^3 - 2x - 5\" 2", 2.0945514815423265)]
    [InlineData("root \"exp(x) - 2\" 0 5", 0.6931471805599453)]
    [InlineData("maximize \"sin(x)\" 0 pi", 1)]
    [InlineData("minimize \"(x - 2)^2 + 1\" -10 10", 1)]
    [InlineData("limit \"(1-cos(x))/x^2\" 0", 0.5)]
    [InlineData("limit \"(sqrt(1+x)-1)/x\" 0", 0.5)]
    [InlineData("limit \"sqrt(x)\" 0 right", 0)]
    [InlineData("limit \"abs(x)/x\" 0 right", 1)]
    public void Calculus(string args, double expected) => Close(args, expected);

    [Theory]
    [InlineData("integrate \"1/x\" -1 1", "diverge")]
    [InlineData("root \"x^2 + 1\" 0", "No root")]
    [InlineData("root \"x^2 + 1\" 0 1", "same sign")]
    [InlineData("limit \"1/x\" 0", "infinite")]
    [InlineData("limit \"log(x)\" 0 right", "infinite")]
    [InlineData("limit \"sin(1/x)\" 0", "oscillates")]
    [InlineData("limit \"abs(x)/x\" 0", "does not exist")]
    [InlineData("derivative \"x*y\" 1", "Unknown name 'y'")]
    public void Calculus_errors(string args, string message) => FailsWith(args, message);

    [Fact]
    public void Calculus_respects_degrees() => Close("-d derivative \"sin(x)\" 0", Math.PI / 180, 12);

    [Fact]
    public void Session_runs_operations_in_scripts()
    {
        var s = new Session(new FakeIo(null, new Dictionary<string, string?>(), false), new Options());
        Assert.Equal("4", Format.Text(s.RunLine("sqrt 16", false)!));
        Assert.Null(s.RunLine("x = 2", false));
        Assert.Equal("2", Format.Text(s.RunLine("x = 2", true)!));
    }
}
