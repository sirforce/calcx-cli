namespace CalcX.Core;

/// <summary>
/// Special functions and probability distributions, accurate to about 1e-14 relative (checked against SciPy in the
/// tests): gamma, incomplete gamma and beta, erf, and the normal, Student t and chi-square distributions.
/// </summary>
public static class Special
{
    private const double Eps = 1e-16;
    private const int MaxIterations = 10_000;

    // Lanczos approximation, g = 7, n = 9.
    private static readonly double[] Lanczos =
    [
        0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313, -176.61502916214059,
        12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6, 1.5056327351493116e-7,
    ];

    public static double LogGamma(double x)
    {
        if (x <= 0 && Math.Floor(x) == x)
        {
            return double.PositiveInfinity;
        }
        if (Math.Abs(x) < 1e-8)
        {
            return -Math.Log(Math.Abs(x)) - 0.5772156649015329 * x; // lnΓ(x) = −ln|x| − γx + O(x²); 5e-324 overflowed
        }
        if (x > 2.5e305)
        {
            throw CalcException.Calculation("The result is too large to represent (overflow)"); // x·ln x beyond 1.8e308
        }
        if (x < 0.5)
        {
            // Reflection: Γ(x)Γ(1−x) = π / sin(πx), with sin(πx) from x minus its nearest integer: sin(π·x) itself
            // lost the digits near −2 (lgamma(−1.9999999999999998) was 1.4% off; R6-PHARMA-8).
            var r = x - Math.Round(x);
            return Math.Log(Math.PI) - Math.Log(Math.Abs(Math.Sin(Math.PI * r))) - LogGamma(1 - x);
        }
        // Near its zeros at 1 and 2, lgamma from Lanczos has an absolute error of ~1e-15, which is all of it
        // (lgamma(1) gave -8.9e-16): use the series about 1 there, lnΓ(1 + ε) = −γε + Σ (−1)ᵏ ζ(k) εᵏ / k.
        if (x < 1.5)
        {
            return Polynomial(LogGammaNearOne, x - 1) * (x - 1);
        }
        if (x < 2.5)
        {
            return Polynomial(LogGammaNearOne, x - 2) * (x - 2) + LogP1(x - 2); // lnΓ(x) = lnΓ(x − 1) + ln(x − 1)
        }
        if (x < 3.5)
        {
            return Polynomial(LogGammaNearOne, x - 3) * (x - 3) + Math.Log((x - 1) * (x - 2));
        }
        x -= 1;
        var a = Lanczos[0];
        var t = x + 7.5;
        for (var i = 1; i < 9; i++)
        {
            a += Lanczos[i] / (x + i);
        }
        return 0.5 * Math.Log(2 * Math.PI) + (x + 0.5) * Math.Log(t) - t + Math.Log(a);
    }

    // −γ, then (−1)ᵏ ζ(k) / k for k = 2…60 (mpmath, 40 digits): the coefficients of lnΓ(1 + ε) / ε.
    private static readonly double[] LogGammaNearOne =
    [
        -0.5772156649015328606, 0.8224670334241132182, -0.4006856343865314285, 0.2705808084277845479,
        -0.2073855510286739853, 0.16955717699740819, -0.1440498967688461181, 0.1255096695247430424,
        -0.1113342658695646905, 0.1000994575127818085, -0.09095401714582904223, 0.08335384054610900402,
        -0.07693251641135219147, 0.07143294629536133606, -0.06666870588242046803, 0.06250095514121304074,
        -0.05882397865868458234, 0.0555557676274036111, -0.05263167937961666073, 0.05000004769810169364,
        -0.04761907033014222799, 0.04545455629320466944, -0.04347826605304025936, 0.04166666915034121047,
        -0.04000000119214014059, 0.03846153903467518571, -0.03703703731298932555, 0.03571428584733335803,
        -0.03448275868491930081, 0.03333333336437758108, -0.03225806453115041634, 0.03125000000727597448,
        -0.03030303030655804551, 0.02941176470759434473, -0.02857142857226011001, 0.02777777777818199783,
        -0.02702702702722367459, 0.02631578947377994683, -0.02564102564107228179, 0.02500000000002273737,
        -0.02439024390245011579, 0.02380952380952922318, -0.02325581395349101597, 0.02272727272727401917,
        -0.02222222222222285382, 0.02173913043478291763, -0.02127659574468100224, 0.02083333333333340735,
        -0.0204081632653061587, 0.02000000000000001776, -0.01960784313725491067, 0.01923076923076923504,
        -0.01886792452830188889, 0.01851851851851851955, -0.01818181818181818232, 0.01785714285714285739,
        -0.01754385964912280714, 0.01724137931034482765, -0.01694915254237288139, 0.01666666666666666668,
    ];

