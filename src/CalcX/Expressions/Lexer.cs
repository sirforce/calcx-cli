using System.Globalization;
using System.Numerics;
using CalcX.Core;

namespace CalcX.Expressions;

public enum TokenKind
{
    Number,
    Identifier,
    Operator,
    LeftParen,
    RightParen,
    Comma,
    Semicolon,
    Assign,
}

/// <summary>
/// A token; Position is the 1-based column, for error messages. SpaceBefore says whether white space separates it
/// from the previous token: "2a" is a tight product, "2 a" a spaced one (see <see cref="Parser"/>).
/// </summary>
public readonly record struct Token(TokenKind Kind, string Text, int Position, double Value = 0, bool SpaceBefore = false);

public static class Lexer
{
    // Longest operators first, so "**" wins over "*" and "<=" over "<".
    private static readonly string[] Operators =
        ["**", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "+", "-", "*", "/", "%", "^", "!", "&", "|", "~", "<", ">"];

    private static bool IsIdentifierStart(char c) => char.IsAsciiLetter(c) || c is '_' or 'π' or 'τ' or 'φ';

    private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || char.IsAsciiDigit(c);

    /// <summary>Removes digit-group underscores, rejecting misplaced ones ("1__0", "1_", "_.5").</summary>
    private static string StripUnderscores(string raw, int position)
    {
        if (raw.EndsWith('_') || raw.StartsWith('_') || raw.Contains("__", StringComparison.Ordinal)
            || raw.Contains("_.", StringComparison.Ordinal) || raw.Contains("._", StringComparison.Ordinal)
            || raw.Contains("_e", StringComparison.OrdinalIgnoreCase) || raw.Contains("e_", StringComparison.OrdinalIgnoreCase))
        {
            throw CalcException.Usage($"Misplaced '_' in number '{raw}' at position {position}");
        }
        return raw.Replace("_", "", StringComparison.Ordinal);
    }

    /// <summary>
    /// The text from the next line that isn't blank or a # comment: a comment between two lines doesn't end a
    /// continuation (1⏎# c⏎+ 2 printed 1 and 2; R6-CLI-2).
    /// </summary>
    private static ReadOnlySpan<char> NextCodeLine(ReadOnlySpan<char> rest)
    {
        while (true)
        {
            rest = rest.TrimStart();
            if (rest.Length == 0 || rest[0] != '#')
            {
                return rest;
            }
            var end = rest.IndexOf('\n');
            rest = end < 0 ? [] : rest[(end + 1)..];
        }
    }

    /// <summary>Whether a line starts like the rest of the line above: a binary operator, or a sign and a space.</summary>
    public static bool ContinuesLine(ReadOnlySpan<char> line) =>
        line.Length > 0 && (("*/^%&|<>=".Contains(line[0]) && !line.StartsWith("=="))
            || (line[0] is '+' or '-' && line.Length > 1 && char.IsWhiteSpace(line[1])));

    /// <summary>
    /// Whether text ends mid-expression, so the next line belongs to it: inside parentheses, or after an operator,
    /// a comma or '='. (Scripts read line by line join such lines, as one argument does.)
    /// </summary>
    /// <summary>Opening minus closing parentheses in text (comments included; only joining scripts uses it).</summary>
    public static int ParenDepth(string text)
    {
        var depth = 0;
        foreach (var c in text.AsSpan(0, text.IndexOf('#') is var hash and >= 0 ? hash : text.Length))
        {
            depth += c == '(' ? 1 : c == ')' ? -1 : 0;
        }
        return depth;
    }

    public static bool EndsIncomplete(string text)
    {
        // Most lines end with a value and balance their parentheses: settle those without tokenizing (scripts
        // check every line; tokenizing them all cost 75% of script throughput).
        var trimmed = text.AsSpan().TrimEnd();
        if (trimmed.Length == 0)
        {
            return false;
        }
        var open = 0;
        foreach (var c in trimmed)
        {
            open += c == '(' ? 1 : c == ')' ? -1 : 0;
        }
        if (open <= 0 && !"+-*/^&|<>=,(".Contains(trimmed[^1]) && !trimmed.Contains('#'))
        {
            return false;
        }
        List<Token> tokens;
        try
        {
            tokens = Tokenize(text);
        }
        catch (CalcException)
        {
            return false; // the parser reports it
        }
        var depth = tokens.Count(t => t.Kind == TokenKind.LeftParen) - tokens.Count(t => t.Kind == TokenKind.RightParen);
        return tokens.Count > 0 && (depth > 0
            || tokens[^1].Kind is TokenKind.Comma or TokenKind.LeftParen or TokenKind.Assign
            // Not after %: eta = 72% is a percentage typed by habit, and continuing made it 72 % (the next line)
            // silently (R6-ENG-2); left alone it gets the "% is the remainder operator" refusal.
            || (tokens[^1].Kind == TokenKind.Operator && tokens[^1].Text is not ("!" or "%")));
    }

