using CalcX.Core;

namespace CalcX.Expressions;

public abstract record Node;

public sealed record NumberNode(double Value, string Text) : Node
{
    private System.Numerics.BigInteger? _exact;
    private bool _parsed;

    /// <summary>
    /// The literal's exact integer value (null if it isn't one), parsed once: re-parsing a 10,000-digit literal
    /// at every step of a recursion was uncharged work (R5-SEC-3).
    /// </summary>
    public System.Numerics.BigInteger? Exact
    {
        get
        {
            if (!_parsed)
            {
                (_exact, _parsed) = (Lexer.ExactInteger(Text), true);
            }
            return _exact;
        }
    }
}

public sealed record NameNode(string Name, int Position) : Node;

public sealed record UnaryNode(string Op, Node Argument) : Node;

public sealed record FactorialNode(Node Argument) : Node;

public sealed record BinaryNode(string Op, Node Left, Node Right) : Node;

public sealed record CallNode(string Name, IReadOnlyList<Node> Arguments, int Position) : Node;

/// <summary>name(args) where name isn't built in: a user-defined function, resolved when evaluated.</summary>
public sealed record ApplyNode(string Name, IReadOnlyList<Node> Arguments, int Position) : Node;

public abstract record Statement;

public sealed record ExpressionStatement(Node Expression) : Statement;

public sealed record AssignStatement(string Name, Node Expression, int Position) : Statement;

/// <summary>f(x, y) = expression</summary>
public sealed record FunctionStatement(string Name, IReadOnlyList<string> Parameters, Node Body, int Position) : Statement;

/// <summary>
/// Recursive-descent parser. Operator precedence, lowest first (as in Python, comparisons bind looser than
/// bitwise operators):
///
///   ||   &amp;&amp;   &lt; &lt;= &gt; &gt;= == !=   |   &amp;   &lt;&lt; &gt;&gt;   + -   * / %   implicit ×   unary - + ~ !   ^ **   postfix !
///
/// <c>^</c> and <c>**</c> are right-associative and bind tighter than a leading minus: -2^2 = -4, 2^-1 = 0.5. A
/// signed exponent takes the whole tight product after it: e^-2x = e^(-2x), as in e^-kt.
///
/// Implicit multiplication written without a space binds tighter than * and /, as in written math:
/// 1/2a = 1/(2a), 1/2pi = 1/(2π). With a space it is an ordinary *, as in textbook formulas:
/// 1/2 rho v^2 = ρv²/2, pi/4 D^2 = πD²/4, (g-1)/2 M^2 = (γ−1)M²/2.
///
/// name(…) is a call when name is a function, and a product when name is a variable, constant or parameter:
/// a(n2/n1)^3 = a·(n2/n1)³, pi(2)^2 = 4π.
/// </summary>
public sealed class Parser
{
    private static readonly string[][] Levels =
    [
        ["||"],
        ["&&"],
        ["<", "<=", ">", ">=", "==", "!="],
        ["|"],
        ["&"],
        ["<<", ">>"],
        ["+", "-"],
        ["*", "/", "%"],
    ];

    private readonly List<Token> _tokens;
    private readonly Context? _ctx;
    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _functions = new(StringComparer.Ordinal);
    private readonly HashSet<Node> _grouped = new(ReferenceEqualityComparer.Instance);
    private IReadOnlyList<string> _parameters = [];
    private int _index;
    private int _depth;

    private Parser(List<Token> tokens, Context? ctx, IEnumerable<string>? values)
    {
        _tokens = tokens;
        _ctx = ctx;
        if (values is not null)
        {
            _values.UnionWith(values);
        }
    }

    /// <summary>
    /// Parses statements separated by ';', e.g. "r = 3; pi * r^2". The context's variables and functions (and
    /// <paramref name="values"/>, extra names known to be numbers) decide whether name(…) is a call or a product.
    /// </summary>
    public static List<Statement> ParseProgram(string source, Context? ctx = null, IEnumerable<string>? values = null) =>
        new Parser(Lexer.Tokenize(source), ctx, values).Program();

    /// <summary>Parses a single expression (no assignments).</summary>
    public static Node ParseExpression(string source, Context? ctx = null, IEnumerable<string>? values = null)
    {
        var statements = ParseProgram(source, ctx, values);
        if (statements is not [ExpressionStatement { Expression: var e }])
        {
            throw CalcException.Usage("Expected a single expression");
        }
        return e;
    }

    private Token? Peek(int offset = 0) =>
        _index + offset >= 0 && _index + offset < _tokens.Count ? _tokens[_index + offset] : null;

    private Token Next() => _tokens[_index++];

    private static string Describe(Token? t) => t is { } token
        ? token.Text == "\n" ? $"end of line at position {token.Position}" : $"'{token.Text}' at position {token.Position}"
        : "the end of the expression";

    private bool IsOperator(string op, int offset = 0) => Peek(offset) is { Kind: TokenKind.Operator } t && t.Text == op;

