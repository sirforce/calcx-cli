using System.Numerics;
using CalcX.Core;
using static CalcX.Operations.Param;

namespace CalcX.Operations;

/// <summary>Number theory, combinatorics and number bases, all on exact integers.</summary>
internal static class IntegerOperations
{
    private static BigInteger Positive(BigInteger n, string what = "n") =>
        n < 1 ? throw CalcException.Usage($"{what} must be a positive integer, got {n}") : n;

    private static List<BigInteger> PrimesUpTo(long limit)
    {
        if (limit > Limits.Sieve)
        {
            throw CalcException.Limit($"primes is limited to {Limits.Show(Limits.Sieve)}; use --count for the first n primes");
        }
        var composite = new bool[limit + 1];
        var primes = new List<BigInteger>();
        for (long i = 2; i <= limit; i++)
        {
            if (composite[i])
            {
                continue;
            }
            primes.Add(i);
            if (primes.Count > Limits.ListLength)
            {
                throw CalcException.Limit($"The list would have more than {Limits.Show(Limits.ListLength)} items");
            }
            for (var j = i * i; j <= limit; j += i)
            {
                composite[j] = true;
            }
        }
        return primes;
    }

    private static List<BigInteger> FirstPrimes(long n)
    {
        if (n > Limits.ListLength)
        {
            throw CalcException.Limit($"The list is limited to {Limits.Show(Limits.ListLength)} items");
        }
        if (n == 0)
        {
            return [];
        }
        // The nth prime is below n(ln n + ln ln n) for n ≥ 6.
        var bound = n < 6 ? 13 : (long)Math.Ceiling(n * (Math.Log(n) + Math.Log(Math.Log(n))));
        return [.. PrimesUpTo(bound).Take((int)n)];
    }

    private static List<BigInteger> Divisors(BigInteger n)
    {
        var divisors = new List<BigInteger> { 1 };
        foreach (var group in Integers.Factorize(Positive(n)).GroupBy(p => p))
        {
            var next = new List<BigInteger>();
            foreach (var d in divisors)
            {
                BigInteger pk = 1;
                for (var i = 0; i <= group.Count(); i++, pk *= group.Key)
                {
                    next.Add(d * pk);
                }
            }
            divisors = next;
            if (divisors.Count > Limits.ListLength)
            {
                throw CalcException.Limit("The number has too many divisors to list");
            }
        }
        divisors.Sort();
        return divisors;
    }

    private static (long N, long K) NK(Invocation i)
    {
        var (n, k) = (i.Args.Cnt(0), i.Args.Cnt(1));
        return k > n ? throw CalcException.Usage($"k ({k}) cannot be greater than n ({n})") : (n, k);
    }

    private static string ToBase(BigInteger n, int radix) => (n.Sign < 0 ? "-" : "") + Integers.ToBase(BigInteger.Abs(n), radix);

    private static BigInteger FromBase(string text, int radix)
    {
        var s = text.Trim().Replace("_", "", StringComparison.Ordinal);
        var negative = s.StartsWith('-');
        if (negative || s.StartsWith('+'))
        {
            s = s[1..];
        }
        var prefix = radix switch { 2 => "0b", 8 => "0o", 16 => "0x", _ => null };
        if (prefix is not null && s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
        }
        if (Integers.FromBase(s, radix) is not { } n)
        {
            var name = radix switch { 2 => "binary", 8 => "octal", 16 => "hexadecimal", _ => $"base-{radix}" };
            var digits = radix <= 10 ? $"0–{radix - 1}" : $"0–9, a–{(char)('a' + radix - 11)}";
            throw CalcException.Usage($"'{text}' is not a valid {name} number (digits: {digits})");
        }
        return negative ? -n : n;
    }

    private static int CheckBase(long b) => b is < 2 or > 36 ? throw CalcException.Usage($"The base must be between 2 and 36, got {b}") : (int)b;

