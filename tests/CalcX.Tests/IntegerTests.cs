using System.Globalization;
using System.Numerics;
using CalcX.Core;

namespace CalcX.Tests;

public sealed class IntegerTests
{
    private static BigInteger B(string s) => BigInteger.Parse(s, CultureInfo.InvariantCulture);

    [Fact]
    public void IsPrime_agrees_with_a_sieve()
    {
        const int n = 100_000;
        var composite = new bool[n + 1];
        for (var i = 2; i * i <= n; i++)
        {
            if (!composite[i])
            {
                for (var j = i * i; j <= n; j += i)
                {
                    composite[j] = true;
                }
            }
        }
        for (var i = 0; i <= n; i++)
        {
            Assert.Equal(i >= 2 && !composite[i], Integers.IsPrime(i));
        }
    }

    [Theory]
    [InlineData("561")]
    [InlineData("41041")]
    [InlineData("3215031751")]
    [InlineData("3825123056546413051")]
    [InlineData("318665857834031151167461")]
    [InlineData("18446744073709551617")]
    public void IsPrime_rejects_tricky_composites(string n) => Assert.False(Integers.IsPrime(B(n)));

    [Theory]
    [InlineData("2147483647")]
    [InlineData("2305843009213693951")]
    [InlineData("618970019642690137449562111")]
    [InlineData("170141183460469231731687303715884105727")]
    [InlineData("18446744073709551557")]
    public void IsPrime_accepts_primes(string n) => Assert.True(Integers.IsPrime(B(n)));

    [Fact]
    public void Primality_is_size_limited()
    {
        var e = Assert.Throws<CalcException>(() => Integers.IsPrime(BigInteger.Pow(2, 5000) - 1));
        Assert.Equal(ExitCodes.Limit, e.ExitCode);
        Assert.Equal(ExitCodes.Limit, Run.Calc("isprime 2^332191-1").Code);
    }

    [Theory]
    [InlineData("360", "2 2 2 3 3 5")]
    [InlineData("600851475143", "71 839 1471 6857")]
    [InlineData("18446744073709551617", "274177 67280421310721")]
    [InlineData("998244353000000007", "")]
    public void Factorize(string n, string expected)
    {
        var factors = Integers.Factorize(B(n));
        if (expected.Length > 0)
        {
            Assert.Equal(expected, string.Join(' ', factors));
        }
        Assert.Equal(B(n), factors.Aggregate(BigInteger.One, BigInteger.Multiply));
        Assert.All(factors, p => Assert.True(Integers.IsPrime(p)));
    }

    [Fact]
    public void Factorize_gives_up_cleanly_on_two_huge_primes()
    {
        var p = BigInteger.Pow(2, 89) - 1;
        var q = BigInteger.Pow(2, 107) - 1;
        var e = Assert.Throws<CalcException>(() => Integers.Factorize(p * q));
        Assert.Equal(ExitCodes.Limit, e.ExitCode);
    }

    [Fact]
    public void ModPow_matches_repeated_multiplication()
    {
        for (var b = -5; b <= 5; b++)
        {
            for (var e = 0; e <= 12; e++)
            {
                foreach (var m in new[] { 2, 7, 13, 100 })
                {
                    Assert.Equal(Integers.Mod(BigInteger.Pow(b, e), m), Integers.ModPow(b, e, m));
                }
            }
        }
        var prime = BigInteger.Pow(2, 127) - 1;
        Assert.Equal(BigInteger.One, Integers.ModPow(3, prime - 1, prime));
        Assert.Equal(new BigInteger(4), Integers.ModPow(2, -1, 7));
    }

    [Fact]
    public void Inverse_and_chinese_remainder()
    {
        Assert.Equal(new BigInteger(4), Integers.ModInverse(3, 11));
        Assert.Equal(new BigInteger(7), Integers.ModInverse(-3, 11));
        Assert.Throws<CalcException>(() => Integers.ModInverse(6, 9));
        Assert.Equal((new BigInteger(23), new BigInteger(105)), Integers.ChineseRemainder([(2, 3), (3, 5), (2, 7)]));
        Assert.Equal((new BigInteger(10), new BigInteger(12)), Integers.ChineseRemainder([(2, 4), (4, 6)]));
        Assert.Throws<CalcException>(() => Integers.ChineseRemainder([(1, 4), (2, 6)]));
    }

    [Fact]
    public void Combinatorics()
    {
        Assert.Equal(B("2432902008176640000"), Integers.Factorial(20));
        Assert.Equal(B("100891344545564193334812497256"), Integers.Binomial(100, 50));
        Assert.Equal(new BigInteger(720), Integers.Permutations(10, 3));
        Assert.Equal(new BigInteger(-21), Integers.Fibonacci(-8));
        Assert.Equal(new BigInteger(13), Integers.Fibonacci(-7));
        BigInteger a = 0, b = 1;
        for (var i = 0; i <= 300; i++)
        {
            Assert.Equal(a, Integers.Fibonacci(i));
            (a, b) = (b, a + b);
        }
        Assert.Throws<CalcException>(() => Integers.Binomial(10_000_000, 5_000_000));
        Assert.Throws<CalcException>(() => Integers.Pow(10, 1_000_000));
    }

    [Fact]
    public void Pow_edge_cases()
    {
        Assert.Equal(BigInteger.One, Integers.Pow(0, 0));
        Assert.Equal(BigInteger.MinusOne, Integers.Pow(-1, 3));
        Assert.Equal(BigInteger.One, Integers.Pow(-1, 4));
        Assert.Equal(BigInteger.One, Integers.Pow(-1, 0));
    }

    [Fact]
    public void Prime_search()
    {
        Assert.Equal(new BigInteger(2), Integers.NextPrime(0));
        Assert.Equal(BigInteger.Pow(2, 64) + 13, Integers.NextPrime(BigInteger.Pow(2, 64)));
        Assert.Equal(B("18446744073709551557"), Integers.PrevPrime(BigInteger.Pow(2, 64)));
        Assert.Equal(B("2305843009213693967"), Integers.NextPrime(BigInteger.Pow(2, 61) - 1));
    }

    [Fact]
    public void Bases_round_trip()
    {
        foreach (var radix in new[] { 2, 8, 16, 36 })
        {
            var n = BigInteger.Pow(3, 200);
            Assert.Equal(n, Integers.FromBase(Integers.ToBase(n, radix), radix));
        }
    }
}
