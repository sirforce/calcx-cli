using System.Runtime.CompilerServices;

namespace CalcX.Core;

/// <summary>
/// Catches CalcException without corrupting the caller's floating-point registers.
/// </summary>
/// <remarks>
/// Works around a Native AOT bug seen with .NET 10.0.14 and 10.0.15 on osx-arm64 (dotnet/runtime#135616: Mach-O
/// compact-unwind metadata misplaces the d8–d15 flags; Windows x64 is unaffected) (QA round 2; reproduced in a 40-line program
/// with no calcx code): when a caught exception unwinds, the callee-saved registers d8–d15 aren't restored, so a
/// double that a caller keeps in one comes back holding a value from the frame that threw. That made root report
/// "f is undefined at 1" for a bound of -0.5 and lose Colebrook roots, and it can skew any numerical method that
/// catches an undefined f(x) and carries on. The JIT build is unaffected.
///
/// The fix is structural: the catch is in an inner method, and the outer method — which has no exception handling
/// and keeps eight doubles live across the call — saves d8–d15 in its prologue and restores them in its epilogue,
/// so its caller sees the right values. Every catch after which numerical code continues goes through here.
///
/// It isn't a complete cure (QA round 5): with Derivative's refusals caught through Try inside root's Newton loop,
/// which keeps many doubles live, the AOT build still came back with several of them corrupted. So numerical loops
/// avoid exception paths where they can (root's slope no longer falls back to Derivative), and
/// eng/smoke-test.sh plus a JIT-versus-AOT diff of calculus cases check the native binary.
/// </remarks>
public static class FpGuard
{
    /// <summary>f(x), or NaN with the exception when f throws a CalcException.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double Eval(Func<double, double> f, double x, out CalcException? error)
    {
        double r0 = Opaque(x) + 1, r1 = r0 + 1, r2 = r1 + 1, r3 = r2 + 1, r4 = r3 + 1, r5 = r4 + 1, r6 = r5 + 1, r7 = r6 + 1;
        var y = EvalInner(f, x, out error);
        Sink(r0, r1, r2, r3, r4, r5, r6, r7);
        return y;
    }

    /// <summary>body(), or handler(e) when it throws a CalcException that filter accepts (all, by default).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static T Try<T>(Func<T> body, Func<CalcException, T> handler, Func<CalcException, bool>? filter = null)
    {
        double r0 = Opaque(1) + 1, r1 = r0 + 1, r2 = r1 + 1, r3 = r2 + 1, r4 = r3 + 1, r5 = r4 + 1, r6 = r5 + 1, r7 = r6 + 1;
        var result = TryInner(body, handler, filter);
        Sink(r0, r1, r2, r3, r4, r5, r6, r7);
        return result;
    }

    /// <summary>body(), or handler(e) when it throws an exception that filter accepts.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(Action body, Action<Exception> handler, Func<Exception, bool> filter)
    {
        double r0 = Opaque(1) + 1, r1 = r0 + 1, r2 = r1 + 1, r3 = r2 + 1, r4 = r3 + 1, r5 = r4 + 1, r6 = r5 + 1, r7 = r6 + 1;
        RunInner(body, handler, filter);
        Sink(r0, r1, r2, r3, r4, r5, r6, r7);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double EvalInner(Func<double, double> f, double x, out CalcException? error)
    {
        try
        {
            error = null;
            return f(x);
        }
        catch (CalcException e)
        {
            error = e;
            return double.NaN;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T TryInner<T>(Func<T> body, Func<CalcException, T> handler, Func<CalcException, bool>? filter)
    {
        try
        {
            return body();
        }
        catch (CalcException e) when (filter is null || filter(e))
        {
            return handler(e);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunInner(Action body, Action<Exception> handler, Func<Exception, bool> filter)
    {
        try
        {
            body();
        }
        catch (Exception e) when (filter(e))
        {
            handler(e);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Opaque(double x) => x * 0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Sink(double a, double b, double c, double d, double e, double f, double g, double h)
    {
    }
}