    public static double Gamma(double x)
    {
        if (x <= 0 && Math.Floor(x) == x)
        {
            throw CalcException.Calculation($"gamma is undefined at {Format.Shortest(x)} (a pole)");
        }
        if (Math.Floor(x) == x && x <= 171)
        {
            // Exact for integers: Γ(n) = (n−1)!
            double f = 1;
            for (var i = 2; i < x; i++)
            {
                f *= i;
            }
            return f;
        }
        if (x < 0.5)
        {
            return Math.PI / (Math.Sin(Math.PI * x) * Gamma(1 - x));
        }
        return Math.Exp(LogGamma(x));
    }

    /// <summary>Regularized lower incomplete gamma P(a, x).</summary>
    public static double GammaP(double a, double x)
    {
        if (x < 0 || a <= 0)
        {
            throw CalcException.Calculation("The incomplete gamma function needs a > 0 and x ≥ 0");
        }
        if (x == 0)
        {
            return 0;
        }
        if (a >= TemmeFrom)
        {
            return Temme(a, x, upper: false);
        }
        return x < a + 1 ? GammaSeries(a, x) : 1 - GammaContinuedFraction(a, x);
    }

    /// <summary>Regularized upper incomplete gamma Q(a, x) = 1 − P(a, x), accurate in the far tail.</summary>
    public static double GammaQ(double a, double x)
    {
        if (x < 0 || a <= 0)
        {
            throw CalcException.Calculation("The incomplete gamma function needs a > 0 and x ≥ 0");
        }
        if (x == 0)
        {
            return 1;
        }
        if (a >= TemmeFrom)
        {
            return Temme(a, x, upper: true);
        }
        return x < a + 1 ? 1 - GammaSeries(a, x) : GammaContinuedFraction(a, x);
    }

    // From a = 10⁴ Temme's expansion with three terms is accurate to ~1e-16, in constant time. The series and
    // continued fraction need ~√a terms there: at df 10¹⁵ that was 10⁸ terms a call, and they were cut off
    // early and wrong (pchisq(1e15, 1e15) gave 0.499996, R 0.5000000059; R5-SEC-2).
    private const double TemmeFrom = 1e4;

    /// <summary>
    /// Temme's uniform asymptotic expansion (DLMF 8.12): Q(a, x) = ½ erfc(η√(a/2)) + R, P(a, x) = ½ erfc(−η√(a/2)) − R,
    /// R = e^(−aη²/2)/√(2πa) · (c₀(η) + c₁(η)/a + c₂(η)/a²), where η²/2 = λ − 1 − ln λ, λ = x/a, sign(η) = sign(λ − 1).
    /// </summary>
    private static double Temme(double a, double x, bool upper)
    {
        var mu = (x - a) / a;
        var log1pMinusMu = Math.Abs(mu) < 0.5 ? Log1pMinusXSeries(mu) : LogP1(mu) - mu; // = −η²/2, computed without cancellation
        var eta = Math.Sign(mu) * Math.Sqrt(-2 * log1pMinusMu);
        double c0, c1, c2;
        if (Math.Abs(eta) <= 1)
        {
            // Near η = 0 the closed forms cancel (1/μ − 1/η); their Taylor series converge for |η| < 2√π.
            (c0, c1, c2) = (Polynomial(TemmeC0, eta), Polynomial(TemmeC1, eta), Polynomial(TemmeC2, eta));
        }
        else
        {
            c0 = 1 / mu - 1 / eta;
            c1 = 1 / Math.Pow(eta, 3) - 1 / Math.Pow(mu, 3) - 1 / (mu * mu) - 1 / (12 * mu);
            c2 = -3 / Math.Pow(eta, 5) + 3 / Math.Pow(mu, 5) + 5 / Math.Pow(mu, 4) + 25 / (12 * Math.Pow(mu, 3)) + 1 / (12 * mu * mu) + 1 / (288 * mu);
        }
        var r = Math.Exp(a * log1pMinusMu) / Math.Sqrt(2 * Math.PI * a) * (c0 + (c1 + c2 / a) / a);
        var z = eta * Math.Sqrt(a / 2);
        return upper ? Erfc(z) / 2 + r : Erfc(-z) / 2 - r;
    }

