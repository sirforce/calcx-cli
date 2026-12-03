// Minimal reproduction of a Native AOT bug found in calcx's QA round 2 (.NET 10.0.14, osx-arm64): after an
// exception is caught, a caller's doubles held in the callee-saved registers d8–d15 aren't restored, so they come
// back with values from the frame that threw. The JIT build prints the expected values; the AOT build doesn't.
//
//   dotnet run -c Release                                   lo=-0.5 hi=0.25 (expected -0.5 0.25), exit 0
//   dotnet publish -c Release -r osx-arm64 -o out && ./out/aot-fp-repro     wrong values, exit 1
//
// Checked 2026-12-03: fails on osx-arm64 with ILCompiler and runtime 10.0.14 and 10.0.15; passes on win-x64 with
// 10.0.15. Tracked as dotnet/runtime#135616: the Mach-O compact-unwind encoding puts the d8–d15 pair flags six
// bits too high, so the unwinder never restores them (macOS, likely iOS; Linux and Windows use other formats).
using System.Runtime.CompilerServices;

static class Program
{
    private sealed class Boom : Exception;

    // The thrower keeps doubles live in callee-saved floating-point registers before throwing.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Thrower(double x)
    {
        double a = 1.0, b = 2.0, c = 3.0, d = 4.0, e = 5.0, f = 6.0, g = 7.0, h = 8.0;
        for (var i = 0; i < 3; i++)
        {
            a += Helper(x); b += Helper(a); c += Helper(b); d += Helper(c);
            e += Helper(d); f += Helper(e); g += Helper(f); h += Helper(g);
        }
        if (x < 0)
        {
            throw new Boom();
        }
        return a + b + c + d + e + f + g + h;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Helper(double v) => v * 0.0;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Safe(double x)
    {
        try
        {
            return Thrower(x);
        }
        catch (Boom)
        {
            return double.NaN;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Caller(double lo, double hi)
    {
        double keepLo = lo * 1.0, keepHi = hi * 1.0, sum = 0;
        for (var i = 0; i < 2; i++)
        {
            sum += Safe(-1) is var y && double.IsNaN(y) ? 0 : y;
            sum += Helper(keepLo) + Helper(keepHi);
        }
        // Compare through memory, so the check itself isn't fooled by the same corrupted registers.
        var seen = new[] { keepLo, keepHi };
        Console.WriteLine($"lo={seen[0]:R} hi={seen[1]:R} (expected -0.5 0.25)");
        return BitConverter.DoubleToInt64Bits(seen[0]) == BitConverter.DoubleToInt64Bits(-0.5)
            && BitConverter.DoubleToInt64Bits(seen[1]) == BitConverter.DoubleToInt64Bits(0.25) ? 0 : 1;
    }

    private static int Main() => Caller(-0.5, 0.25);
}
