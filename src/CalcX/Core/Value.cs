using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CalcX.Core;

/// <summary>
/// Every result calcx can produce. Integers that must stay exact (factorials, big primes, 2^64…) are
/// <see cref="IntegerValue"/>; other numbers are IEEE-754 doubles.
/// </summary>
public abstract record Value
{
    public static implicit operator Value(double x) => new NumberValue(x);

    public static implicit operator Value(BigInteger n) => new IntegerValue(n);

    public static implicit operator Value(bool b) => new BoolValue(b);

    public static implicit operator Value(string s) => new TextValue(s);

    public static Value FromDouble(double x) => new NumberValue(x);
}

public sealed record NumberValue(double X) : Value;

public sealed record IntegerValue(BigInteger N) : Value;

public sealed record BoolValue(bool B) : Value;

public sealed record TextValue(string S) : Value;

/// <summary>A statistic that can't be computed for this data (SD of one value): prints NA, null in JSON.</summary>
public sealed record NoneValue : Value
{
    public static readonly NoneValue Instance = new();
}

public sealed record ListValue(IReadOnlyList<Value> Items) : Value
{
    public static ListValue Of(IEnumerable<double> xs) => new([.. xs.Select(x => (Value)x)]);

    public static ListValue Of(IEnumerable<BigInteger> ns) => new([.. ns.Select(n => (Value)n)]);
}

/// <summary>A point or vector, e.g. a midpoint.</summary>
public sealed record PointValue(IReadOnlyList<double> Coords) : Value;

/// <summary>Named fields in order, e.g. the summary from <c>calcx stats</c>.</summary>
public sealed record RecordValue(IReadOnlyList<KeyValuePair<string, Value>> Fields) : Value;

/// <summary>How numbers are printed.</summary>
public sealed class FormatOptions
{
    /// <summary>Fixed number of decimal places.</summary>
    public int? Precision { get; set; }

    /// <summary>Print the shortest exact round-trip form instead of hiding floating-point noise.</summary>
    public bool FullPrecision { get; set; }

    /// <summary>Insert thousands separators.</summary>
    public bool Group { get; set; }

    /// <summary>Print integers in this base (2–36).</summary>
    public int? Base { get; set; }

    /// <summary>With a base: print integers as two's complement in this many bits, zero-padded.</summary>
    public int? Bits { get; set; }

    /// <summary>Round to this many significant digits, keeping trailing zeros (2.50).</summary>
    public int? Significant { get; set; }

    /// <summary>Always use exponent notation (1.5e3).</summary>
    public bool Scientific { get; set; }
}