    private static double Polynomial(double[] coefficients, double x)
    {
        var sum = 0.0;
        for (var i = coefficients.Length - 1; i >= 0; i--)
        {
            sum = sum * x + coefficients[i];
        }
        return sum;
    }

    // Taylor coefficients of Temme's c₀, c₁, c₂ in η (lowest degree first), fitted at 60 digits with mpmath and
    // checked against the closed forms to 2e-16 on |η| ≤ 1. c₀ begins −1/3, 1/12, −2/135; c₁ −1/540; c₂ 25/6048.
    private static readonly double[] TemmeC0 =
    [
        -0.3333333333333333333, 0.08333333333333333333, -0.01481481481481481481, 0.001157407407407407407,
        0.0003527336860670194004, -0.0001787551440329218107, 0.00003919263178522437782, -2.185448510679992161e-6,
        -1.854062210715159967e-6, 8.296711340953085944e-7, -1.766595273682607166e-7, 6.707853543401572923e-9,
        1.026180978423968434e-8, -4.382036018453945172e-9, 9.147699582272326261e-10, -2.551419399167434194e-11,
        -5.830772134015574078e-11, 2.436194800768159524e-11, -5.027669235375495303e-12, 1.100439581264875774e-13,
        3.371762236231304859e-13, -1.39238953912124645e-13, 2.853507178218370593e-14, -5.137799606748929076e-16,
        -1.975462092849282183e-15, 8.097964286162259376e-16, -1.649962441964724027e-16, 2.664226637205510798e-18,
        1.152154854157041007e-17, -4.849769877147223973e-18, 1.054718621527368434e-18, 1.736995419447158678e-20,
        -9.865861032953021281e-20, 2.256209360040656929e-20,
    ];

    private static readonly double[] TemmeC1 =
    [
        -0.001851851851851851852, -0.003472222222222222222, 0.002645502645502645503, -0.0009902263374485596708,
        0.0002057613168724279835, -4.018775720164609054e-7, -0.00001809855033448997784, 7.649160916081110086e-6,
        -1.612090089456344495e-6, 4.647127802807411027e-9, 1.378633446915708203e-7, -5.752545603517676614e-8,
        1.195162859978834855e-8, -1.754324172202209876e-11, -1.00915437111673635e-9, 4.162792991969508642e-10,
        -8.563907003830412178e-11, 6.067210001439444665e-14, 7.162498298898675803e-12, -2.933186492905422564e-12,
        5.996710925901845475e-13, -2.170505867460871857e-16, -4.97857775376378293e-14, 2.029217836560098579e-14,
        -4.128369931699686201e-15, 1.514535613432762807e-19, 3.384411749221259221e-16, -1.37927708006583616e-16,
        2.973521313355367917e-17, -4.02453085509079514e-19, -2.987192477736149792e-18, 1.113215218838898454e-18,
        -2.368487627376693878e-20, -4.813271966467800264e-20,
    ];

    private static readonly double[] TemmeC2 =
    [
        0.004133597883597883598, -0.00268132716049382716, 0.0007716049382716049383, 2.009387860082304527e-6,
        -0.0001073665322636516052, 0.00005292344882912012542, -0.00001276063518861872771, 3.423578734096137771e-8,
        1.372195730906293339e-6, -6.298992138380054418e-7, 1.428061420606421888e-7, -2.047709842206407713e-10,
        -1.409252991086557765e-8, 6.228974084927854433e-9, -1.367048839673307387e-9, 9.428355836471387119e-13,
        1.287225240513162928e-10, -5.564595600625498422e-11, 1.197593538284044753e-11, -4.169351554470296201e-15,
        -1.094063641585653002e-12, 4.66224802101190667e-13, -9.905180736296304563e-14, 1.763235822348823407e-17,
        8.860288650067350759e-15, -3.73627509983868455e-15, 7.857368791158960399e-16, -1.421295257693263507e-18,
        -6.837493411059695193e-17, 2.981859566658209907e-17, -6.590278495682571834e-18, -3.059144053374049021e-19,
        7.29170556636441568e-19, -1.597401732912147358e-19,
    ];