    public static IEnumerable<Operation> All() =>
    [
        new()
        {
            Name = "isprime", Category = Category.NumberTheory, Summary = "true if n is prime (exact below 3.3 × 10^24; up to 2^4096)",
            Params = [Int("n")], Stdin = StdinMode.Each, Predicate = true,
            Examples = [("calcx isprime 97", "true"), ("calcx isprime 2^31-1", "true"), ("calcx isprime 18446744073709551557", "true")],
            Run = i => Integers.IsPrime(i.Args.Int(0)),
        },
        new()
        {
            Name = "primefactors", Aliases = ["factor", "factors"], Category = Category.NumberTheory, Summary = "Prime factorisation, with repeats, in ascending order",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx factor 360", "2, 2, 2, 3, 3, 5"), ("calcx factor 600851475143", "71, 839, 1471, 6857")],
            Run = i => ListValue.Of(i.Args.Int(0).IsOne ? [] : Integers.Factorize(Positive(i.Args.Int(0)))),
        },
        new()
        {
            Name = "divisors", Category = Category.NumberTheory, Summary = "All positive divisors of n, in ascending order",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx divisors 28", "1, 2, 4, 7, 14, 28")],
            Run = i => ListValue.Of(Divisors(i.Args.Int(0))),
        },
        new()
        {
            Name = "nextprime", Category = Category.NumberTheory, Summary = "Smallest prime greater than n",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx nextprime 100", "101")],
            Run = i => Integers.NextPrime(i.Args.Int(0)),
        },
        new()
        {
            Name = "prevprime", Category = Category.NumberTheory, Summary = "Largest prime less than n",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx prevprime 100", "97")],
            Run = i => Integers.PrevPrime(i.Args.Int(0)),
        },
        new()
        {
            Name = "primes", Category = Category.NumberTheory, Summary = "Primes up to a limit, or the first n primes with --count",
            Params = [Cnt("n")], Flags = [new("count", "List the first n primes instead of the primes up to n")], Stdin = StdinMode.None,
            Examples = [("calcx primes 20", "2, 3, 5, 7, 11, 13, 17, 19"), ("calcx primes --count 5", "2, 3, 5, 7, 11")],
            Run = i => ListValue.Of(i.Flag("count") ? FirstPrimes(i.Args.Cnt(0)) : PrimesUpTo(i.Args.Cnt(0))),
        },
        new()
        {
            Name = "totient", Category = Category.NumberTheory, Summary = "Euler's totient φ(n): how many integers in 1..n are coprime to n",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx totient 36", "12")],
            Run = i => Integers.Totient(i.Args.Int(0)),
        },
        new()
        {
            Name = "gcd", Aliases = ["hcf"], Category = Category.NumberTheory, Summary = "Greatest common divisor",
            Params = [Ints("n")], Stdin = StdinMode.List,
            Examples = [("calcx gcd 48 180 300", "12")],
            Run = i => i.Args.Ints(0).Aggregate(Integers.Gcd),
        },
        new()
        {
            Name = "lcm", Category = Category.NumberTheory, Summary = "Least common multiple",
            Params = [Ints("n")], Stdin = StdinMode.List,
            Examples = [("calcx lcm 4 6 10", "60")],
            Run = i =>
            {
                var l = i.Args.Ints(0).Aggregate(Integers.Lcm);
                return Integers.Digits(l) > Limits.IntegerDigits
                    ? throw CalcException.Limit($"The result has more than {Limits.Show(Limits.IntegerDigits)} digits")
                    : l;
            },
        },
        new()
        {
            Name = "modpow", Category = Category.NumberTheory, Summary = "base^exponent mod m, exactly, for integers of any size",
            Params = [Int("base"), Int("exponent"), Int("modulus")], Stdin = StdinMode.None,
            Examples = [("calcx modpow 4 13 497", "445"), ("calcx modpow 2 -1 7", "4")],
            Run = i => Integers.ModPow(i.Args.Int(0), i.Args.Int(1), i.Args.Int(2)),
        },
        new()
        {
            Name = "modinv", Category = Category.NumberTheory, Summary = "Modular inverse: x with a·x ≡ 1 (mod m)",
            Params = [Int("a"), Int("modulus")], Stdin = StdinMode.None,
            Examples = [("calcx modinv 3 11", "4")],
            Run = i => Integers.ModInverse(i.Args.Int(0), i.Args.Int(1)),
        },
        new()
        {
            Name = "congruent", Category = Category.NumberTheory, Summary = "true if a ≡ b (mod m)",
            Params = [Int("a"), Int("b"), Int("modulus")], Stdin = StdinMode.None, Predicate = true,
            Examples = [("calcx congruent 38 14 12", "true")],
            Run = i => i.Args.Int(2).IsZero
                ? throw CalcException.Calculation("The modulus cannot be zero")
                : Integers.Mod(i.Args.Int(0) - i.Args.Int(1), i.Args.Int(2)).IsZero,
        },
        new()
        {
            Name = "crt", Category = Category.NumberTheory, ListTuple = 2, Summary = "Chinese remainder theorem: the smallest x ≥ 0 with x ≡ aᵢ (mod mᵢ), given a₁ m₁ a₂ m₂ …",
            Details = "The moduli need not be coprime; calcx reports an error if the congruences contradict each other.",
            Params = [Ints("a m", 4)], Stdin = StdinMode.None,
            Examples = [("calcx crt 2 3 3 5 2 7", "23")],
            Run = i =>
            {
                var xs = i.Args.Ints(0);
                if (xs.Count % 2 == 1)
                {
                    throw CalcException.Usage("crt takes pairs: a₁ m₁ a₂ m₂ …");
                }
                return Integers.ChineseRemainder([.. xs.Chunk(2).Select(p => (p[0], p[1]))]).X;
            },
        },

        // Combinatorics
        new()
        {
            Name = "factorial", Aliases = ["fact"], Category = Category.Combinatorics, Summary = "n! exactly (up to n = 10,000)",
            Params = [Cnt("n")], Stdin = StdinMode.Each,
            Examples = [("calcx factorial 20", "2432902008176640000"), ("calcx factorial 25", "15511210043330985984000000")],
            Run = i => Integers.Factorial(i.Args.Cnt(0)),
        },
        new()
        {
            Name = "combine", Aliases = ["choose", "ncr", "binomial"], Category = Category.Combinatorics,
            Summary = "Combinations: ways to choose k of n items, order ignored (n choose k)",
            Params = [Cnt("n"), Cnt("k")], Stdin = StdinMode.None,
            Examples = [("calcx choose 52 5", "2598960")],
            Run = i => NK(i) is var (n, k) ? Integers.Binomial(n, k) : 0,
        },
        new()
        {
            Name = "permute", Aliases = ["npr", "arrangements"], Category = Category.Combinatorics,
            Summary = "Permutations: ways to arrange k of n items, order matters",
            Params = [Cnt("n"), Cnt("k")], Stdin = StdinMode.None,
            Examples = [("calcx permute 10 3", "720")],
            Run = i => NK(i) is var (n, k) ? Integers.Permutations(n, k) : 0,
        },

        // Number bases
        new()
        {
            Name = "tobinary", Aliases = ["tobin"], Category = Category.NumberBases, Summary = "Integer to binary digits",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx tobinary 10", "1010")],
            Run = i => ToBase(i.Args.Int(0), 2),
        },
        new()
        {
            Name = "tooctal", Aliases = ["tooct"], Category = Category.NumberBases, Summary = "Integer to octal digits",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx tooctal 64", "100")],
            Run = i => ToBase(i.Args.Int(0), 8),
        },
        new()
        {
            Name = "tohex", Category = Category.NumberBases, Summary = "Integer to hexadecimal digits",
            Params = [Int("n")], Stdin = StdinMode.Each,
            Examples = [("calcx tohex 255", "ff"), ("calcx tohex 2^64", "10000000000000000")],
            Run = i => ToBase(i.Args.Int(0), 16),
        },
        new()
        {
            Name = "frombinary", Aliases = ["frombin"], Category = Category.NumberBases, Summary = "Binary digits (optional 0b) to a decimal integer",
            Params = [Txt("digits")], Stdin = StdinMode.Each,
            Examples = [("calcx frombinary 1010", "10")],
            Run = i => FromBase(i.Args.Text(0), 2),
        },
        new()
        {
            Name = "fromoctal", Aliases = ["fromoct"], Category = Category.NumberBases, Summary = "Octal digits (optional 0o) to a decimal integer",
            Params = [Txt("digits")], Stdin = StdinMode.Each,
            Examples = [("calcx fromoctal 777", "511")],
            Run = i => FromBase(i.Args.Text(0), 8),
        },
        new()
        {
            Name = "fromhex", Category = Category.NumberBases, Summary = "Hexadecimal digits (optional 0x) to a decimal integer",
            Params = [Txt("digits")], Stdin = StdinMode.Each,
            Examples = [("calcx fromhex FF", "255"), ("calcx fromhex 0xDEADBEEF", "3735928559")],
            Run = i => FromBase(i.Args.Text(0), 16),
        },
        new()
        {
            Name = "tobase", Category = Category.NumberBases, Summary = "Integer to digits in any base from 2 to 36",
            Params = [Int("n"), Cnt("base")], Stdin = StdinMode.None,
            Examples = [("calcx tobase 255 36", "73"), ("calcx tobase 1295 36", "zz")],
            Run = i => ToBase(i.Args.Int(0), CheckBase(i.Args.Cnt(1))),
        },
        new()
        {
            Name = "frombase", Category = Category.NumberBases, Summary = "Digits in any base from 2 to 36 to a decimal integer",
            Params = [Txt("digits"), Cnt("base")], Stdin = StdinMode.None,
            Examples = [("calcx frombase zz 36", "1295")],
            Run = i => FromBase(i.Args.Text(0), CheckBase(i.Args.Cnt(1))),
        },
    ];
}