    private void Expect(TokenKind kind, string what)
    {
        var t = Peek();
        if (t?.Kind != kind)
        {
            throw CalcException.Usage($"Expected {what} but found {Describe(t)}", Hint(t));
        }
        _index++;
    }

    private void Enter()
    {
        // The depth limit, and the stack itself: each level is about 15 frames, and threads other than the main
        // one (a test runner's, say) have smaller stacks.
        if (++_depth > Limits.ExpressionDepth || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            throw CalcException.Usage($"The expression is nested more than {Limits.ExpressionDepth} levels deep");
        }
    }

    private string? Hint(Token? t)
    {
        // (At the end of a line too: 72%⏎3 said "Unexpected ';'", the newline's own separator; R7-CLI-3.)
        if ((t is null || t is { Kind: TokenKind.Semicolon }) && Peek(-1) is { Kind: TokenKind.Operator, Text: "%" })
        {
            return "'%' is the remainder operator, not percent: write 6.5% as 0.065 or 6.5/100.";
        }
        if (t is { Kind: TokenKind.Number } && Peek(-1) is { Kind: TokenKind.Number })
        {
            return "Put an operator between the numbers, e.g. \"2 * 3\". To apply an operation, name it first: calcx add 2 3";
        }
        if (t is { Kind: TokenKind.RightParen })
        {
            return "Check that the parentheses are balanced.";
        }
        if (t is { Kind: TokenKind.Operator } op && t.Value.Text != "-")
        {
            return $"A number or name is missing before '{op.Text}'.";
        }
        return null;
    }

    private List<Statement> Program()
    {
        var statements = new List<Statement>();
        while (_index < _tokens.Count)
        {
            if (Peek()?.Kind == TokenKind.Semicolon)
            {
                _index++;
                continue;
            }
            statements.Add(Statement());
            var t = Peek();
            if (t is { } next && next.Kind != TokenKind.Semicolon)
            {
                throw CalcException.Usage($"Unexpected {Describe(t)}", Hint(t));
            }
        }
        if (statements.Count == 0)
        {
            throw CalcException.Usage("The expression is empty");
        }
        return statements;
    }

    private Statement Statement()
    {
        if (Peek() is { Kind: TokenKind.Identifier } name && Peek(1)?.Kind == TokenKind.Assign)
        {
            _index += 2;
            var value = Expression();
            _values.Add(name.Text);
            _functions.Remove(name.Text);
            return new AssignStatement(name.Text, value, name.Position);
        }
        if (Peek() is { Kind: TokenKind.Identifier } fn && Peek(1)?.Kind == TokenKind.LeftParen && IsDefinition())
        {
            // f(x, y) = body
            _index += 2;
            var parameters = new List<string>();
            while (Peek() is { Kind: TokenKind.Identifier } p)
            {
                if (parameters.Contains(p.Text))
                {
                    throw CalcException.Usage($"{fn.Text}() names the parameter '{p.Text}' twice");
                }
                parameters.Add(p.Text);
                _index++;
                if (Peek()?.Kind == TokenKind.Comma)
                {
                    _index++;
                }
            }
            _index += 2; // ')' '='
            _functions.Add(fn.Text); // before the body, so it can call itself
            _parameters = parameters;
            try
            {
                return new FunctionStatement(fn.Text, parameters, Expression(), fn.Position);
            }
            finally
            {
                _parameters = [];
            }
        }
        return new ExpressionStatement(Expression());
    }

    /// <summary>Whether the tokens from here read "name ( a , b ) =": a function definition.</summary>
    private bool IsDefinition()
    {
        var i = _index + 2;
        var expectName = true;
        while (i < _tokens.Count)
        {
            var t = _tokens[i];
            if (expectName && t.Kind == TokenKind.Identifier)
            {
                expectName = false;
            }
            else if (!expectName && t.Kind == TokenKind.Comma)
            {
                expectName = true;
            }
            else if (t.Kind == TokenKind.RightParen && (!expectName || i == _index + 2))
            {
                return i + 1 < _tokens.Count && _tokens[i + 1].Kind == TokenKind.Assign;
            }
            else
            {
                return false;
            }
            i++;
        }
        return false;
    }

    private Node Expression() => Binary(0);

    private Node Binary(int level)
    {
        if (level == Levels.Length)
        {
            return Implicit();
        }
        var left = Binary(level + 1);
        var multiplicative = level == Levels.Length - 1;
        var comparison = Levels[level].Contains("==");
        while (true)
        {
            var t = Peek();
            if (t is { Kind: TokenKind.Operator } op && Levels[level].Contains(op.Text))
            {
                if (comparison && left is BinaryNode { Op: "<" or "<=" or ">" or ">=" or "==" or "!=" } && !_grouped.Contains(left))
                {
                    // 3 > 2 > 1 would compare true with 1: refuse rather than surprise.
                    throw CalcException.Usage($"Chained comparison at {Describe(t)}", "Write it with &&, e.g. a < b && b < c.");
                }
                _index++;
                left = new BinaryNode(op.Text, left, Binary(level + 1));
            }
            else if (multiplicative && t?.Kind is TokenKind.Identifier or TokenKind.LeftParen)
            {
                // A spaced implicit product, "1/2 rho v^2": an ordinary *, left to right (documented: to divide by
                // several factors, write a/(b c)). No note: it would fire on the textbook forms this rule is for.
                left = new BinaryNode("*", left, Binary(level + 1));
            }
            else
            {
                return left;
            }
        }
    }