/// <summary>Formatting of values for text, raw and JSON output.</summary>
public static class Format
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Significant digits shown by default: enough for any real use, few enough to hide 0.1 + 0.2 noise.</summary>
    public const int SignificantDigits = 15;

    /// <summary>Text echoed in a message, shortened in the middle when long: "123456…890 (1,233 characters)".</summary>
    public static string Elide(string s, int max = 60)
    {
        if (s.Length <= max)
        {
            return s;
        }
        // Never between the two halves of a surrogate pair (an emoji at the cut printed as U+FFFD; R7-SEC-4).
        var (head, tail) = (max / 2, s.Length - (max / 2 - 10));
        if (char.IsHighSurrogate(s[head - 1]))
        {
            head--;
        }
        if (char.IsLowSurrogate(s[tail]))
        {
            tail++;
        }
        return $"{s[..head]}…{s[tail..]} ({s.Length:N0} characters)";
    }

    /// <summary>2^53: beyond it, not every integer is representable, so a double can't be trusted as exact.</summary>
    public const double ExactLimit = 9007199254740992;

    /// <summary>
    /// Rounds away floating-point noise: 0.1 + 0.2 → 0.3. Integers below 2^53 are exact and left alone, so
    /// 2^50 keeps all 16 digits.
    /// </summary>
    public static double Clean(double x) =>
        x == 0 || !double.IsFinite(x) || (Math.Floor(x) == x && Math.Abs(x) <= ExactLimit)
            ? x
            : double.Parse(x.ToString("E" + (SignificantDigits - 1), Inv), Inv);

    /// <summary>Rounds to a number of significant digits.</summary>
    public static double Significant(double x, int digits) =>
        x == 0 || !double.IsFinite(x) ? x : double.Parse(x.ToString("E" + (digits - 1), Inv), Inv);

    /// <summary>
    /// The shortest round-trip decimal form of a double, laid out like JavaScript's Number.prototype.toString:
    /// plain notation from 1e-7 up to 1e21, exponent notation outside (1e21, 1.5e-7).
    /// </summary>
    public static string Shortest(double x, bool forceExponent = false)
    {
        if (double.IsNaN(x))
        {
            return "nan";
        }
        if (double.IsInfinity(x))
        {
            return x > 0 ? "inf" : "-inf";
        }
        if (x == 0)
        {
            return "0";
        }
        var r = x.ToString("R", Inv);
        var negative = r.StartsWith('-');
        if (negative)
        {
            r = r[1..];
        }
        var e = r.IndexOfAny(['E', 'e']);
        var exponent = e >= 0 ? int.Parse(r[(e + 1)..], NumberStyles.AllowLeadingSign, Inv) : 0;
        var mantissa = e >= 0 ? r[..e] : r;
        var dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        var intLength = dot >= 0 ? dot : mantissa.Length;
        var digits = mantissa.Replace(".", "", StringComparison.Ordinal);
        var leading = digits.Length - digits.TrimStart('0').Length;
        digits = digits.TrimStart('0').TrimEnd('0');
        var n = intLength - leading + exponent; // x = 0.d1d2… × 10^n
        var k = digits.Length;

        string s;
        if (forceExponent)
        {
            var exp = n - 1;
            s = (k == 1 ? digits : digits[..1] + "." + digits[1..]) + "e" + exp.ToString(Inv);
        }
        else if (k <= n && n <= 21)
        {
            s = digits + new string('0', n - k);
        }
        else if (0 < n && n <= 21)
        {
            s = digits[..n] + "." + digits[n..];
        }
        else if (-6 < n && n <= 0)
        {
            s = "0." + new string('0', -n) + digits;
        }
        else
        {
            var exp = n - 1;
            var sign = exp < 0 ? "-" : "";
            s = (k == 1 ? digits : digits[..1] + "." + digits[1..]) + "e" + sign + Math.Abs(exp).ToString(Inv);
        }
        return negative ? "-" + s : s;
    }

    private static string GroupDigits(string s)
    {
        var negative = s.StartsWith('-');
        var body = negative ? s[1..] : s;
        if (body.Contains('e', StringComparison.Ordinal))
        {
            return s;
        }
        var dot = body.IndexOf('.', StringComparison.Ordinal);
        var intPart = dot >= 0 ? body[..dot] : body;
        var frac = dot >= 0 ? body[dot..] : "";
        var sb = new StringBuilder();
        for (var i = 0; i < intPart.Length; i++)
        {
            if (i > 0 && (intPart.Length - i) % 3 == 0)
            {
                sb.Append(',');
            }
            sb.Append(intPart[i]);
        }
        return (negative ? "-" : "") + sb + frac;
    }

    private static string InBase(BigInteger n, int radix, int? bits)
    {
        if (bits is { } width)
        {
            // Two's complement in a fixed width, zero-padded: --hex --bits 32 -1 → 0xffffffff.
            var modulus = BigInteger.One << width;
            if (n < -(modulus >> 1) || n >= modulus)
            {
                throw CalcException.Calculation($"{n} doesn't fit in {width} bits");
            }
            if (n.Sign < 0)
            {
                n += modulus;
            }
        }
        var negative = n.Sign < 0;
        var digits = Integers.ToBase(BigInteger.Abs(n), radix);
        if (bits is { } w && radix is 2 or 8 or 16)
        {
            digits = digits.PadLeft((int)Math.Ceiling(w / Math.Log2(radix)), '0');
        }
        var prefix = radix switch { 2 => "0b", 8 => "0o", 16 => "0x", _ => "" };
        return (negative ? "-" : "") + prefix + digits;
    }

    public static string Real(double x, FormatOptions? opts = null)
    {
        opts ??= new FormatOptions();
        if (!double.IsFinite(x))
        {
            return Shortest(x);
        }
        if (x == 0)
        {
            x = 0; // -0 → 0
        }
        if (opts.Base is { } radix && radix != 10 && Math.Floor(x) == x && Math.Abs(x) <= 9007199254740991)
        {
            return InBase(new BigInteger(x), radix, opts.Bits);
        }
        if (opts.Base is { } other && other != 10 && double.IsFinite(x) && Math.Floor(x) != x)
        {
            // --hex 2.5 printed 2.5 with exit 0, as if it were hex (R3-PU-12).
            throw CalcException.Input($"--base {other} shows integers, and {Shortest(x)} isn't one", "Round it first, e.g. calcx --hex 'round(x)', or leave out --base.");
        }
        string s;
        // From 2^53 up, a double is not an exact integer: zero-padding it (6148914691236520000) would look
        // exact and be wrong, so use exponent notation (6.14891469123652e18). Exact integers are IntegerValue.
        var inexactLarge = Math.Abs(x) > ExactLimit; // 2^53 itself is exact
        if (opts.Significant is { } sig)
        {
            s = SignificantString(x, sig, opts.Scientific);
        }
        else if (opts.Precision is { } mantissaPlaces && opts.Scientific)
        {
            s = SignificantString(x, (int)Math.Min(mantissaPlaces + 1, 400), scientific: true); // --sci -p 2: 1.23e3
        }
        else if (opts.Precision is { } p && !inexactLarge && !(Math.Abs(x) >= 1e15 && Clean(x) != x))
        {
            // (From 1e15 up, a value that isn't a whole number at 15 digits goes to exponent notation below:
            // -p 2 '4e15/3' printed 1333333333333333.00, whose last digits are not the quotient's; R4-PHARMA-11.)
            // Half away from zero on the decimal digits, like round() and SAS ROUND: 2.5 → 3, 1.005 → 1.01.
            s = DecimalPlaces(x, p) ?? RoundDecimal(x, p).ToString("F" + p.ToString(Inv), Inv);
            if (s.StartsWith('-') && s.TrimStart('-').All(c => c is '0' or '.'))
            {
                s = s[1..]; // -0.00 → 0.00
            }
        }
        else
        {
            // From 1e15 up, a value rounded to 15 digits would print as an integer that looks exact
            // (2251799813685247.5 as 2251799813685250): use exponent notation when rounding changed it.
            var rounded = !opts.FullPrecision && Math.Abs(x) >= 1e15 && Clean(x) != x;
            s = Shortest(opts.FullPrecision ? x : Clean(x), inexactLarge || opts.Scientific || rounded);
        }
        return opts.Group ? GroupDigits(s) : s;
    }

    public static string Whole(BigInteger n, FormatOptions? opts = null)
    {
        opts ??= new FormatOptions();
        if (opts.Base is { } radix && radix != 10)
        {
            return InBase(n, radix, opts.Bits);
        }
        var s = n.ToString(Inv);
        var digits = s.TrimStart('-');
        // Exact integers (counts, exact arithmetic) aren't padded by -p or --sig: n stays 4, not 4.00. --sig
        // rounds long ones, positionally up to 15 digits (123456 → 123000), and --sci uses exponent notation.
        if (opts.Significant is { } places && digits.Length > places && digits.Length <= 15 && !opts.Scientific)
        {
            var kept = BigInteger.Parse(digits[..places], Inv) + (digits[places] >= '5' ? 1 : 0);
            var shown = (kept * BigInteger.Pow(10, digits.Length - places)).ToString(Inv);
            s = (n.Sign < 0 ? "-" : "") + shown;
            return opts.Group ? GroupDigits(s) : s;
        }
        if ((opts.Significant is { } sig && digits.Length > sig) || opts.Scientific)
        {
            var keep = Math.Min(opts.Significant ?? (opts.Precision is { } places2 ? (int)Math.Min(places2 + 1, digits.Length) : Math.Min(SignificantDigits, digits.Length)), digits.Length);
            var rounded = BigInteger.Parse(digits[..keep], Inv);
            if (keep < digits.Length && digits[keep] >= '5')
            {
                rounded++;
            }
            var exponent = digits.Length - 1 + (rounded.ToString(Inv).Length > keep ? 1 : 0);
            var mantissa = rounded.ToString(Inv)[..keep];
            if (opts.Significant is null)
            {
                mantissa = mantissa.TrimEnd('0');
                mantissa = mantissa.Length == 0 ? "0" : mantissa;
            }
            s = (n.Sign < 0 ? "-" : "") + mantissa[..1] + (mantissa.Length > 1 ? "." + mantissa[1..] : "") + "e" + exponent.ToString(Inv);
            return s;
        }
        return opts.Group ? GroupDigits(s) : s;
    }

    /// <summary>Rounds half away from zero to decimal places, on the decimal digits (1.005 → 1.01, 2.5 → 3).</summary>
    /// <summary>
    /// x's shortest decimal form rounded half away from zero to p places and written out, in System.Decimal (28
    /// digits): through a double, 123456789012345.67 × 100 passed 2⁵³ and printed .69 (R6-PHARMA-6). Null when x
    /// or p is outside decimal's range.
    /// </summary>
    private static string? DecimalPlaces(double x, int p)
    {
        if (p > 28 || Math.Abs(x) >= 7.9e27 || !decimal.TryParse(x.ToString("R", Inv), NumberStyles.Float, Inv, out var d))
        {
            return null;
        }
        return Math.Round(d, p, MidpointRounding.AwayFromZero).ToString("F" + p.ToString(Inv), Inv);
    }

    public static double RoundDecimal(double x, long digits)
    {
        if (!double.IsFinite(x) || digits > 300)
        {
            return x;
        }
        // Shift the decimal point in the shortest decimal string rather than multiplying, so 1.005 stays 1.005.
        static double Shift(double v, long by)
        {
            var r = v.ToString("R", Inv);
            var e = r.IndexOfAny(['E', 'e']);
            var mantissa = e >= 0 ? r[..e] : r;
            var exponent = e >= 0 ? long.Parse(r[(e + 1)..], NumberStyles.AllowLeadingSign, Inv) : 0;
            return double.Parse($"{mantissa}e{exponent + by}", NumberStyles.Float, Inv);
        }
        var sign = x < 0 ? -1 : 1;
        return sign * Shift(Math.Round(Shift(Math.Abs(x), digits), MidpointRounding.AwayFromZero), -digits);
    }

    /// <summary>
    /// The n significant digits of |x| and the decimal exponent of the first, rounded half away from zero on the
    /// shortest decimal form, like -p and round(): 1.005 → 1.01, 0.125 → 0.13, 9.995 → 10.0.
    /// </summary>
    private static (string Mantissa, int Exponent) RoundSignificant(double x, int n)
    {
        var r = Math.Abs(x).ToString("R", Inv);
        var e = r.IndexOfAny(['E', 'e']);
        var exponent = e >= 0 ? int.Parse(r[(e + 1)..], NumberStyles.AllowLeadingSign, Inv) : 0;
        var mantissa = e >= 0 ? r[..e] : r;
        var dot = mantissa.IndexOf('.', StringComparison.Ordinal);
        var intLength = dot >= 0 ? dot : mantissa.Length;
        var digits = mantissa.Replace(".", "", StringComparison.Ordinal);
        var leading = digits.Length - digits.TrimStart('0').Length;
        digits = digits.TrimStart('0');
        var first = intLength - leading + exponent - 1; // exponent of the first significant digit
        if (digits.Length <= n)
        {
            return (digits.PadRight(n, '0'), first);
        }
        var kept = BigInteger.Parse(digits[..n], Inv);
        if (digits[n] >= '5')
        {
            kept++;
        }
        var text = kept.ToString(Inv);
        if (text.Length > n)
        {
            return (text[..n], first + 1); // 9.995 → 10.0
        }
        return (text, first);
    }

    /// <summary>x rounded to n significant digits on its decimal form (see <see cref="RoundSignificant"/>).</summary>
    public static double SignificantDecimal(double x, int n)
    {
        if (x == 0 || !double.IsFinite(x))
        {
            return x;
        }
        var (mantissa, exponent) = RoundSignificant(x, n);
        return (x < 0 ? -1 : 1) * double.Parse($"0.{mantissa}e{exponent + 1}", NumberStyles.Float, Inv);
    }

    /// <summary>
    /// x with exactly n significant digits, trailing zeros kept (2.50 for 3 digits), rounded half away from zero.
    /// Positional notation from 1e-6 up to 1e15 (1500, 123000, 0.000123), exponent notation outside that or
    /// always with scientific.
    /// </summary>
    public static string SignificantString(double x, int n, bool scientific = false)
    {
        if (x == 0)
        {
            return scientific ? (n > 1 ? "0." + new string('0', n - 1) : "0") + "e0" : n > 1 ? "0." + new string('0', n - 1) : "0";
        }
        var (mantissa, exponent) = RoundSignificant(x, n);
        string s;
        if (scientific || exponent < -6 || exponent >= 15)
        {
            s = mantissa[..1] + (n > 1 ? "." + mantissa[1..] : "") + "e" + exponent.ToString(Inv);
        }
        else if (exponent >= n - 1)
        {
            s = mantissa + new string('0', exponent - n + 1); // 123456 to 3 digits: 123000
        }
        else if (exponent >= 0)
        {
            s = mantissa[..(exponent + 1)] + "." + mantissa[(exponent + 1)..];
        }
        else
        {
            s = "0." + new string('0', -exponent - 1) + mantissa;
        }
        return x < 0 ? "-" + s : s;
    }

    private static string Scalar(Value v, FormatOptions opts) => v switch
    {
        NumberValue n => Real(n.X, opts),
        IntegerValue i => Whole(i.N, opts),
        BoolValue b => b.B ? "true" : "false",
        TextValue t => t.S,
        NoneValue => "NA",
        _ => Text(v, opts),
    };

    /// <summary>Human-readable form: lists on one line, points in parentheses, records as aligned rows.</summary>
    public static string Text(Value v, FormatOptions? opts = null)
    {
        opts ??= new FormatOptions();
        switch (v)
        {
            case ListValue list:
                return string.Join(", ", list.Items.Select(item => Scalar(item, opts)));
            case PointValue p:
                return "(" + string.Join(", ", p.Coords.Select(c => Real(c, opts))) + ")";
            case RecordValue r:
                var width = r.Fields.Max(f => f.Key.Length);
                return string.Join("\n", r.Fields.Select(f => f.Key.PadRight(width) + "  " + Scalar(f.Value, opts)));
            default:
                return Scalar(v, opts);
        }
    }

    /// <summary>
    /// Pipeline form: one list item per line, point coordinates separated by spaces, records as
    /// <c>key&lt;TAB&gt;value</c> lines.
    /// </summary>
    public static string Raw(Value v, FormatOptions? opts = null)
    {
        opts ??= new FormatOptions();
        return v switch
        {
            ListValue list => string.Join("\n", list.Items.Select(item => Raw(item, opts))),
            PointValue p => string.Join(" ", p.Coords.Select(c => Real(c, opts))),
            RecordValue r => string.Join("\n", r.Fields.Select(f => f.Key + "\t" + Raw(f.Value, opts))),
            _ => Scalar(v, opts),
        };
    }

    private static readonly JsonWriterOptions JsonOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Writes one JSON object with a single property, e.g. {"result":42}.</summary>
    public static string JsonResult(string key, Value value, FormatOptions opts)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, JsonOptions))
        {
            w.WriteStartObject();
            w.WritePropertyName(key);
            WriteJson(w, value, opts);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>{"error": message, "exitCode": code}</summary>
    public static string JsonError(string message, int exitCode)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, JsonOptions))
        {
            w.WriteStartObject();
            w.WriteString("error", message);
            w.WriteNumber("exitCode", exitCode);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static readonly BigInteger MaxSafe = new(9007199254740991);

    private static void WriteDouble(Utf8JsonWriter w, double x, FormatOptions opts)
    {
        // JSON carries the exact double (the shortest form that round-trips): text output hides noise for
        // people, but a program reading JSON gets the real value. --precision still rounds.
        if (opts.Significant is { } sig)
        {
            x = SignificantDecimal(x, sig);
        }
        else if (opts.Precision is { } p)
        {
            x = RoundDecimal(x, p);
        }
        // JavaScript-style shortest form, so JSON numbers match text output (1e+21 is valid JSON).
        var s = Shortest(x);
        var e = s.IndexOf('e', StringComparison.Ordinal);
        if (e >= 0 && s[e + 1] != '-')
        {
            s = s.Insert(e + 1, "+");
        }
        w.WriteRawValue(s);
    }

    /// <summary>
    /// JSON form. Exact integers are JSON numbers while they are safe (|n| ≤ 2^53 − 1) and strings beyond that,
    /// so no digits are ever lost. With --base, integers are strings such as "0xFF".
    /// </summary>
    public static void WriteJson(Utf8JsonWriter w, Value v, FormatOptions opts)
    {
        var otherBase = opts.Base is { } radix && radix != 10;
        switch (v)
        {
            case NumberValue n when otherBase && Math.Floor(n.X) == n.X:
                w.WriteStringValue(Real(n.X, opts));
                break;
            case NumberValue n:
                WriteDouble(w, n.X, opts);
                break;
            case IntegerValue i when otherBase:
                w.WriteStringValue(Whole(i.N, opts));
                break;
            case IntegerValue i when BigInteger.Abs(i.N) <= MaxSafe:
                w.WriteRawValue(i.N.ToString(Inv));
                break;
            case IntegerValue i:
                w.WriteStringValue(i.N.ToString(Inv));
                break;
            case BoolValue b:
                w.WriteBooleanValue(b.B);
                break;
            case NoneValue:
                w.WriteNullValue();
                break;
            case TextValue t:
                w.WriteStringValue(t.S);
                break;
            case ListValue list:
                w.WriteStartArray();
                foreach (var item in list.Items)
                {
                    WriteJson(w, item, opts);
                }
                w.WriteEndArray();
                break;
            case PointValue p:
                w.WriteStartArray();
                foreach (var c in p.Coords)
                {
                    WriteDouble(w, c, opts);
                }
                w.WriteEndArray();
                break;
            case RecordValue r:
                w.WriteStartObject();
                foreach (var (key, value) in r.Fields)
                {
                    w.WritePropertyName(key);
                    WriteJson(w, value, opts);
                }
                w.WriteEndObject();
                break;
        }
    }

    /// <summary>Throws if any number inside the value is NaN or infinite, so a bad result never reaches a script.</summary>
    public static void AssertFinite(Value v)
    {
        switch (v)
        {
            case NumberValue n when double.IsNaN(n.X):
                throw CalcException.Calculation("The result is undefined (not a number)");
            case NumberValue n when !double.IsFinite(n.X):
                throw CalcException.Calculation("The result is too large to represent (overflow)");
            case ListValue list:
                foreach (var item in list.Items)
                {
                    AssertFinite(item);
                }
                break;
            case PointValue p:
                foreach (var c in p.Coords)
                {
                    AssertFinite(c);
                }
                break;
            case RecordValue r:
                foreach (var f in r.Fields)
                {
                    AssertFinite(f.Value);
                }
                break;
        }
    }

    /// <summary>A double for further arithmetic (storing <c>ans</c>), or null for lists and text.</summary>
    public static double? ToDouble(Value v) => v switch
    {
        NumberValue n => n.X,
        IntegerValue i => (double)i.N,
        BoolValue b => b.B ? 1 : 0,
        _ => null,
    };
}
