using System.Globalization;
using System.Numerics;
using System.Text;

namespace CalcX.Core;

/// <summary>
/// Exact integer arithmetic: number theory and combinatorics. Every loop here is bounded by <see cref="Limits"/>,
/// so arbitrary input can't hang calcx.
/// </summary>
public static class Integers
{
    public static BigInteger Gcd(BigInteger a, BigInteger b) => BigInteger.GreatestCommonDivisor(a, b);

    public static BigInteger Lcm(BigInteger a, BigInteger b) =>
        a.IsZero || b.IsZero ? BigInteger.Zero : BigInteger.Abs(a / Gcd(a, b) * b);

    /// <summary>Euclidean remainder: always in [0, |m|).</summary>
    public static BigInteger Mod(BigInteger a, BigInteger m)
    {
        var r = a % m;
        return r.Sign < 0 ? r + BigInteger.Abs(m) : r;
    }

    /// <summary>Largest modulus and exponent for modpow: RSA-16384 sizes, a few seconds at worst.</summary>
    public const int MaxModPowBits = 16_384;

    public static BigInteger ModPow(BigInteger b, BigInteger e, BigInteger m)
    {
        if (m.IsZero)
        {
            throw CalcException.Calculation("The modulus cannot be zero");
        }
        if (BigInteger.Abs(m).GetBitLength() > MaxModPowBits || BigInteger.Abs(e).GetBitLength() > MaxModPowBits)
        {
            throw CalcException.Limit($"modpow is limited to a modulus and exponent below 2^{MaxModPowBits}");
        }
        if (e.Sign < 0)
        {
            b = ModInverse(b, m);
            e = -e;
        }
        var am = BigInteger.Abs(m);
        return am.IsOne ? BigInteger.Zero : BigInteger.ModPow(Mod(b, am), e, am);
    }

    /// <summary>Returns (g, x, y) with a·x + b·y = g = gcd(a, b). Iterative, so huge inputs can't overflow the stack.</summary>
    public static (BigInteger G, BigInteger X, BigInteger Y) ExtendedGcd(BigInteger a, BigInteger b)
    {
        BigInteger oldR = a, r = b, oldS = 1, s = 0, oldT = 0, t = 1;
        while (!r.IsZero)
        {
            var q = BigInteger.Divide(oldR, r);
            (oldR, r) = (r, oldR - q * r);
            (oldS, s) = (s, oldS - q * s);
            (oldT, t) = (t, oldT - q * t);
        }
        return oldR.Sign < 0 ? (-oldR, -oldS, -oldT) : (oldR, oldS, oldT);
    }

    public static BigInteger ModInverse(BigInteger a, BigInteger m)
    {
        if (m.IsZero)
        {
            throw CalcException.Calculation("The modulus cannot be zero");
        }
        var am = BigInteger.Abs(m);
        if (am.IsOne)
        {
            return BigInteger.Zero;
        }
        var (g, x, _) = ExtendedGcd(Mod(a, am), am);
        if (!g.IsOne)
        {
            throw CalcException.Calculation($"{a} has no inverse modulo {m} (they share the factor {g})");
        }
        return Mod(x, am);
    }

    /// <summary>Solves x ≡ aᵢ (mod mᵢ). Moduli need not be coprime; returns (x, lcm) or throws if inconsistent.</summary>
    public static (BigInteger X, BigInteger M) ChineseRemainder(IReadOnlyList<(BigInteger A, BigInteger M)> pairs)
    {
        BigInteger x = 0, m = 1;
        foreach (var (a, mi0) in pairs)
        {
            if (mi0.IsZero)
            {
                throw CalcException.Calculation("A modulus cannot be zero");
            }
            var mi = BigInteger.Abs(mi0);
            var (g, p, _) = ExtendedGcd(m, mi);
            var diff = Mod(a, mi) - Mod(x, mi);
            if (!(diff % g).IsZero)
            {
                throw CalcException.Calculation("The congruences have no common solution");
            }
            var l = m / g * mi;
            x = Mod(x + m * Mod(diff / g * p, mi / g), l);
            m = l;
        }
        return (x, m);
    }

    // ------------------------------------------------------------ primes

    private static readonly int[] SmallPrimes = BuildSmallPrimes(10_000);

    private static int[] BuildSmallPrimes(int limit)
    {
        var composite = new bool[limit];
        var primes = new List<int>();
        for (var i = 2; i < limit; i++)
        {
            if (composite[i])
            {
                continue;
            }
            primes.Add(i);
            for (var j = i * i; j < limit; j += i)
            {
                composite[j] = true;
            }
        }
        return [.. primes];
    }

