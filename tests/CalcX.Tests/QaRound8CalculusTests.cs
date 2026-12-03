using System.Globalization;
using CalcX.Core;

namespace CalcX.Tests;

/// <summary>
/// Regression tests for the calculus findings of QA round 8 (docs/qa/round-8.md). Reference values come from mpmath
/// (40 digits) and exact arithmetic, not from calcx. Where no digit of the answer can be trusted, the test asks for a
/// refusal: a smaller number of digits, or none, is right; a confident wrong value is not.
/// </summary>
public sealed class QaRound8CalculusTests
{
    private static double Num(string args) => double.Parse(Run.Value(args), CultureInfo.InvariantCulture);

    private static void Close(string args, double expected, double relative) =>
        Assert.True(Math.Abs(Num(args) - expected) <= relative * Math.Abs(expected), $"calcx {args} = {Run.Value(args)}, expected {expected}");

    private static void Refuses(string args, string message)
    {
        var r = Run.Calc(args);
        Assert.Equal(ExitCodes.CalculationError, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
    }

    /// <summary>The printed value has at most this many significant digits.</summary>
    private static void AtMostDigits(string args, int digits)
    {
        var text = Run.Value(args).TrimStart('-').Split('e')[0].Replace(".", "", StringComparison.Ordinal).Trim('0');
        Assert.True(text.Length <= digits, $"calcx {args} = {Run.Value(args)}: more than {digits} digits");
    }

    // ---------------------------------------------------------------- limit

    [Theory] // R8-AERO-1, R7-AERO-10: a jump next to f(a) is not continuity
    [InlineData("limit \"1 + 1e-5*sign(x)\" 0")]
    [InlineData("limit \"floor(x*1e6)/1e6\" 0.5")]
    public void Jumps_beside_f_of_a_have_no_limit(string args) => Refuses(args, "does not exist");

    [Theory] // R8-AERO-1: one-sided limits across a small jump are the side's own value
    [InlineData("limit \"1000 + 0.05*(x>=0)\" 0 left", 1000)]
    [InlineData("limit \"1 + 5e-5*(x>=0)\" 0 left", 1)]
    [InlineData("limit \"1 + 5e-5*(x>=0)\" 0 right", 1.00005)]
    public void One_sided_limits_across_a_jump(string args, double expected) => Close(args, expected, 1e-12);

    [Theory] // R8-AERO-2: a plateau, then a drop onto the limit (exact values)
    [InlineData("limit \"8956.1 + 0.0889*exp(-(x/3070)^2)\" inf", 8956.1)]
    [InlineData("limit \"1e5 + exp(-(x/1000)^2)\" inf", 100000)]
    [InlineData("limit \"100 + exp(-(1e-6/x)^2)\" 0", 100)]
    [InlineData("limit \"-69359 - 7.95/(1+exp(x/2740))\" inf", -69359)]
    public void Plateaus_before_the_approach_are_not_the_limit(string args, double expected) => Close(args, expected, 1e-12);

    [Theory] // R8-AERO-3: a tail dominated by rounding is cut by its measured noise (the limit is e)
    [InlineData("limit \"(1+3/x)^(x/3)\" inf")]
    [InlineData("limit \"(1+1/(x/202))^(x/202)\" inf")]
    [InlineData("limit \"(1+1/(x/101))^(x/101)\" inf")]
    [InlineData("limit \"(1+1/(x/1e4))^(x/1e4)\" inf")]
    public void Noisy_tails_are_not_constant_tails(string args) => Close(args, Math.E, 1e-7);

    [Fact] // R8-AERO-3: the documented example now carries the digits its noise allows (e = 2.718281828…)
    public void Compound_interest_limit() => Assert.Equal("2.7182818", Run.Value("limit \"(1 + 1/x)^x\" inf"));

    // ---------------------------------------------------------------- derivative

    [Fact] // R8-AERO-4: a kink 1e-3 from x is not averaged in (exact: 2x − 1)
    public void Kink_beside_x_is_not_averaged() => Close("derivative \"abs(x - 1000) + x^2\" 999.999", 1998.998, 1e-9);

    [Theory] // R8-AERO-4: kinks too close to resolve are refused, not averaged (true 14593.8478 and 377.324)
    [InlineData("derivative \"abs(x - 7297.424) + x^2\" 7297.4239")]
    [InlineData("derivative \"0.403*abs(x - 188.863500001988) + x^2\" 188.8635")]
    public void Unresolvable_nearby_kinks_are_refused(string args) => Refuses(args, "estimates over different steps disagree");

    [Theory] // R8-AERO-5: staircase noise from a term near 1 (true slopes 1e-12, 1e-17, 3.743e-13)
    [InlineData("derivative \"exp(x) - 1 - x\" 1e-12")]
    [InlineData("derivative \"exp(x/1e5) - 1 - x/1e5\" 1e-7")]
    [InlineData("derivative \"1 + tanh(x)\" -- -15")]
    public void Staircase_noise_is_refused(string args) => Refuses(args, "rounding noise");

    [Fact] // R8-AERO-6: a step wider than the cosine's period at large x doesn't alias (mpmath 7.88137916608e-7)
    public void Periodic_terms_at_large_x_do_not_alias() =>
        Close("derivative \"x/884052 + cos(x/884052)\" 5882660000", 7.881379166079974e-7, 1e-8);

    [Theory] // R7-AERO-4: cancellation that round 7 refused with a false bound (mpmath)
    [InlineData("derivative \"1 - cos(x)\" 1e-6", 9.999999999998333e-7, 1e-9)]
    [InlineData("derivative \"sqrt(1+x^2) - 1\" 1e-6", 9.999999999995e-7, 1e-9)]
    [InlineData("derivative \"cosh(x/36.71) - 1\" -- -1.30796e-4", -9.705673859667301e-8, 1e-6)]
    [InlineData("derivative \"cos(x) - 1\" 1e-9", -1e-9, 1e-6)]
    public void Cancellation_slopes_are_measured(string args, double expected, double relative) => Close(args, expected, relative);

    [Theory] // R7-AERO-4: no slope bound is stated where none is provable (true slopes 1.13e-5 and −6.3e-12)
    [InlineData("derivative \"2415000000.0 + 1.5e-06*sin(x/0.06445)\" -- -312.691")]
    [InlineData("derivative \"133800000000.0 + 3.83e-06*sin(x/494000.0)\" 728169000")]
    [InlineData("derivative \"1 - cos(x)\" 1e-7")]
    public void No_false_slope_bounds(string args)
    {
        var r = Run.Calc(args);
        Assert.DoesNotContain("|slope| <", r.Err, StringComparison.Ordinal);
        if (r.Code == 0)
        {
            Assert.NotEqual("0", r.Out.Trim());
        }
    }

    [Theory] // R8-AERO-9: f exactly 0 by cancellation is noise, not a slope of 0 or underflow (true −2.9e-16, 5e-19)
    [InlineData("derivative \"1 - cos(x/9004000)\" -- -0.0235004")]
    [InlineData("derivative \"x - sin(x)\" 1e-9")]
    [InlineData("derivative \"sqrt(1 + (x/840000.0)^2) - 1\" 2.44797e-07")]
    public void Cancelled_to_zero_is_noise(string args) => Refuses(args, "smaller than f's rounding noise");

    [Theory] // R8-AERO-10: small cancellations print only the digits that are right (mpmath)
    [InlineData("derivative \"ln((x + 8495)/x)\" 835162000", -1.2179165006321804e-14, 1e-8)]
    [InlineData("derivative \"ln(1+x) - x\" 1e-7", -9.999999000000099e-8, 1e-6)] // (6 digits: -1.00000e-7)
    public void Small_cancellations_have_honest_digits(string args, double expected, double relative) => Close(args, expected, relative);

    [Theory] // R6-AERO-6: the reason is given, not "isn't differentiable"
    [InlineData("derivative \"1e30 + x\" 1", "rounding noise")]
    [InlineData("derivative \"1/x\" 1e-300", "beyond the range of a double")]
    public void Unmeasurable_slopes_say_why(string args, string message) => Refuses(args, message);

    // ---------------------------------------------------------------- root

    [Theory] // R8-AERO-7, R6-AERO-7: a plateau of exact zeros limits the digits (true roots 1e-9 and 1e-6)
    [InlineData("root \"1 + x - 1.000000001\" 1", 1e-9)]
    [InlineData("root \"1e9*(1 + x/1000) - 1e9*(1 + 1e-6/1000)\" 1", 1e-6)]
    public void Plateau_roots_are_not_overstated(string args, double expected)
    {
        Close(args, expected, 1e-6);
        AtMostDigits(args, 8);
    }

    [Theory] // R8-AERO-7: f is exactly 0 from 7.86e-9 to 8.04e-9 (python scan); the digits printed cover all of it
    [InlineData("root \"12250.0*(1 + x/814000.0) - 12250.0*(1 + 8.01736e-09/814000.0)\" 81400.00000000802", "8e-9")]
    [InlineData("root \"1398000.0*(1 + x/6460.0) - 1398000.0*(1 + -5.4319e-11/6460.0)\" 645.9999999999457", "-5e-11")]
    public void Zero_plateaus_bound_the_digits(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact] // R8-AERO-8: a closest approach 1e-19 above 0 is not a root, from any guess
    public void Near_miss_is_not_a_root_from_far()
    {
        Refuses("root \"(x-1e6)^2 + 1e-19\" 5e5", "doesn't reach it");
        Refuses("root \"(x-1e6)^2 + 1e-19\" 9e5", "doesn't reach it");
    }

    [Theory] // R8-AERO-8: double roots in any units of f (√2 and √2e6)
    [InlineData("root \"(x^2-2)^2*1e6\" 1", 1.4142135623730951)]
    [InlineData("root \"(x^2-2e6)^2\" 1000", 1414.213562373095)]
    [InlineData("root \"1e-6*(x^2-2)^2\" 1", 1.4142135623730951)]
    public void Double_roots_in_any_units(string args, double expected)
    {
        Close(args, expected, 1e-10);
        Assert.Contains("a double root to within rounding", Run.Calc(args).Err, StringComparison.Ordinal);
    }

    [Theory] // R7-AERO-7: the root (1.41e-10) is lost in a plateau 3e-8 wide: refused, not 2e-8 or 0
    [InlineData("root \"cosh(x) - 1 - 1e-20\" 1")]
    [InlineData("root \"cosh(x) - 1 - 1e-20\" 0.1")]
    [InlineData("root \"cosh(x) - 1 - 1e-20\" 1e-9")]
    public void Roots_lost_in_rounding_are_refused(string args) => Refuses(args, "within its rounding noise of 0");

    [Theory] // Unchanged: genuine roots keep their digits (exact or mpmath)
    [InlineData("root \"sin(x)\" 2e6", 2000000.715128334)]
    [InlineData("root \"cos(x) - x\" 1", 0.7390851332151607)]
    [InlineData("root \"x - 3e-20\" 1", 3e-20)]
    public void Ordinary_roots_keep_their_digits(string args, double expected) => Close(args, expected, 1e-12);

    [Fact] // R3-AERO-8: where doubles are coarse, the refusal names their spacing, not a jump
    public void Coarse_doubles_are_named_not_called_a_jump()
    {
        Refuses("derivative \"sin(x)\" 1e16", "doubles near x are 2 apart");
        Refuses("derivative \"floor(x)\" 2", "f jumps at 2");
    }
}
