using System.Numerics;
using CalcX.Core;
using CalcX.Expressions;

namespace CalcX.Tests;

public sealed class ExpressionTests
{
    private static Value Eval(string s, Context? ctx = null) => Evaluator.Evaluate(s, ctx ?? new Context());

    private static double Num(string s) => Format.ToDouble(Eval(s))!.Value;

    private static CalcException Fails(string s, int code, string? contains = null)
    {
        var e = Assert.Throws<CalcException>(() => Eval(s));
        Assert.Equal(code, e.ExitCode);
        if (contains is not null)
        {
            Assert.Contains(contains, e.Message, StringComparison.Ordinal);
        }
        return e;
    }

    [Theory]
    [InlineData("42", "42")]
    [InlineData("1_000_000", "1000000")]
    [InlineData("0xff", "255")]
    [InlineData("0XFF", "255")]
    [InlineData("0b1010", "10")]
    [InlineData("0o17", "15")]

    public void Integer_literals_are_exact(string s, string expected) =>
        Assert.Equal(BigInteger.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), Assert.IsType<IntegerValue>(Eval(s)).N);

    [Theory]
    [InlineData("3.25", 3.25)]
    [InlineData(".5", 0.5)]
    [InlineData("1e-9", 1e-9)]
    [InlineData("3.", 3)]
    public void Decimal_literals(string s, double expected) => Assert.Equal(expected, Num(s));

    [Theory]
    [InlineData("1..2")]
    [InlineData("1.2.3")]
    [InlineData("0x")]
    [InlineData("0b2")]
    [InlineData("1__0")]
    [InlineData("1_")]
    [InlineData("0xfg")]
    public void Bad_literals_are_usage_errors(string s) => Fails(s, ExitCodes.Usage);

    [Theory]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2 + 3) * 4", 20)]
    [InlineData("10 - 4 - 3", 3)]
    [InlineData("2 * 3 / 4", 1.5)]
    [InlineData("2^3^2", 512)]
    [InlineData("2**3**2", 512)]
    [InlineData("-2^2", -4)]
    [InlineData("(-2)^2", 4)]
    [InlineData("2^-1", 0.5)]
    [InlineData("-3 % 2", -1)]
    [InlineData("5!", 120)]
    [InlineData("3!^2", 36)]
    [InlineData("2^3!", 64)]
    [InlineData("--3", 3)]
    [InlineData("+-+3", -3)]
    [InlineData("2pi", 2 * Math.PI)]
    [InlineData("3(4 + 1)", 15)]
    [InlineData("(1 + 1)(2 + 2)", 8)]
    [InlineData("1/2pi", 1 / (2 * Math.PI))]
    [InlineData("6/2(1+2)", 1)]
    [InlineData("1E+3", 1000)]
    [InlineData("6.02e23", 6.02e23)]
    public void Operators_and_precedence(string s, double expected) => Assert.Equal(expected, Num(s), 12);

    [Theory]
    [InlineData("3 > 2", true)]
    [InlineData("3 < 2", false)]
    [InlineData("2 <= 2", true)]
    [InlineData("1 + 1 == 2", true)]
    [InlineData("1 != 1", false)]
    [InlineData("1 < 2 && 2 < 3", true)]
    [InlineData("1 > 2 || 2 > 3", false)]
    [InlineData("!0", true)]
    [InlineData("!3", false)]
    [InlineData("0.1 + 0.2 == 0.3", false)]
    public void Comparisons_and_logic(string s, bool expected) => Assert.Equal(expected, Assert.IsType<BoolValue>(Eval(s)).B);

    [Fact]
    public void And_and_or_short_circuit()
    {
        Assert.False(((BoolValue)Eval("0 && 1/0")).B);
        Assert.True(((BoolValue)Eval("1 || 1/0")).B);
    }

    [Theory]
    [InlineData("0xF0 | 0x0F", "255")]
    [InlineData("0xFF & 0x0F", "15")]
    [InlineData("1 << 70", "1180591620717411303424")]
    [InlineData("1024 >> 3", "128")]
    [InlineData("~0", "-1")]
    [InlineData("xor(0b1100, 0b1010)", "6")]
    [InlineData("2^64", "18446744073709551616")]
    [InlineData("2^64 - 1", "18446744073709551615")]
    [InlineData("30!", "265252859812191058636308480000000")]
    [InlineData("0xFFFFFFFFFFFFFFFF + 1", "18446744073709551616")]
    [InlineData("10/2", "5")]
    [InlineData("gcd(2^40, 6^20)", "1048576")]
    [InlineData("3!!", "720")]
    public void Exact_integer_expressions(string s, string expected) =>
        Assert.Equal(expected, Format.Whole(Assert.IsType<IntegerValue>(Eval(s)).N));

    [Fact]
    public void Falls_back_to_doubles_for_fractions() => Assert.Equal(3.5, Assert.IsType<NumberValue>(Eval("7/2")).X);

    [Fact]
    public void Variables_keep_exact_integers()
    {
        var ctx = new Context();
        Eval("x = 2^64", ctx);
        Assert.Equal(BigInteger.Pow(2, 64) + 1, ((IntegerValue)Eval("x + 1", ctx)).N);
        Assert.Equal(28.274333882308138, Format.ToDouble(Eval("r = 3; pi * r^2", ctx))!.Value, 12);
    }

    [Theory]
    [InlineData("sqrt(16)", 4)]
    [InlineData("cbrt(-27)", -3)]
    [InlineData("nthroot(32, 5)", 2)]
    [InlineData("nthroot(-8, 3)", -2)]
    [InlineData("ln(e)", 1)]
    [InlineData("log(1000, 10)", 3)]
    [InlineData("log2(8)", 3)]
    [InlineData("hypot(3, 4)", 5)]
    [InlineData("sin(pi/2)", 1)]
    [InlineData("sin(pi)", 0)]
    [InlineData("cos(pi/2)", 0)]
    [InlineData("atan2(1, 1)", Math.PI / 4)]
    [InlineData("acosh(1)", 0)]
    [InlineData("deg(pi)", 180)]
    [InlineData("floor(-1.5)", -2)]
    [InlineData("ceil(-1.5)", -1)]
    [InlineData("trunc(-1.5)", -1)]
    [InlineData("round(2.5)", 3)]
    [InlineData("round(-2.5)", -3)]
    [InlineData("round(1.005, 2)", 1.01)]
    [InlineData("round(1234.5, -2)", 1200)]
    [InlineData("clamp(15, 0, 10)", 10)]
    [InlineData("mean(1, 2, 3, 4)", 2.5)]
    [InlineData("mod(-7, 3)", 2)]
    [InlineData("comb(52, 5)", 2598960)]
    [InlineData("perm(10, 3)", 720)]
    [InlineData("tau", 2 * Math.PI)]
    [InlineData("phi", 1.618033988749895)]
    public void Functions_and_constants(string s, double expected) => Assert.Equal(expected, Num(s), 12);

    [Theory]
    [InlineData("sqrt(-1)", "negative")]
    [InlineData("ln(0)", "positive")]
    [InlineData("log(8, 1)", "base")]
    [InlineData("asin(2)", "−1 ≤ x ≤ 1")]
    [InlineData("nthroot(-16, 4)", "even root")]
    [InlineData("1/0", "Division by zero")]
    [InlineData("5 % 0", "Modulo by zero")]
    [InlineData("0^-1", "negative power")]
    [InlineData("(-8)^(1/3)", "not a real number")]
    [InlineData("171! + 0.5", "too large")]
    public void Domain_errors(string s, string message) => Fails(s, ExitCodes.CalculationError, message);

    [Theory]
    [InlineData("sqrt(1, 2)", "takes 1 argument")]
    [InlineData("max()", "at least 1")]
    [InlineData("nosuch(1)", "Unknown function 'nosuch'")]
    [InlineData("5e", "unfinished exponent")]
    [InlineData("1.5e", "unfinished exponent")]
    [InlineData("sin", "is a function")]
    [InlineData("root(8, 3)", "Unknown function 'root'")]
    [InlineData("2.5!", "integer")]
    [InlineData("sin = 1", "function name")]
    [InlineData("", "empty")]
    [InlineData("2 +", "ends too early")]
    [InlineData("(1 + 2", "Expected ')'")]
    [InlineData("2 3", "Unexpected '3'")]
    [InlineData("1 $ 2", "Unexpected character '$'")]
    [InlineData("1 \u0007 2", "U+0007")]
    [InlineData("1.5 & 1", "integer")]
    public void Usage_errors(string s, string message) => Fails(s, ExitCodes.Usage, message);

    [Fact]
    public void Percent_sign_gets_a_hint()
    {
        var e = Fails("6.5%", ExitCodes.Usage);
        Assert.Contains("remainder operator", e.Hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Degree_mode_is_exact_at_right_angles()
    {
        var ctx = new Context { Angle = AngleUnit.Degrees };
        Assert.Equal(0.5, Format.ToDouble(Eval("sin(30)", ctx))!.Value, 15);
        Assert.Equal(0, Format.ToDouble(Eval("sin(180)", ctx)));
        Assert.Throws<CalcException>(() => Eval("tan(90)", ctx));
    }

    // Security review: limits and stack safety.

    [Fact]
    public void Expression_length_is_limited() => Fails(string.Concat(Enumerable.Repeat("1+", Limits.ExpressionLength)), ExitCodes.Usage, "longer than");

    [Fact]
    public void Nesting_is_limited() => Fails(new string('(', 4000) + "1" + new string(')', 4000), ExitCodes.Usage, "nested");

    [Fact]
    public void Long_chains_evaluate_without_recursion()
    {
        Assert.Equal("2001000", Format.Whole(((IntegerValue)Eval(string.Join('+', Enumerable.Range(1, 2000)))).N));
        Assert.Equal(1000, Num(string.Join('+', Enumerable.Repeat("0.5", 2000))), 9);
        Assert.True(((BoolValue)Eval(string.Join("||", Enumerable.Repeat("1", 3000)))).B);
    }

    [Fact]
    public void Factorial_chains_are_limited() => Fails("3" + new string('!', 4990), ExitCodes.Limit);

    [Theory]
    [InlineData("9^99999 * 9^99999")]
    [InlineData("10^(10^6)")]
    [InlineData("1 << 1000000 << 1000000")]
    public void Exact_results_are_size_limited(string s) => Fails(s, ExitCodes.Limit);

    [Fact]
    public void Chained_assignments_cannot_grow_without_bound()
    {
        var ctx = new Context();
        Eval("a = 9^50000", ctx);
        var e = Assert.Throws<CalcException>(() => Eval("b = a * a * a", ctx));
        Assert.Equal(ExitCodes.Limit, e.ExitCode);
    }

    [Fact]
    public void Gcd_of_huge_numbers_is_limited() => Fails("gcd(3^200000, 2^330000)", ExitCodes.Limit);

    [Fact]
    public void Compiled_functions_never_substitute_text()
    {
        var f = Evaluator.Compile("exp(x) + max(x, 0)", new Context());
        Assert.Equal(Math.E + 1, f(1), 12);
        Assert.Equal(9, Evaluator.Compile("f(x) = x^2", new Context())(3));
        Assert.Equal(0, Evaluator.Compile("sin", new Context())(0));
    }

    [Fact]
    public void Calculus_work_is_budgeted()
    {
        var big = string.Join("+", Enumerable.Repeat("sin(x)", 1400));
        var r = Run.Calc(["integrate", big, "0", "1", "10000000"]);
        Assert.Equal(ExitCodes.Limit, r.Code);
    }
}