    private static double GammaSeries(double a, double x)
    {
        var ap = a;
        var sum = 1 / a;
        var del = sum;
        var cap = MaxIterations + (int)Math.Min(1e8, 50 * Math.Sqrt(a));
        for (var n = 0; n < cap; n++)
        {
            ap++;
            del *= x / ap;
            sum += del;
            if (Math.Abs(del) < Math.Abs(sum) * Eps)
            {
                break;
            }
        }
        return sum * Math.Exp(LogGammaPrefactor(a, x));
    }

    /// <summary>
    /// ln(x^a e^(−x) / Γ(a)), without the cancellation of −x + a·ln x − lnΓ(a) at large a (terms near 10⁷ at
    /// a = 5×10⁶ left pchisq 4e-6 off). For large a it uses Stirling's series and a·(ln(1+t) − t), t = (x − a)/a.
    /// </summary>
    private static double LogGammaPrefactor(double a, double x)
    {
        if (a < 100)
        {
            return -x + a * Math.Log(x) - LogGamma(a + 1) + Math.Log(a);
        }
        var t = (x - a) / a;
        var log1pMinusT = Math.Abs(t) < 0.5 ? Log1pMinusXSeries(t) : LogP1(t) - t;
        // lnΓ(a) = (a − ½) ln a − a + ½ ln 2π + 1/(12a) − 1/(360a³) + …, so the prefactor is
        // a·(ln(1+t) − t) + ½ ln(a / 2π) − (1/(12a) − 1/(360a³) + 1/(1260a⁵)).
        var stirling = 1 / (12 * a) - 1 / (360 * a * a * a) + 1 / (1260 * Math.Pow(a, 5));
        return a * log1pMinusT + 0.5 * Math.Log(a / (2 * Math.PI)) - stirling;
    }

    /// <summary>ln(1 + t) − t for |t| &lt; ½: −t²/2 + t³/3 − t⁴/4 + …</summary>
    private static double Log1pMinusXSeries(double t)
    {
        double sum = 0, term = t; // term_k = (−1)^(k+1) t^k: −t², +t³, …
        for (var k = 2; k < 200; k++)
        {
            term *= -t;
            var add = term / k;
            sum += add;
            if (Math.Abs(add) < 1e-17 * Math.Abs(sum))
            {
                break;
            }
        }
        return sum;
    }

    private static double GammaContinuedFraction(double a, double x)
    {
        // Modified Lentz's method.
        const double tiny = 1e-300;
        var b = x + 1 - a;
        var c = 1 / tiny;
        var d = 1 / b;
        var h = d;
        var cap = MaxIterations + (int)Math.Min(1e8, 50 * Math.Sqrt(a));
        for (var i = 1; i < cap; i++)
        {
            var an = -i * (i - a);
            b += 2;
            d = an * d + b;
            d = Math.Abs(d) < tiny ? tiny : d;
            c = b + an / c;
            c = Math.Abs(c) < tiny ? tiny : c;
            d = 1 / d;
            var del = d * c;
            h *= del;
            if (Math.Abs(del - 1) < Eps)
            {
                break;
            }
        }
        return Math.Exp(LogGammaPrefactor(a, x)) * h;
    }

    public static double Erf(double x) => x < 0 ? -Erf(-x) : x == 0 ? 0 : x < 0.5 ? ErfSeries(x) : GammaP(0.5, x * x);

    /// <summary>
    /// erf x = 2/√π · Σ (−1)ⁿ x^(2n+1) / (n! (2n + 1)) for small x. Through P(½, x²), x² underflowed below 1e-154
    /// (erf(1e-300) gave 0; R5-PHARMA-2).
    /// </summary>
    private static double ErfSeries(double x)
    {
        double sum = x, term = x, x2 = x * x;
        for (var n = 1; n < 40; n++)
        {
            term *= -x2 / n;
            var add = term / (2 * n + 1);
            sum += add;
            if (Math.Abs(add) < 1e-17 * Math.Abs(sum))
            {
                break;
            }
        }
        return 2 / Math.Sqrt(Math.PI) * sum;
    }

    public static double Erfc(double x) => x < 0 ? 2 - Erfc(-x) : x >= 1 ? ErfcTail(x) : GammaQ(0.5, x * x);