    /// <summary>
    /// Implicit multiplication without a space: 2pi, 3x^2, 2(1 + 3), (a + b)(a - b). It binds tighter than * and
    /// /, so a/2b is a/(2b). A space ends it (see <see cref="Binary"/>).
    /// </summary>
    private Node Implicit()
    {
        var left = Unary();
        while (Peek() is { Kind: TokenKind.Identifier or TokenKind.LeftParen, SpaceBefore: false })
        {
            left = new BinaryNode("*", left, Power());
        }
        return left;
    }

    private Node Unary()
    {
        if (Peek() is { Kind: TokenKind.Operator, Text: "-" or "+" or "~" or "!" } t)
        {
            _index++;
            Enter();
            var argument = Unary();
            _depth--;
            return new UnaryNode(t.Text, argument);
        }
        return Power();
    }

    private Node Power()
    {
        var b = Postfix();
        if (IsOperator("^") || IsOperator("**"))
        {
            _index++;
            Enter();
            // Right-associative, and allows 2^-1. A signed exponent takes the tight product after it: e^-2x = e^(-2x).
            var exponent = Peek() is { Kind: TokenKind.Operator, Text: "-" or "+" } sign ? SignedExponent(sign) : Unary();
            _depth--;
            return new BinaryNode("^", b, exponent);
        }
        return b;
    }

    private UnaryNode SignedExponent(Token sign)
    {
        _index++;
        Enter();
        var operand = Implicit();
        _depth--;
        return new UnaryNode(sign.Text, operand);
    }

    /// <summary>Whether name(…) means name × (…): name is a parameter, variable or constant, not a function.</summary>
    private bool IsValueName(string name)
    {
        if (_parameters.Contains(name))
        {
            return true;
        }
        if (_functions.Contains(name) || (_ctx?.Functions.ContainsKey(name) ?? false))
        {
            return false;
        }
        return _values.Contains(name) || (_ctx?.Variables.ContainsKey(name) ?? false) || Functions.Constants.ContainsKey(name);
    }

    private Node Postfix()
    {
        var node = Primary();
        // '!' after an operand is a factorial, unless an operand follows (then it's a prefix "not").
        while (IsOperator("!") && Peek(1)?.Kind is not (TokenKind.Number or TokenKind.Identifier or TokenKind.LeftParen))
        {
            _index++;
            node = new FactorialNode(node);
        }
        return node;
    }

    private Node Primary()
    {
        var t = Peek() ?? throw CalcException.Usage("The expression ends too early: a number or name is missing at the end", Hint(null));
        switch (t.Kind)
        {
            case TokenKind.Number:
                _index++;
                return new NumberNode(t.Value, t.Text);
            case TokenKind.Identifier:
                _index++;
                if (Peek()?.Kind == TokenKind.LeftParen && (Functions.IsFunction(t.Text) || t.Text == "if"))
                {
                    return Call(t);
                }
                if (Peek()?.Kind == TokenKind.LeftParen && IsValueName(t.Text))
                {
                    // A number times a parenthesis: a(0.5)^3 = a·0.5³. Implicit multiplication takes the parenthesis.
                    return new NameNode(t.Text, t.Position);
                }
                if (Peek()?.Kind == TokenKind.LeftParen)
                {
                    // name(args) that isn't built in: a user function, or (resolved when evaluated) a variable
                    // defined later times a parenthesis.
                    var call = Call(t);
                    return new ApplyNode(call.Name, call.Arguments, call.Position);
                }
                return new NameNode(t.Text, t.Position);
            case TokenKind.LeftParen:
                _index++;
                Enter();
                var inner = Expression();
                _depth--;
                Expect(TokenKind.RightParen, "')'");
                _grouped.Add(inner); // (1 > 2) == (3 > 4) is explicit, not a chained comparison
                return inner;
            default:
                throw CalcException.Usage($"Unexpected {Describe(t)}", Hint(t));
        }
    }

    private CallNode Call(Token name)
    {
        Expect(TokenKind.LeftParen, "'('");
        Enter();
        var args = new List<Node>();
        if (Peek()?.Kind != TokenKind.RightParen)
        {
            while (true)
            {
                args.Add(Expression());
                if (Peek()?.Kind != TokenKind.Comma)
                {
                    break;
                }
                _index++;
            }
        }
        _depth--;
        Expect(TokenKind.RightParen, $"')' to close {name.Text}(");
        return new CallNode(name.Text, args, name.Position);
    }
}
