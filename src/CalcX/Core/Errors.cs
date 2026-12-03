namespace CalcX.Core;

/// <summary>
/// Exit codes. These are part of calcx's public interface: scripts rely on them, so a code's meaning never
/// changes once released. Documented in the README under "Exit codes".
/// </summary>
public static class ExitCodes
{
    /// <summary>Success. With --check, the predicate was true.</summary>
    public const int Success = 0;

    /// <summary>The calculation failed (division by zero, outside a function's domain, no convergence…).
    /// With --check, the predicate was false.</summary>
    public const int CalculationError = 1;

    /// <summary>Invalid usage: unknown operation or option, wrong number or kind of arguments.</summary>
    public const int Usage = 2;

    /// <summary>Input could not be read or parsed: missing file, malformed CSV or JSON, non-numeric data.</summary>
    public const int Input = 3;

    /// <summary>A safety limit was reached (a result or input too large, or too much work).</summary>
    public const int Limit = 4;

    /// <summary>Interrupted with Ctrl+C.</summary>
    public const int Interrupted = 130;
}

/// <summary>An expected failure, reported as a message plus an exit code (never a stack trace).</summary>
public sealed class CalcException : Exception
{
    public CalcException(string message, int exitCode = ExitCodes.CalculationError, string? hint = null)
        : base(message)
    {
        ExitCode = exitCode;
        Hint = hint;
    }

    public CalcException()
    {
    }

    public CalcException(string message)
        : base(message)
    {
    }

    public CalcException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public int ExitCode { get; } = ExitCodes.CalculationError;

    /// <summary>An optional second line pointing the user at the fix, e.g. "Try 'calcx help convert'."</summary>
    public string? Hint { get; }

    /// <summary>The math is undefined for these values: division by zero, sqrt of a negative…</summary>
    public static CalcException Calculation(string message, string? hint = null) => new(message, ExitCodes.CalculationError, hint);

    /// <summary>The arguments are not the right kind or number of things.</summary>
    public static CalcException Usage(string message, string? hint = null) => new(message, ExitCodes.Usage, hint);

    /// <summary>Input data (a file or stdin) could not be read or understood.</summary>
    public static CalcException Input(string message, string? hint = null) => new(message, ExitCodes.Input, hint);

    /// <summary>A safety limit was reached.</summary>
    public static CalcException Limit(string message, string? hint = null) => new(message, ExitCodes.Limit, hint);
}

/// <summary>
/// Upper bounds that keep every operation fast and memory-safe, whatever the input. calcx runs untrusted
/// arguments in scripts and pipelines, so no input may hang the process or exhaust memory.
/// </summary>
public static class Limits
{
    /// <summary>Longest expression accepted, in characters.</summary>
    public const int ExpressionLength = 10_000;

    /// <summary>Deepest nesting of parentheses, function calls and unary operators.</summary>
    public const int ExpressionDepth = 200;

    /// <summary>Largest n for exact factorial (n! has ~35,660 digits).</summary>
    public const int Factorial = 10_000;

    /// <summary>Largest |n| for exact Fibonacci numbers.</summary>
    public const int Fibonacci = 100_000;

    /// <summary>Most digits in an exact integer result.</summary>
    public const int IntegerDigits = 100_000;

    /// <summary>Most items in a generated list.</summary>
    public const int ListLength = 1_000_000;

    /// <summary>Largest upper bound for the prime sieve.</summary>
    public const int Sieve = 100_000_000;

    /// <summary>Most iterations for summations and fixed-step integration.</summary>
    public const int Iterations = 10_000_000;

    /// <summary>Largest input file or stdin, in bytes.</summary>
    public const long InputBytes = 64L * 1024 * 1024;

    /// <summary>Longest single token (number) read from input.</summary>
    public const int TokenLength = 1_000;

    /// <summary>Largest output of one result, in characters.</summary>
    public const int OutputCharacters = 64_000_000;

    /// <summary>Most expression-node evaluations one calculus operation may do (iterations × expression size).</summary>
    public const long Evaluations = 100_000_000;

    /// <summary>Most numbers read from a file or stdin.</summary>
    public const int InputValues = 10_000_000;

    /// <summary>Formats a limit for messages: 1,000,000.</summary>
    public static string Show(long value) => value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
}