    /// <summary>
    /// erfc x for x ≥ 1 by its continued fraction, e^(−x²)/√π / (x + ½/(x + 1/(x + (3/2)/(x + …)))), with e^(−x²)
    /// split as e^(−h²)·e^(−(x − h)(x + h)) for a short h, so h² is exact: the rounding of x² alone cost x²·1e-16
    /// (1e-13 at erfc(23)).
    /// </summary>
    private static double ErfcTail(double x)
    {
        if (x > 27.3)
        {
            return 0; // below the smallest double
        }
        const double tiny = 1e-300;
        double f = x, c = x, d = 0;
        for (var n = 1; n < 5000; n++)
        {
            var an = n / 2.0;
            d = x + an * d;
            d = Math.Abs(d) < tiny ? tiny : 1 / d;
            c = x + an / c;
            c = Math.Abs(c) < tiny ? tiny : c;
            var delta = c * d;
            f *= delta;
            if (Math.Abs(delta - 1) < 1e-16)
            {
                break;
            }
        }
        var h = Math.Round(x * 1048576) / 1048576; // 25 significant bits at most, so h·h is exact
        return Math.Exp(-h * h) * Math.Exp(-(x - h) * (x + h)) / (Math.Sqrt(Math.PI) * f);
    }

    /// <summary>Regularized incomplete beta I_x(a, b).</summary>
    public static double BetaRegularized(double x, double a, double b)
    {
        if (x <= 0)
        {
            return 0;
        }
        if (x >= 1)
        {
            return 1;
        }
        var front = Math.Exp(LogGamma(a + b) - LogGamma(a) - LogGamma(b) + a * Math.Log(x) + b * Math.Log(1 - x));
        return x < (a + 1) / (a + b + 2)
            ? front * BetaContinuedFraction(x, a, b) / a
            : 1 - front * BetaContinuedFraction(1 - x, b, a) / b;
    }

    private static double BetaContinuedFraction(double x, double a, double b)
    {
        const double tiny = 1e-300;
        double qab = a + b, qap = a + 1, qam = a - 1;
        var c = 1.0;
        var d = 1 - qab * x / qap;
        d = Math.Abs(d) < tiny ? tiny : d;
        d = 1 / d;
        var h = d;
        for (var m = 1; m < MaxIterations; m++)
        {
            var m2 = 2 * m;
            var aa = m * (b - m) * x / ((qam + m2) * (a + m2));
            d = 1 + aa * d;
            d = Math.Abs(d) < tiny ? tiny : d;
            c = 1 + aa / c;
            c = Math.Abs(c) < tiny ? tiny : c;
            d = 1 / d;
            h *= d * c;
            aa = -(a + m) * (qab + m) * x / ((a + m2) * (qap + m2));
            d = 1 + aa * d;
            d = Math.Abs(d) < tiny ? tiny : d;
            c = 1 + aa / c;
            c = Math.Abs(c) < tiny ? tiny : c;
            d = 1 / d;
            var del = d * c;
            h *= del;
            if (Math.Abs(del - 1) < Eps)
            {
                break;
            }
        }
        return h;
    }

    // ------------------------------------------------------------ distributions

    /// <summary>Standard normal CDF Φ(z).</summary>
    public static double NormalCdf(double z) => 0.5 * Erfc(-z / Math.Sqrt(2));

