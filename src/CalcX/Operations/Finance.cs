using CalcX.Core;
using static CalcX.Operations.Param;

namespace CalcX.Operations;

/// <summary>Time value of money. Rates are fractions per period: 0.05 is 5%.</summary>
internal static class Finance
{
    private const string Rates = "Rates are fractions per period: 0.05 is 5%, and a monthly rate from 6.5% a year is 0.065/12.";

    /// <summary>(1 + r)^periods − 1, accurate even for tiny rates (where the naive form loses digits).</summary>
    private static double Growth(double rate, double periods) => ExpM1(periods * LogP1(rate));

    /// <summary>ln(1 + x) without cancellation (Goldberg's method).</summary>
    private static double LogP1(double x)
    {
        var u = 1 + x;
        return u == 1 ? x : Math.Log(u) * x / (u - 1);
    }

    /// <summary>e^x − 1 without cancellation (Kahan's method).</summary>
    private static double ExpM1(double x)
    {
        var u = Math.Exp(x);
        if (u == 1)
        {
            return x;
        }
        if (double.IsPositiveInfinity(u))
        {
            return u; // ∞·x/∞ was NaN: "undefined" for fv and compound at long terms, not overflow (R7-PU-5)
        }
        var um1 = u - 1;
        return um1 == -1 ? -1 : um1 * x / Math.Log(u);
    }

    private static double Npv(double rate, IReadOnlyList<double> flows)
    {
        if (rate <= -1)
        {
            throw CalcException.Usage("The rate must be greater than −1 (−100%)");
        }
        double sum = 0;
        for (var t = 0; t < flows.Count; t++)
        {
            sum += flows[t] / Math.Pow(1 + rate, t);
        }
        return sum;
    }

    /// <summary>IRR by Newton's method with a bisection fallback.</summary>
    private static double Irr(IReadOnlyList<double> flows)
    {
        if (!flows.Any(f => f > 0) || !flows.Any(f => f < 0))
        {
            throw CalcException.Calculation("IRR needs at least one negative and one positive cash flow");
        }
        double F(double r) => Npv(r, flows);
        double D(double r)
        {
            double s = 0;
            for (var t = 0; t < flows.Count; t++)
            {
                s -= t * flows[t] / Math.Pow(1 + r, t + 1);
            }
            return s;
        }
        var rate = 0.1;
        for (var i = 0; i < 100; i++)
        {
            var fr = F(rate);
            var d = D(rate);
            if (!double.IsFinite(fr) || d == 0)
            {
                break;
            }
            var next = rate - fr / d;
            if (next <= -1 || !double.IsFinite(next))
            {
                break;
            }
            if (Math.Abs(next - rate) < 1e-12)
            {
                return next;
            }
            rate = next;
        }
        double lo = -0.9999, hi = 1;
        while (Math.Sign(F(lo)) == Math.Sign(F(hi)) && hi < 1e4)
        {
            hi *= 2;
        }
        if (Math.Sign(F(lo)) == Math.Sign(F(hi)))
        {
            throw CalcException.Calculation("IRR didn't converge for these cash flows");
        }
        for (var i = 0; i < 200; i++)
        {
            var mid = (lo + hi) / 2;
            if (Math.Sign(F(mid)) == Math.Sign(F(lo)))
            {
                lo = mid;
            }
            else
            {
                hi = mid;
            }
        }
        return (lo + hi) / 2;
    }