    public static List<Token> Tokenize(string source)
    {
        if (source.Length > Limits.ExpressionLength)
        {
            throw CalcException.Usage($"The expression is longer than {Limits.Show(Limits.ExpressionLength)} characters");
        }
        var tokens = new List<Token>();
        var i = 0;
        var openParens = 0;
        while (i < source.Length)
        {
            var c = source[i];
            var pos = i + 1;

            if (c == '\n')
            {
                // A newline separates statements, as ';' does ("f(x) = …" and "f(2)" on two lines are two
                // statements), unless the expression clearly continues: inside parentheses, after an operator,
                // comma or '=', or before a binary operator on the next line (1\n+ 2 is 3, as in bc). A sign
                // continues only with a space after it: "- 5" goes on, "-5" is a negative number (100\n+ 20\n- 5
                // gave -5; R5-CLI-2).
                var depth = openParens; // kept as tokens are added: counting them at every newline was quadratic (R6-SEC-2)
                var previous = tokens.Count > 0 ? tokens[^1] : (Token?)null;
                var next = NextCodeLine(source.AsSpan(i + 1));
                var continues = depth > 0
                    || previous is null
                    || previous.Value.Kind is TokenKind.Comma or TokenKind.LeftParen or TokenKind.Assign or TokenKind.Semicolon
                    || (previous.Value.Kind == TokenKind.Operator && previous.Value.Text is not ("!" or "%"))
                    || ContinuesLine(next);
                if (!continues)
                {
                    tokens.Add(new Token(TokenKind.Semicolon, "\n", pos)); // a line break, named as such in errors
                }
                i++;
                continue;
            }
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            // Comments run to the end of the line (useful in script files).
            if (c == '#')
            {
                while (i < source.Length && source[i] != '\n')
                {
                    i++;
                }
                continue;
            }

            // Prefixed integers: 0x1F, 0b1010, 0o17.
            if (c == '0' && i + 1 < source.Length && "xXbBoO".Contains(source[i + 1], StringComparison.Ordinal))
            {
                var kind = char.ToLowerInvariant(source[i + 1]);
                var radix = kind == 'x' ? 16 : kind == 'b' ? 2 : 8;
                var j = i + 2;
                while (j < source.Length && (source[j] == '_' || IsDigitIn(source[j], radix)))
                {
                    j++;
                }
                var raw = source[(i + 2)..j];
                if (raw.Length == 0 || (j < source.Length && IsIdentifierPart(source[j])))
                {
                    var name = radix == 16 ? "hexadecimal" : radix == 2 ? "binary" : "octal";
                    throw CalcException.Usage($"Invalid {name} number '{source[i..Math.Min(j + 1, source.Length)]}' at position {pos}");
                }
                var value = Integers.FromBase(StripUnderscores(raw, pos), radix)!.Value;
                // Beyond 2^53 the double is approximate; integer contexts re-read the exact text.
                tokens.Add(new Token(TokenKind.Number, source[i..j], pos, (double)value));
                i = j;
                continue;
            }

            // Decimal numbers: 42, 3.14, .5, 1e-9, 1_000_000.
            if (char.IsAsciiDigit(c) || (c == '.' && i + 1 < source.Length && char.IsAsciiDigit(source[i + 1])))
            {
                var j = i;
                while (j < source.Length && (char.IsAsciiDigit(source[j]) || source[j] == '_'))
                {
                    j++;
                }
                if (j < source.Length && source[j] == '.')
                {
                    j++;
                    while (j < source.Length && (char.IsAsciiDigit(source[j]) || source[j] == '_'))
                    {
                        j++;
                    }
                }
                // An exponent only when digits follow, so "2e" is 2·e and "3pi" is 3·pi.
                if (j < source.Length && source[j] is 'e' or 'E')
                {
                    var k = j + 1;
                    if (k < source.Length && source[k] is '+' or '-')
                    {
                        k++;
                    }
                    if (k < source.Length && char.IsAsciiDigit(source[k]))
                    {
                        j = k;
                        while (j < source.Length && (char.IsAsciiDigit(source[j]) || source[j] == '_'))
                        {
                            j++;
                        }
                    }
                }
                if (j < source.Length && source[j] == '.')
                {
                    throw CalcException.Usage($"Invalid number '{source[i..(j + 1)]}' at position {pos}");
                }
                // "5e" or "1.5e" followed by nothing more: an unfinished exponent, not 5·e.
                if (j < source.Length && source[j] is 'e' or 'E' && (j + 1 == source.Length || !IsIdentifierPart(source[j + 1])))
                {
                    throw CalcException.Usage(
                        $"'{source[i..(j + 1)]}' at position {pos} has an unfinished exponent",
                        $"Write the exponent ({source[i..j]}e3, {source[i..j]}e-3), or {source[i..j]}*e to multiply by Euler's number.");
                }
                var text = source[i..j];
                var clean = StripUnderscores(text, pos);
                if (!double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                {
                    throw CalcException.Usage($"Invalid number '{text}' at position {pos}");
                }
                if (double.IsInfinity(value))
                {
                    throw CalcException.Calculation($"{text} is too large to represent (above 1.8e308)");
                }
                if (value == 0 && clean.TakeWhile(c => c is not ('e' or 'E')).Any(c => c is >= '1' and <= '9'))
                {
                    throw CalcException.Calculation($"{text} is too small to represent (below 5e-324)");
                }
                tokens.Add(new Token(TokenKind.Number, text, pos, value));
                i = j;
                continue;
            }

            if (IsIdentifierStart(c))
            {
                var j = i + 1;
                while (j < source.Length && IsIdentifierPart(source[j]))
                {
                    j++;
                }
                tokens.Add(new Token(TokenKind.Identifier, source[i..j], pos));
                i = j;
                continue;
            }

            var single = c switch
            {
                '(' => TokenKind.LeftParen,
                ')' => TokenKind.RightParen,
                ',' => TokenKind.Comma,
                ';' => TokenKind.Semicolon,
                _ => (TokenKind?)null,
            };
            if (single is { } kindOfPunctuation)
            {
                openParens += kindOfPunctuation == TokenKind.LeftParen ? 1 : kindOfPunctuation == TokenKind.RightParen ? -1 : 0;
                tokens.Add(new Token(kindOfPunctuation, c.ToString(), pos));
                i++;
                continue;
            }

            var op = Operators.FirstOrDefault(o => string.CompareOrdinal(source, i, o, 0, o.Length) == 0);
            if (op is not null)
            {
                tokens.Add(new Token(TokenKind.Operator, op, pos));
                i += op.Length;
                continue;
            }
            if (c == '=')
            {
                tokens.Add(new Token(TokenKind.Assign, "=", pos));
                i++;
                continue;
            }

            // Unicode operators people paste from documents.
            var unicode = c switch
            {
                '×' or '·' => "*",
                '÷' => "/",
                '−' => "-",
                '≤' => "<=",
                '≥' => ">=",
                '≠' => "!=",
                _ => null,
            };
            if (unicode is not null)
            {
                tokens.Add(new Token(TokenKind.Operator, unicode, pos));
                i++;
                continue;
            }

            var shown = char.IsControl(c) || char.IsSurrogate(c) || c is >= '⁦' and <= '⁩' or >= '‪' and <= '‮'
                ? $"U+{(int)c:X4}"
                : $"'{c}'";
            throw CalcException.Usage($"Unexpected character {shown} at position {pos}");
        }
        for (var k = 0; k < tokens.Count; k++)
        {
            var at = tokens[k].Position - 2;
            if (at >= 0 && char.IsWhiteSpace(source[at]))
            {
                tokens[k] = tokens[k] with { SpaceBefore = true };
            }
        }
        return tokens;
    }

    private static bool IsDigitIn(char c, int radix)
    {
        var d = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiLetter(c) ? char.ToLowerInvariant(c) - 'a' + 10 : 99;
        return d < radix;
    }

    /// <summary>The exact integer a number token denotes, if it denotes one (0xff, 1_000, 1e21, 2.5e3).</summary>
    public static BigInteger? ExactInteger(string text)
    {
        var t = text.Replace("_", "", StringComparison.Ordinal);
        if (t.Length > 2 && t[0] == '0' && "xXbBoO".Contains(t[1], StringComparison.Ordinal))
        {
            var radix = char.ToLowerInvariant(t[1]) switch { 'x' => 16, 'b' => 2, _ => 8 };
            return Integers.FromBase(t[2..], radix);
        }
        if (t.All(char.IsAsciiDigit))
        {
            return BigInteger.Parse(t, CultureInfo.InvariantCulture);
        }
        // Scientific notation (6.02e23, 1e21) denotes a measured, approximate value: a double, not an exact integer.
        return null;
    }
}
