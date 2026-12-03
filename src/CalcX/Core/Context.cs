using System.Numerics;

namespace CalcX.Core;

public enum AngleUnit
{
    Radians,
    Degrees,
}

/// <summary>A variable's value: exact integers stay exact (x = 2^64; x + 1).</summary>
public readonly record struct Number(double Value, BigInteger? Exact = null)
{
    public static implicit operator Number(double x) => new(x);

    public static Number Of(BigInteger n) => new((double)n, n);
}

/// <summary>Settings and state shared by operations and expressions during one run or interactive session.</summary>
public sealed class Context
{
    public AngleUnit Angle { get; set; } = AngleUnit.Radians;

    public RandomSource Random { get; set; } = new SystemRandomSource();

    /// <summary>User variables, including <c>ans</c>. They take precedence over constants of the same name.</summary>
    public Dictionary<string, Number> Variables { get; } = new(StringComparer.Ordinal);

    /// <summary>User-defined functions: f(x) = x^2.</summary>
    public Dictionary<string, (IReadOnlyList<string> Parameters, object Body)> Functions { get; } = new(StringComparer.Ordinal);

    /// <summary>Notes for stderr from a calculation (a reading the parser chose, a result to double-check).</summary>
    public List<string> Notes { get; } = [];

    /// <summary>Current nesting of user-function calls (bounded, so recursion can't overflow the stack).</summary>
    public int CallDepth { get; set; }

    private long _steps;

    /// <summary>Starts a new evaluation budget: once per program, operation argument or calculus operation.</summary>
    public void ResetBudget() => _steps = 0;

    /// <summary>
    /// Charges one evaluation step (one expression node, in either evaluator, including inside user functions) and
    /// checks the stack. User functions multiply work (f(x) = f(x-1) + f(x-1)) and nesting (64 calls × 200 levels),
    /// so both are bounded here rather than by the size of the text.
    /// </summary>
    public void Step() => Charge(1);

    private long _total;
    private long _allowance = 10 * Limits.Evaluations;

    /// <summary>
    /// A new record or line (map, a script, interactive mode): the run's total allowance grows by 10,000 steps,
    /// so ordinary work per record never runs out, while records that each use a whole budget (heavy recursion)
    /// still can't add up without bound. (A fixed lifetime total stopped long pipelines, QA round 4.)
    /// </summary>
    /// The unused allowance is capped at 10 budgets, so blank or cheap records can't bank credit for heavy ones
    /// later (40,000 empty lines let 13 whole-budget lines run; R5-SEC-5).
    public void NextRecord() => _allowance = Math.Min(_allowance + 10_000, _total + 10 * Limits.Evaluations);

    /// <summary>
    /// Charges an operation run inside a script or a stream (nextprime, factor) to the run's total, by its running
    /// time: 35 steps a microsecond, about what evaluation runs at. Operations don't count expression steps,
    /// so a script of nextprime lines ran unbounded (R5-SEC-6).
    /// </summary>
    /// <summary>Charges work outside any calculation (reading and joining script lines) to the run's total.</summary>
    public void ChargeRun(long steps)
    {
        _total += steps;
        if (_total > _allowance)
        {
            throw CalcException.Limit($"The calculations together need more than {Limits.Show(10 * Limits.Evaluations)} evaluation steps");
        }
    }

    public void ChargeTime(TimeSpan elapsed)
    {
        _total += (long)Math.Min(1e15, elapsed.TotalMicroseconds * 35); // evaluation runs at about 35 steps a µs (R6-SEC-5)
        if (_total > _allowance)
        {
            throw CalcException.Limit($"The calculations together need more than {Limits.Show(10 * Limits.Evaluations)} evaluation steps");
        }
    }

    /// <summary>Interactive mode: each line is the user's own request, so the run's total starts again.</summary>
    public void ResetTotal() => (_total, _allowance) = (0, 10 * Limits.Evaluations);

    /// <summary>
    /// Charges work: 1 per expression node, more for big-integer arithmetic (by operand size), so 0 * fact(10000)
    /// in a doubly recursive function can't run for days inside a budget of node counts. The run's total is
    /// bounded too (see <see cref="NextRecord"/>), since scripts and map reset the per-calculation budget.
    /// </summary>
    public void Charge(long cost)
    {
        _total += cost;
        if (_total > _allowance)
        {
            throw CalcException.Limit($"The calculations together need more than {Limits.Show(10 * Limits.Evaluations)} evaluation steps");
        }
        if ((_steps += cost) > Limits.Evaluations)
        {
            throw CalcException.Limit($"The calculation needs more than {Limits.Show(Limits.Evaluations)} evaluation steps; use a simpler function or fewer intervals");
        }
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw CalcException.Limit("The calculation nests too deeply (user functions calling each other inside deeply nested expressions)");
        }
    }

    // Degrees are reduced modulo 360 first (exact for doubles), so sin(1e22°) is right.
    public double ToRadians(double x) => Angle == AngleUnit.Degrees ? x % 360 * Math.PI / 180 : x;

    public double FromRadians(double x) => Angle == AngleUnit.Degrees ? x * 180 / Math.PI : x;

    /// <summary>
    /// sin/cos/tan that are exact at multiples of 90° in degree mode, and drop the ~1e-16 left over at
    /// multiples of π in radians (sin(π) is 0).
    /// </summary>
    public double Trig(string fn, double x)
    {
        if (Angle == AngleUnit.Degrees && double.IsFinite(x) && x % 90 == 0)
        {
            var quarter = (int)((((x / 90) % 4) + 4) % 4);
            int[] sin = [0, 1, 0, -1];
            int[] cos = [1, 0, -1, 0];
            return fn switch
            {
                "sin" => sin[quarter],
                "cos" => cos[quarter],
                _ => cos[quarter] == 0 ? double.NaN : (double)sin[quarter] / cos[quarter],
            };
        }
        // An angle that is exactly k·π/2 as a double (pi, 2*pi, pi/2, 10*pi) is taken as that multiple, so
        // sin(pi) is 0 rather than the 1.2e-16 left by π's rounding. Any other angle is computed as given.
        if (Angle == AngleUnit.Radians && double.IsFinite(x) && Math.Abs(x) < 1e15)
        {
            var k = Math.Round(x / (Math.PI / 2));
            if (k != 0 && k * (Math.PI / 2) == x)
            {
                var quarter = (int)(((k % 4) + 4) % 4);
                int[] sin = [0, 1, 0, -1];
                int[] cos = [1, 0, -1, 0];
                return fn switch
                {
                    "sin" => sin[quarter],
                    "cos" => cos[quarter],
                    _ => cos[quarter] == 0 ? double.NaN : (double)sin[quarter] / cos[quarter],
                };
            }
        }
        return fn switch
        {
            "sin" => Math.Sin(ToRadians(x)),
            "cos" => Math.Cos(ToRadians(x)),
            _ => Math.Tan(ToRadians(x)),
        };
    }
}