    public static IEnumerable<Operation> All() =>
    [
        new()
        {
            Name = "fv", Category = Category.Finance, Summary = "Future value of a present amount (plus an optional payment each period)",
            Details = $"fv = pv·(1+r)^n + pmt·((1+r)^n − 1)/r, with payments at the end of each period. Arguments are in the order pv, rate, periods, payment — not Excel's order. {Rates}",
            Params = [Num("pv"), Num("rate"), Num("periods"), Num("payment").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx fv 1000 0.05 10", "1628.89462677744"), ("calcx fv 0 0.07/12 360 500 -p 2", "609985.50")],
            Run = i =>
            {
                double pv = i.Args.D(0), r = i.Args.D(1), n = i.Args.D(2);
                var g = Growth(r, n);
                var annuity = i.Args.OptD(3) is { } pmt ? (r == 0 ? pmt * n : pmt * g / r) : 0;
                return pv * (1 + g) + annuity;
            },
        },
        new()
        {
            Name = "pv", Category = Category.Finance, Summary = "Present value of a future amount (discounting)",
            Details = Rates,
            Params = [Num("fv"), Num("rate"), Num("periods")], Stdin = StdinMode.None,
            Examples = [("calcx pv 1000 0.05 10 -p 2", "613.91")],
            // P·e^(−n·ln(1 + r)) directly: P / (1 + growth) overflowed in the denominator and gave 0, or NaN, long
            // before the value itself left the double range (R7-PU-5).
            Run = i => i.Args.D(0) * Math.Exp(-i.Args.D(2) * LogP1(i.Args.D(1))),
        },
        new()
        {
            Name = "pmt", Aliases = ["payment"], Category = Category.Finance, Summary = "Payment per period that repays a loan",
            Details = $"Payments at the end of each period. {Rates}",
            Params = [Num("principal"), Num("rate"), Num("periods")], Stdin = StdinMode.None,
            Examples = [("calcx pmt 250000 0.065/12 360 -p 2", "1580.17")],
            Run = i =>
            {
                double p = i.Args.D(0), r = i.Args.D(1), n = i.Args.D(2);
                if (n <= 0)
                {
                    throw CalcException.Usage("The number of periods must be positive");
                }
                if (r == 0)
                {
                    return p / n;
                }
                // P·r / (1 − (1 + r)^−n), the factor as −expm1(−n·ln(1 + r)): (1 + r)^n overflowed for long terms
                // and gave NaN (pmt 1000 0.01 100000 is 10; R6-PU-4).
                var lnGrowth = r > -1 ? Special.LogP1(r) : double.NaN;
                if (double.IsNaN(lnGrowth))
                {
                    throw CalcException.Usage("The rate must be greater than −1");
                }
                return p * r / -Special.ExpM1(-n * lnGrowth);
            },
        },
        new()
        {
            Name = "compound", Category = Category.Finance, Summary = "Amount after compound interest at an annual rate, compounded k times a year (default 1)",
            Params = [Num("principal"), Num("annualRate"), Num("years"), Num("timesPerYear").Opt()], Stdin = StdinMode.None,
            Examples = [("calcx compound 1000 0.05 10 12 -p 2", "1647.01")],
            Run = i =>
            {
                var k = i.Args.OptD(3) ?? 1;
                return k <= 0
                    ? throw CalcException.Usage("Compounding frequency must be positive")
                    : i.Args.D(0) * (1 + Growth(i.Args.D(1) / k, k * i.Args.D(2)));
            },
        },
        new()
        {
            Name = "apr", Category = Category.Finance, Summary = "Nominal annual rate from a periodic rate: rate × periods per year",
            Params = [Num("periodicRate"), Num("periodsPerYear")], Stdin = StdinMode.None,
            Examples = [("calcx apr 0.005 12", "0.06")],
            Run = i => i.Args.D(0) * i.Args.D(1),
        },
        new()
        {
            Name = "apy", Aliases = ["ear"], Category = Category.Finance, Summary = "Effective annual yield of a nominal rate compounded k times a year",
            Params = [Num("apr"), Num("timesPerYear")], Stdin = StdinMode.None,
            Examples = [("calcx apy 0.06 12", "0.0616778118644996")],
            Run = i => i.Args.D(1) <= 0
                ? throw CalcException.Usage("Compounding frequency must be positive")
                : Growth(i.Args.D(0) / i.Args.D(1), i.Args.D(1)),
        },
        new()
        {
            Name = "roi", Category = Category.Finance, Summary = "Return on investment, in percent",
            Params = [Num("cost"), Num("finalValue")], Stdin = StdinMode.None,
            Examples = [("calcx roi 1000 1500", "50")],
            Run = i => i.Args.D(0) == 0
                ? throw CalcException.Calculation("The cost cannot be zero")
                : (i.Args.D(1) - i.Args.D(0)) / Math.Abs(i.Args.D(0)) * 100,
        },
        new()
        {
            Name = "cagr", Category = Category.Finance, Summary = "Compound annual growth rate (a fraction, like the other rates)",
            Params = [Num("start"), Num("end"), Num("years")], Stdin = StdinMode.None,
            Examples = [("calcx cagr 10000 19500 5", "0.142896551411561")],
            Run = i =>
            {
                if (i.Args.D(0) <= 0 || i.Args.D(1) < 0)
                {
                    throw CalcException.Calculation("CAGR needs a positive start value and a non-negative end value");
                }
                return i.Args.D(2) <= 0
                    ? throw CalcException.Usage("The number of years must be positive")
                    : Math.Pow(i.Args.D(1) / i.Args.D(0), 1 / i.Args.D(2)) - 1;
            },
        },
        new()
        {
            Name = "npv", Category = Category.Finance, Summary = "Net present value of cash flows; the first flow is at time 0 (not discounted)",
            Details = "Unlike Excel's NPV(), the first cash flow is at time 0 — usually the (negative) investment. Piped cash flows: calcx npv 0.1 - < flows.txt",
            Params = [Num("rate"), Nums("cashflow")], Stdin = StdinMode.None,
            Examples = [("calcx npv 0.1 -1000 300 400 500 -p 2", "-21.04")],
            Run = i => Npv(i.Args.D(0), i.Args.Ds(1)),
        },
        new()
        {
            Name = "irr", Category = Category.Finance, Summary = "Internal rate of return: the rate at which the NPV of the cash flows is 0",
            Params = [Nums("cashflow", 2)], Stdin = StdinMode.List,
            Examples = [("calcx irr -1000 300 400 500", "0.0889633946933499")],
            Run = i => Irr(i.Args.Ds(0)),
        },
    ];
}