    /// <summary>Miller–Rabin bases that are deterministic for every n &lt; 3.317 × 10^24.</summary>
    private static readonly int[] MillerRabinBases = [2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37, 41];

    /// <summary>
    /// Primality. Exact for n &lt; 3.3 × 10^24 (deterministic Miller–Rabin); beyond that a strong probable-prime
    /// test with 13 bases.
    /// </summary>
    public static bool IsPrime(BigInteger n)
    {
        if (n.GetBitLength() > MaxPrimeSearchBits)
        {
            throw CalcException.Limit($"Primality testing is limited to numbers below 2^{MaxPrimeSearchBits}");
        }
        if (n < 2)
        {
            return false;
        }
        foreach (var p in SmallPrimes.AsSpan(0, 25))
        {
            if (n == p)
            {
                return true;
            }
            if ((n % p).IsZero)
            {
                return false;
            }
        }
        var d = n - 1;
        var s = 0;
        while (d.IsEven)
        {
            d >>= 1;
            s++;
        }
        foreach (var a in MillerRabinBases)
        {
            var x = BigInteger.ModPow(a, d, n);
            if (x.IsOne || x == n - 1)
            {
                continue;
            }
            var composite = true;
            for (var r = 1; r < s && composite; r++)
            {
                x = x * x % n;
                if (x == n - 1)
                {
                    composite = false;
                }
            }
            if (composite)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Largest size for primality and factoring: a 4096-bit primality test takes about a second.</summary>
    public const int MaxPrimeSearchBits = 4096;

    public static BigInteger NextPrime(BigInteger n)
    {
        if (n < 2)
        {
            return 2;
        }
        var c = n + 1;
        if (c != 2 && c.IsEven)
        {
            c++;
        }
        return Search(c, 2);
    }

    public static BigInteger PrevPrime(BigInteger n)
    {
        if (n <= 2)
        {
            throw CalcException.Calculation($"There is no prime below {n}");
        }
        if (n == 3)
        {
            return 2;
        }
        var c = n - 1;
        if (c.IsEven)
        {
            c--;
        }
        return Search(c, -2);
    }

    /// <summary>Largest size for nextprime and prevprime: each candidate that survives the sieve costs a 2048-bit test.</summary>
    public const int MaxNextPrimeBits = 2048;

    /// <summary>
    /// The first prime from c (odd) in steps of ±2. Candidates with a factor below 10,000 are skipped by tracking
    /// their residues, so only about one in twelve needs a Miller–Rabin test; the number of candidates is capped
    /// (prime gaps near 2^2048 average about 1,400).
    /// </summary>
    private static BigInteger Search(BigInteger c, int step)
    {
        if (c.GetBitLength() > MaxNextPrimeBits)
        {
            throw CalcException.Limit($"nextprime and prevprime are limited to numbers below 2^{MaxNextPrimeBits}");
        }
        if (c < 1_000_000)
        {
            while (!IsPrime(c))
            {
                c += step;
            }
            return c;
        }
        var residues = new int[SmallPrimes.Length];
        for (var i = 0; i < SmallPrimes.Length; i++)
        {
            residues[i] = (int)Mod(c, SmallPrimes[i]);
        }
        const int maxCandidates = 200_000;
        for (var k = 0; k < maxCandidates; k++, c += step)
        {
            var sieved = false;
            for (var i = 0; i < residues.Length; i++)
            {
                if (residues[i] == 0)
                {
                    sieved = true;
                }
                var p = SmallPrimes[i];
                var r = residues[i] + step;
                residues[i] = r >= p ? r - p : r < 0 ? r + p : r;
            }
            if (!sieved && IsPrime(c))
            {
                return c;
            }
        }
        throw CalcException.Limit($"No prime within {maxCandidates:N0} odd numbers");
    }

    /// <summary>
    /// Pollard–Brent iterations allowed for one whole factorisation: enough for any number whose second-largest
    /// prime factor is below ~10^12, in about a second at worst.
    /// </summary>
    private const int RhoBudget = 1_000_000;

    private static BigInteger? PollardBrent(BigInteger n, BigInteger c, ref int budget)
    {
        BigInteger y = 2, q = 1, g = 1, x = 2, ys = 2;
        var r = 1;
        // A step's cost grows with the square of n's size: a 4096-bit step costs about 256 small ones.
        var cost = Math.Max(1, (int)Math.Pow(n.GetBitLength() / 256.0, 2));
        static bool Charge(ref int budget, int steps, int cost)
        {
            budget -= steps * cost;
            return budget > 0;
        }
        const int m = 128;
        do
        {
            x = y;
            if (!Charge(ref budget, r, cost))
            {
                return null;
            }
            for (var i = 0; i < r; i++)
            {
                y = (y * y + c) % n;
            }
            var k = 0;
            while (k < r && g.IsOne)
            {
                ys = y;
                var lim = Math.Min(m, r - k);
                for (var i = 0; i < lim; i++)
                {
                    y = (y * y + c) % n;
                    q = q * BigInteger.Abs(x - y) % n;
                }
                g = BigInteger.GreatestCommonDivisor(q, n);
                k += m;
                if (!Charge(ref budget, lim, cost))
                {
                    return null;
                }
            }
            r *= 2;
        }
        while (g.IsOne);
        if (g == n)
        {
            do
            {
                if (!Charge(ref budget, 1, cost))
                {
                    return null;
                }
                ys = (ys * ys + c) % n;
                g = BigInteger.GreatestCommonDivisor(BigInteger.Abs(x - ys), n);
            }
            while (g.IsOne);
        }
        return g == n ? null : g;
    }

    /// <summary>Prime factorisation in ascending order, with multiplicity.</summary>
    public static List<BigInteger> Factorize(BigInteger n)
    {
        if (n < 1)
        {
            throw CalcException.Usage("Only positive integers can be factored");
        }
        if (n.GetBitLength() > MaxPrimeSearchBits)
        {
            throw CalcException.Limit($"Factoring is limited to numbers below 2^{MaxPrimeSearchBits}");
        }
        var factors = new List<BigInteger>();
        foreach (var p in SmallPrimes)
        {
            if ((BigInteger)p * p > n)
            {
                break;
            }
            while ((n % p).IsZero)
            {
                factors.Add(p);
                n /= p;
            }
        }
        var stack = new Stack<BigInteger>();
        if (n > 1)
        {
            stack.Push(n);
        }
        var budget = RhoBudget;
        while (stack.Count > 0)
        {
            var m = stack.Pop();
            if (IsPrime(m))
            {
                factors.Add(m);
                continue;
            }
            BigInteger? d = null;
            for (var c = 1; c < 20 && d is null && budget > 0; c++)
            {
                d = PollardBrent(m, c, ref budget);
            }
            if (d is not { } divisor)
            {
                throw CalcException.Limit($"Couldn't factor {Format.Elide(m.ToString(CultureInfo.InvariantCulture))} in reasonable time (it has two or more very large prime factors)");
            }
            stack.Push(divisor);
            stack.Push(m / divisor);
        }
        factors.Sort();
        return factors;
    }

    public static BigInteger Totient(BigInteger n)
    {
        if (n < 1)
        {
            throw CalcException.Usage("The totient is defined for positive integers");
        }
        var result = n;
        foreach (var p in Factorize(n).Distinct())
        {
            result = result / p * (p - 1);
        }
        return result;
    }

    // ------------------------------------------------------------ combinatorics

    /// <summary>Number of decimal digits (log10, so small bases aren't overestimated).</summary>
    public static double Digits(BigInteger n) => n.IsZero ? 1 : Math.Floor(BigInteger.Log10(BigInteger.Abs(n))) + 1;

    private static BigInteger CheckDigits(BigInteger n)
    {
        if (Digits(n) > Limits.IntegerDigits)
        {
            throw CalcException.Limit($"The result has more than {Limits.Show(Limits.IntegerDigits)} digits");
        }
        return n;
    }

    public static BigInteger Factorial(long n)
    {
        if (n > Limits.Factorial)
        {
            throw CalcException.Limit($"Factorials are limited to n ≤ {Limits.Show(Limits.Factorial)}");
        }
        BigInteger result = 1;
        for (var i = 2; i <= n; i++)
        {
            result *= i;
        }
        return result;
    }

    /// <summary>F(n) by fast doubling: O(log n) multiplications. F(−n) = (−1)^(n+1)·F(n).</summary>
    public static BigInteger Fibonacci(long n)
    {
        if (Math.Abs(n) > Limits.Fibonacci)
        {
            throw CalcException.Limit($"Fibonacci numbers are limited to |n| ≤ {Limits.Show(Limits.Fibonacci)}");
        }
        var k = Math.Abs(n);
        BigInteger a = 0, b = 1; // F(i), F(i+1)
        for (var bit = 62; bit >= 0; bit--)
        {
            var c = a * (2 * b - a);
            var d = a * a + b * b;
            (a, b) = (c, d);
            if (((k >> bit) & 1) == 1)
            {
                (a, b) = (b, a + b);
            }
        }
        return n < 0 && k % 2 == 0 ? -a : a;
    }

    public static BigInteger Binomial(long n, long k)
    {
        if (k < 0 || k > n)
        {
            return 0;
        }
        k = Math.Min(k, n - k);
        BigInteger r = 1;
        for (long i = 1; i <= k; i++)
        {
            r = r * (n - k + i) / i;
            if (i % 256 == 0)
            {
                CheckDigits(r);
            }
        }
        return CheckDigits(r);
    }

    public static BigInteger Permutations(long n, long k)
    {
        if (k < 0 || k > n)
        {
            return 0;
        }
        BigInteger r = 1;
        for (long i = 0; i < k; i++)
        {
            r *= n - i;
            if (i % 256 == 0)
            {
                CheckDigits(r);
            }
        }
        return CheckDigits(r);
    }

    /// <summary>Integer power with a size check, so 10^10^6 fails fast instead of eating memory.</summary>
    public static BigInteger Pow(BigInteger b, BigInteger e)
    {
        if (e.Sign < 0)
        {
            throw CalcException.Usage("The exponent must be non-negative for exact integer powers");
        }
        if (e.IsZero)
        {
            return 1;
        }
        var ab = BigInteger.Abs(b);
        if (ab <= 1)
        {
            return b == -1 ? (e.IsEven ? 1 : -1) : b;
        }
        if ((double)e * BigInteger.Log10(ab) > Limits.IntegerDigits)
        {
            throw CalcException.Limit($"The result has more than {Limits.Show(Limits.IntegerDigits)} digits");
        }
        return BigInteger.Pow(b, (int)e);
    }

    private const string DigitChars = "0123456789abcdefghijklmnopqrstuvwxyz";

    /// <summary>Digits of a non-negative integer in base 2–36 (lower case).</summary>
    public static string ToBase(BigInteger n, int radix)
    {
        if (radix == 10)
        {
            return n.ToString(CultureInfo.InvariantCulture);
        }
        if (n.IsZero)
        {
            return "0";
        }
        // Peel off chunks of digits with one big division each, then convert the small chunks.
        var chunkDigits = (int)Math.Floor(62 / Math.Log2(radix));
        var chunk = BigInteger.Pow(radix, chunkDigits);
        var parts = new List<long>();
        while (!n.IsZero)
        {
            parts.Add((long)(n % chunk));
            n /= chunk;
        }
        var sb = new StringBuilder();
        for (var i = parts.Count - 1; i >= 0; i--)
        {
            var piece = new StringBuilder();
            var v = parts[i];
            do
            {
                piece.Insert(0, DigitChars[(int)(v % radix)]);
                v /= radix;
            }
            while (v > 0);
            sb.Append(i == parts.Count - 1 ? piece.ToString() : piece.ToString().PadLeft(chunkDigits, '0'));
        }
        return sb.ToString();
    }

    /// <summary>Parses digits in base 2–36 (no sign or prefix); returns null for an invalid digit.</summary>
    public static BigInteger? FromBase(string digits, int radix)
    {
        if (digits.Length == 0)
        {
            return null;
        }
        if (digits.Length * Math.Log10(radix) > Limits.IntegerDigits + 1)
        {
            throw CalcException.Limit($"The result would have more than {Limits.Show(Limits.IntegerDigits)} digits");
        }
        // Chunks of digits that fit in a long, so the big multiply runs once per chunk, not once per digit.
        var chunkDigits = (int)Math.Floor(62 / Math.Log2(radix));
        BigInteger n = 0;
        var lower = digits.ToLowerInvariant();
        for (var start = 0; start < lower.Length; start += chunkDigits)
        {
            var end = Math.Min(start + chunkDigits, lower.Length);
            long chunk = 0;
            for (var i = start; i < end; i++)
            {
                var d = DigitChars.IndexOf(lower[i], StringComparison.Ordinal);
                if (d < 0 || d >= radix)
                {
                    return null;
                }
                chunk = chunk * radix + d;
            }
            n = n * BigInteger.Pow(radix, end - start) + chunk;
        }
        return n;
    }
}