    /// <summary>Standard normal quantile Φ⁻¹(p): Acklam's approximation refined by Halley steps.</summary>
    public static double NormalQuantile(double p)
    {
        CheckProbability(p, "qnorm");
        Unbounded(p, "qnorm", lowerUnbounded: true);
        double[] a = [-3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02, -3.066479806614716e+01, 2.506628277459239e+00];
        double[] b = [-5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01, -1.328068155288572e+01];
        double[] c = [-7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00, -2.549732539343734e+00, 4.374664141464968e+00, 2.938163982698783e+00];
        double[] d = [7.784695709041462e-03, 3.224671290700398e-01, 2.445134137142996e+00, 3.754408661907416e+00];
        const double low = 0.02425;
        double x;
        if (p < low)
        {
            var q = Math.Sqrt(-2 * Math.Log(p));
            x = (((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
        }
        else if (p <= 1 - low)
        {
            var q = p - 0.5;
            var r = q * q;
            x = (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q / (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
        }
        else
        {
            var q = Math.Sqrt(-2 * Math.Log(1 - p));
            x = -(((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
        }
        for (var i = 0; i < 3; i++)
        {
            // Halley refinement against the accurate CDF; the tail form keeps precision for small p.
            // Φ(x) − p, computed from whichever tail keeps its digits.
            var e = p < 0.5 ? NormalCdf(x) - p : (1 - p) - 0.5 * Erfc(x / Math.Sqrt(2));
            var u = e * Math.Sqrt(2 * Math.PI) * Math.Exp(x * x / 2);
            x -= u / (1 + x * u / 2);
        }
        return x;
    }

    /// <summary>Student t CDF with df degrees of freedom.</summary>
    public static double StudentTCdf(double t, double df)
    {
        CheckDegrees(df, "pt");
        if (double.IsInfinity(t))
        {
            return t > 0 ? 1 : 0;
        }
        // Very large df goes to Hill's expansion in StudentTTail, where the beta continued fraction loses digits
        // (pt(1.96, 1e10) was off by 1e-8).
        var tail = StudentTTail(t, df);
        return t > 0 ? 1 - tail : tail;
    }

    /// <summary>
    /// P(T ≤ −|t|): the tail, computed without cancellation. Near 0 (t² &lt; df) from the complementary beta,
    /// 1/2 − I(t²/(df + t²); 1/2, df/2)/2, which keeps pt(1e-8, 10) − 0.5 (the beta near 1 lost it). Far out, where
    /// t² overflows (df &lt; 1 has quantiles past 1e154), from the beta's leading term in logs.
    /// </summary>
    private const double HillFrom = 1e4;

    private static double StudentTTail(double t, double df)
    {
        // From df 10⁴ (it was 4×10⁵): within 2.5e-13 of mpmath there, deep tails included, where the beta continued
        // fraction was off by up to 1.5e-9 at df 4×10⁵ (R6-PHARMA-3).
        if (df >= HillFrom) // (at exactly 10⁴ too: it fell to the old path, 2.3e-12 off; R7-PHARMA-3)
        {
            // Hill's expansion (ACM Algorithm 395): the tail is Φ(−z) with z a corrected √((df − ½) ln(1 + t²/df)).
            // Its omitted terms are O(z¹¹/df³), so it holds deep into the tail, where the plain normal approximation
            // was off by 4e-6 at pt(−21.28, 1e6) = 1e-100 (R5-PHARMA-6).
            var a = df - 0.5;
            var b = 48 * a * a;
            var y = a * LogP1(t * t / df);
            // Where t²/df underflows (qt(0.5 + 1e-16, 1e300)), the tail is normal: z = |t|·√(a/df) (R6-SEC-6).
            var z = y > 0
                ? (((((-0.4 * y - 3.3) * y - 24) * y - 85.5) / (0.8 * y * y + 100 + b) + y + 3) / b + 1) * Math.Sqrt(y)
                : Math.Abs(t) * Math.Sqrt(a / df);
            return NormalCdf(-z);
        }
        var u = Math.Abs(t) / Math.Sqrt(df); // t² / df = u²
        var x = 1 / (1 + u * u); // df / (df + t²)
        if (u < 1)
        {
            // Near the centre the complementary beta keeps 0.5 − tail; but where the tail itself is small (large
            // df: pt(-8.93, 1000) = 1e-18) subtracting from 0.5 would cancel it, so use the direct form there.
            var direct = 0.5 * BetaRegularized(x, df / 2, 0.5);
            return direct > 0.05 ? 0.5 - 0.5 * BetaRegularized(u * u / (1 + u * u), 0.5, df / 2) : direct;
        }
        if (x < 1e-10 || double.IsInfinity(u * u))
        {
            // I_x(a, b) ≈ x^a / (a·B(a, b)) for small x (relative error O(x)), with a = df/2, b = 1/2 and ln x ≈ −2 ln u.
            // The continued fraction loses accuracy here for tiny a (df = 0.01).
            var a = df / 2;
            var logB = LogGamma(a) + LogGamma(0.5) - LogGamma(a + 0.5);
            return 0.5 * Math.Exp(-2 * a * Math.Log(u) - Math.Log(a) - logB);
        }
        return 0.5 * BetaRegularized(x, df / 2, 0.5);
    }

    private static double StudentTDensity(double t, double df)
    {
        var u = Math.Abs(t) / Math.Sqrt(df);
        var log1pU2 = u > 1e150 ? 2 * Math.Log(u) : LogP1(u * u); // ln(1 + t²/df) without overflow
        return Math.Exp(LogGamma((df + 1) / 2) - LogGamma(df / 2) - 0.5 * Math.Log(df * Math.PI) - (df + 1) / 2 * log1pU2);
    }

    public static double StudentTQuantile(double p, double df)
    {
        CheckProbability(p, "qt");
        CheckDegrees(df, "qt");
        Unbounded(p, "qt", lowerUnbounded: true);
        if (p == 0.5)
        {
            return 0;
        }
        // Solve in the lower tail, where the probability keeps its digits: qt(p) = −qt(1 − p), and 1 − p is exact
        // for p > 0.5.
        var q = Math.Min(p, 1 - p);
        double t;
        if (df == 1)
        {
            t = -1 / Math.Tan(Math.PI * q); // Cauchy, exactly
        }
        else if (df == 2)
        {
            t = -(1 - 2 * q) / Math.Sqrt(2 * q * (1 - q));
        }
        else
        {
            // Start from the normal quantile, or for a far tail from the t tail's power law
            // P(T ≤ −t) ≈ df^(df/2 − 1/2) t^(−df) / (B(df/2, 1/2) ...), then Newton on the tail.
            var normal = NormalQuantile(q);
            var logB = LogGamma(df / 2) + LogGamma(0.5) - LogGamma((df + 1) / 2);
            var logPower = (Math.Log(df) * (df - 1) / 2 - Math.Log(q) - Math.Log(df) - logB) / df + 0.5 * Math.Log(df) - (df - 1) / (2 * df) * Math.Log(df);
            if (logPower > 709.79)
            {
                // The tail's power law is exact this far out, and it puts |t| beyond the largest double. Finding the
                // root would stop at a capped, wrong value (qt(0.001, 0.005) gave −1.27e307; R gives −Inf).
                throw CalcException.Calculation("The result is too large to represent (overflow)");
            }
            var power = -Math.Exp(logPower);
            var guess = q < 1e-6 && double.IsFinite(power) && power < normal ? power : normal;
            if (q > 0.25 && df <= HillFrom)
            {
                // Near the median, solve for the central mass P(0 ≤ T ≤ |t|) = 0.5 − q, which is exact for these q,
                // instead of tail − q, which loses digits to cancellation (qt(0.499999999, 10)). The mass comes
                // from the complementary beta near 0 and from the tail far out (df = 0.01 puts qt(0.3) at 7.7e20,
                // where the complementary beta's argument rounds to 1).
                var d = 0.5 - q;
                double Central(double v)
                {
                    var u = v / Math.Sqrt(df);
                    return u < 1 ? 0.5 * BetaRegularized(u * u / (1 + u * u), 0.5, df / 2) : 0.5 - StudentTTail(v, df);
                }
                t = -Invert(Central, d, -guess, v => StudentTDensity(v, df), increasing: true, lowerBound: 0);
            }
            else
            {
                t = Invert(x => StudentTTail(x, df), q, guess, x => StudentTDensity(x, df), increasing: true, upperBound: 0);
            }
        }
        return p < 0.5 ? t : -t;
    }

    public static double ChiSquareCdf(double x, double df)
    {
        CheckDegrees(df, "pchisq");
        return x <= 0 ? 0 : GammaP(df / 2, x / 2);
    }

    private static double ChiSquareDensity(double x, double df) =>
        x <= 0 ? 0 : Math.Exp((df / 2 - 1) * Math.Log(x) - x / 2 - df / 2 * Math.Log(2) - LogGamma(df / 2));

    public static double ChiSquareQuantile(double p, double df)
    {
        CheckProbability(p, "qchisq");
        CheckDegrees(df, "qchisq");
        if (p == 0)
        {
            return 0;
        }
        Unbounded(p, "qchisq", lowerUnbounded: false);
        var a = df / 2;
        // (Above df 10⁷ this used Wilson–Hilferty, off by 3.5e-4 in p at qchisq(1e-300, 1e8). Temme's expansion
        // makes the incomplete gamma fast at any df, so the quantile is solved exactly there too; R6-PHARMA-5.)
        // Starting point: for small p, the series P(a, y) ≈ y^a / Γ(a + 1) (qchisq(1e-10, 0.5) = 1.35e-40);
        // otherwise Wilson–Hilferty.
        var z = NormalQuantile(p);
        var wilson = df * Math.Pow(Math.Max(1e-6, 1 - 2 / (9 * df) + z * Math.Sqrt(2 / (9 * df))), 3);
        var series = 2 * Math.Exp((Math.Log(p) + LogGamma(a + 1)) / a);
        var guess = p < 0.5 && series < wilson ? series : wilson;
        // Above the median, solve the upper tail Q(a, x/2) = 1 − p, which keeps its digits as p → 1.
        return p <= 0.5
            ? Invert(x => GammaP(a, x / 2), p, guess, x => ChiSquareDensity(x, df), increasing: true, lowerBound: 0)
            : Invert(x => GammaQ(a, x / 2), 1 - p, guess, x => ChiSquareDensity(x, df), increasing: false, lowerBound: 0);
    }

    /// <summary>
    /// Solves f(x) = target for a monotone f (a CDF, or a survival function when not increasing): Newton's method
    /// with a relative stopping test (an absolute one stopped qchisq at 6e-16), falling back to bisection.
    /// </summary>
    private static double Invert(Func<double, double> f, double target, double guess, Func<double, double> density, bool increasing,
        double lowerBound = double.NegativeInfinity, double upperBound = double.PositiveInfinity)
    {
        var sign = increasing ? 1 : -1;
        var x = guess;
        for (var i = 0; i < 100; i++)
        {
            var e = f(x) - target;
            var d = sign * density(x);
            if (!(Math.Abs(d) > 0) || !double.IsFinite(d) || !double.IsFinite(e))
            {
                break;
            }
            var next = x - e / d;
            if (next <= lowerBound)
            {
                next = (x + lowerBound) / 2 is var mid && mid > lowerBound ? mid : x / 2;
            }
            if (next >= upperBound)
            {
                next = (x + upperBound) / 2;
            }
            if (Math.Abs(next - x) <= 4e-16 * Math.Abs(next) || next == x)
            {
                return next;
            }
            x = next;
        }
        // Bracket and bisect (in a relative sense, so tiny and huge roots both converge).
        double lo = double.IsFinite(lowerBound) ? lowerBound : -1, hi = double.IsFinite(upperBound) ? upperBound : 1;
        bool Below(double v) => increasing ? f(v) < target : f(v) > target;
        while (!double.IsFinite(lowerBound) && !Below(lo))
        {
            lo *= 2;
        }
        while (!double.IsFinite(upperBound) && Below(hi))
        {
            hi *= 2;
        }
        for (var i = 0; i < 2200 && hi - lo > 4e-16 * Math.Max(Math.Abs(lo), Math.Abs(hi)); i++)
        {
            var mid = lo > 0 && hi / lo > 4 ? Math.Sqrt(lo * hi) : hi < 0 && lo / hi > 4 ? -Math.Sqrt(lo * hi) : (lo + hi) / 2;
            if (mid == lo || mid == hi)
            {
                break;
            }
            if (Below(mid))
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

    /// <summary>q(0) or q(1) is an infinity: say so rather than report an overflow.</summary>
    private static void Unbounded(double p, string fn, bool lowerUnbounded)
    {
        if (p == 1 || (p == 0 && lowerUnbounded))
        {
            throw CalcException.Calculation($"{fn}({Format.Shortest(p)}) is {(p == 0 ? "−" : "+")}infinity: the distribution has no {(p == 0 ? "lower" : "upper")} bound");
        }
    }

    private static void CheckProbability(double p, string fn)
    {
        if (!(p >= 0 && p <= 1))
        {
            throw CalcException.Calculation($"{fn}: the probability must be between 0 and 1, got {Format.Shortest(p)}");
        }
    }

    private static void CheckDegrees(double df, string fn)
    {
        if (!(df > 0))
        {
            throw CalcException.Calculation($"{fn}: degrees of freedom must be positive, got {Format.Shortest(df)}");
        }
    }

    /// <summary>e^x − 1 without cancellation for small x (Kahan's method).</summary>
    public static double ExpM1(double x)
    {
        var u = Math.Exp(x);
        if (u == 1)
        {
            return x;
        }
        var um1 = u - 1;
        return um1 == -1 ? -1 : double.IsInfinity(u) ? u : um1 * x / Math.Log(u);
    }

    /// <summary>ln(1 + x) without cancellation for small x (Goldberg's method).</summary>
    public static double LogP1(double x)
    {
        var u = 1 + x;
        return u == 1 ? x : Math.Log(u) * x / (u - 1);
    }
}
