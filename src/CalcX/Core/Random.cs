using System.Security.Cryptography;

namespace CalcX.Core;

/// <summary>A source of uniformly distributed numbers.</summary>
public abstract class RandomSource
{
    protected abstract uint Next32();

    /// <summary>A double in [0, 1) with 53 bits of randomness.</summary>
    public double NextDouble()
    {
        var hi = Next32() >> 5;
        var lo = Next32() >> 6;
        return (hi * 67108864.0 + lo) / 9007199254740992.0;
    }

    /// <summary>An integer in [min, max], both inclusive, without modulo bias.</summary>
    public double NextInteger(double min, double max)
    {
        var span = max - min + 1;
        if (!(span > 0 && span <= 9007199254740991))
        {
            throw CalcException.Usage("The range is too large: max − min must be below 2^53");
        }
        // Rejection sampling over the largest multiple of span below 2^53 removes bias.
        var limit = Math.Floor(9007199254740992.0 / span) * span;
        while (true)
        {
            var r = Math.Floor(NextDouble() * 9007199254740992.0);
            if (r < limit)
            {
                return min + (r % span);
            }
        }
    }
}

/// <summary>Operating-system randomness. The default when no --seed is given.</summary>
public sealed class SystemRandomSource : RandomSource
{
    protected override uint Next32()
    {
        Span<byte> bytes = stackalloc byte[4];
        RandomNumberGenerator.Fill(bytes);
        return BitConverter.ToUInt32(bytes);
    }
}

/// <summary>
/// Reproducible randomness for --seed: sfc32 seeded through FNV-1a and splitmix32. The sequence for a seed is
/// part of calcx's interface (scripts and tests depend on it): changing it is a breaking change. calcx's random
/// numbers are for simulations, sampling and test data, never for secrets.
/// </summary>
public sealed class SeededRandomSource : RandomSource
{
    private uint _a, _b, _c, _d;

    public SeededRandomSource(string seed)
    {
        var h = 0x811c9dc5u;
        foreach (var ch in seed)
        {
            h ^= ch;
            h *= 0x01000193u;
        }
        uint SplitMix()
        {
            h += 0x9e3779b9u;
            var z = h;
            z = (z ^ (z >> 16)) * 0x85ebca6bu;
            z = (z ^ (z >> 13)) * 0xc2b2ae35u;
            return z ^ (z >> 16);
        }
        _a = SplitMix();
        _b = SplitMix();
        _c = SplitMix();
        _d = SplitMix();
        for (var i = 0; i < 12; i++)
        {
            Next32();
        }
    }

    protected override uint Next32()
    {
        var t = _a + _b + _d;
        _d++;
        _a = _b ^ (_b >> 9);
        _b = _c + (_c << 3);
        _c = (_c << 21) | (_c >> 11);
        _c += t;
        return t;
    }
}
