using System.Reflection;
using CalcX.Core;
using CalcX.Expressions;
using CalcX.Operations;

namespace CalcX.Cli;

public static class App
{
    public static string Version { get; } =
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    private static CalcException UnknownOperation(string name)
    {
        var similar = Registry.Similar(name);
        return CalcException.Usage(
            $"Unknown operation '{name}'",
            similar.Count > 0
                ? $"Did you mean: {string.Join(", ", similar)}? Run 'calcx list' for all operations."
                : "Run 'calcx list' for all operations, or 'calcx help expressions' for expression syntax.");
    }

    /// <summary>Runs calcx with the given arguments (without the program name). Returns the exit code.</summary>
    public static async Task<int> RunAsync(IReadOnlyList<string> argv, IIo io)
    {
        var options = new Options();
        Session? session = null;
        try
        {
            Args.ApplyEnvironment(options, io.Environment);
            var (_, positionals, opFlags) = Args.Parse(argv, options);
            Args.Validate(options);
            session = new Session(io, options);
            var code = await RunAsync(session, positionals, opFlags);
            io.Flush();
            return code;
        }
        catch (PipeClosedException)
        {
            // calcx primes 10000000 | head: stop quietly, as other tools do.
            return session?.ExitCode() ?? ExitCodes.Success;
        }
        catch (OutputException e)
        {
            // A closed pipe (calcx primes 1000000 | head) never gets here: .NET ignores it. This is output lost
            // to a full disk or a file-size limit, so say so on stderr (stdout is what failed).
            io.Err($"calcx: can't write the output: {e.Message}\n");
            return Math.Max(session?.ExitCode() ?? 0, ExitCodes.Input);
        }
        catch (Exception e)
        {
            session ??= new Session(io, new Options { NoColor = options.NoColor, Output = options.Output == OutputMode.Json ? OutputMode.Json : OutputMode.Text });
            try
            {
                session.Fail(e);
            }
            catch (PipeClosedException)
            {
                return session.ExitCode();
            }
            catch (OutputException write)
            {
                io.Err($"calcx: can't write the output: {write.Message}\n");
                return Math.Max(session.ExitCode(), ExitCodes.Input);
            }
            return session.ExitCode();
        }
    }

    private static async Task<int> RunAsync(Session s, List<string> positionals, List<string> opFlags)
    {
        var io = s.Io;
        var options = s.Options;
        if (options.Version)
        {
            io.Out($"calcx {Version}\n");
            return ExitCodes.Success;
        }

        var first = positionals.FirstOrDefault();
        var command = first?.ToLowerInvariant();
        var rest = positionals.Skip(1).ToList();

        if (options.Help || command == "help")
        {
            var topic = command == "help" ? rest.FirstOrDefault() : first;
            io.Out(topic is null || (options.Help && Registry.Find(topic) is null && !Help.IsTopic(topic)) ? Help.Overview() : Help.For(topic));
            return ExitCodes.Success;
        }

        if (command == "__complete")
        {
            io.Out(string.Concat(Completion.Complete(rest.FirstOrDefault() ?? "").Select(c => c + "\n")));
            return ExitCodes.Success;
        }

        if (first is null)
        {
            if (opFlags.Count > 0)
            {
                throw CalcException.Usage($"Unrecognized option '--{opFlags[0]}'", "Run 'calcx --help' for options.");
            }
            // (All of them: script mode silently ignored --delimiter, --skip-invalid and --header; R7-CLI-4.)
            if (options.Input is not null || options.Column is not null || options.Field is not null || options.InputFormat is not null
                || options.Delimiter is not null || options.SkipInvalid || options.Header is not null || options.Strict)
            {
                // calcx -i data.csv, calcx --column a: input options need an operation (or map) to read them.
                throw CalcException.Usage("--input, --input-format, --column, --field, --delimiter, --skip-invalid, --header, --no-header and --strict need an operation or map to read the data", "Example: calcx sum -i data.csv --column price");
            }
            if (options.File is { } file)
            {
                RunScriptFile(s, file);
                return NothingChecked(s) ?? s.ExitCode();
            }
            if (!io.StdinIsTerminal)
            {
                s.RunScript(io.Stdin, "stdin");
                return NothingChecked(s) ?? s.ExitCode();
            }
            if (options.Check)
            {
                // calcx --check on a terminal: an expression is needed, not a prompt.
                throw CalcException.Usage("Nothing to evaluate: give an expression or an operation", "Example: calcx --check \"2 > 1\"");
            }
            return await Repl.RunAsync(s);
        }

        if (Registry.Commands.Contains(command!))
        {
            return RunCommand(s, command!, rest, opFlags);
        }

        if (options.File is not null)
        {
            throw CalcException.Usage("--file evaluates a whole file; it takes no other arguments");
        }

        if (Registry.Find(first) is { } op && !Session.LooksLikeExpression(positionals, s.Ctx))
        {
            s.RunOperation(op, first, rest, opFlags, allowStdin: true);
            return s.ExitCode();
        }
        if (Registry.Removed.TryGetValue(first, out var replacement))
        {
            throw CalcException.Usage(replacement);
        }
        if (opFlags.Count > 0)
        {
            throw CalcException.Usage($"Unrecognized option '--{opFlags[0]}'", "Run 'calcx --help' for options.");
        }
        if (options.Input is not null || options.Column is not null || options.Field is not null || options.InputFormat is not null
            || options.Delimiter is not null || options.SkipInvalid || options.Header is not null || options.Strict)
        {
            // Input options with a plain expression would be ignored: say so, the same way everywhere.
            throw CalcException.Usage("--input, --input-format, --column, --field, --delimiter, --skip-invalid, --header, --no-header and --strict need an operation or map to read the data", "Example: calcx sum -i data.csv --column price");
        }

        // An expression: calcx "2 + 2", calcx 2 + 2, calcx "sqrt(2)".
        if (positionals.Count > 1 && Session.IsName(first) && !Session.LooksLikeExpression(positionals, s.Ctx))
        {
            throw UnknownOperation(first);
        }
        Value value;
        try
        {
            CheckArgumentBoundaries(positionals);
            value = Evaluator.Run(Parser.ParseProgram(string.Join(' ', positionals), s.Ctx), s.Ctx, s.Print);
        }
        catch (CalcException e) when (positionals.Count == 1 && Session.IsName(first) && e.Message.StartsWith("Unknown name", StringComparison.Ordinal))
        {
            throw UnknownOperation(first);
        }
        s.Print(value);
        return s.ExitCode();
    }

    /// <summary>--check over a script that produced no result (empty stdin): an error, never "true".</summary>
    private static int? NothingChecked(Session s)
    {
        if (!s.Options.Check || s.Results > 0 || s.ExitCode() != ExitCodes.Success)
        {
            return null;
        }
        s.Fail(CalcException.Usage("Nothing to check: the input had no expressions", "Pipe at least one expression, e.g. echo \"$x > 2\" | calcx --check"));
        return s.ExitCode();
    }

    /// <summary>
    /// Separate arguments are joined with spaces (calcx 2 + 2), but where one ends with a value and the next starts
    /// with one, the space would be implicit multiplication: 'sqrt(4)' 'sqrt(9)' gave 6. Refuse that instead.
    /// </summary>
    private static void CheckArgumentBoundaries(List<string> args)
    {
        for (var i = 1; i < args.Count; i++)
        {
            List<Token> before, after;
            try
            {
                (before, after) = (Lexer.Tokenize(args[i - 1]), Lexer.Tokenize(args[i]));
            }
            catch (CalcException)
            {
                return; // the parser reports it
            }
            // A value then a signed number (calcx $a $b with b = -3): subtracting silently is a guess at what two
            // values meant (R5-PU-6). Spaced (5 - 3) or quoted ('5-3') is clear.
            var arg = args[i];
            if (before.Count > 0 && before[^1].Kind is TokenKind.Number or TokenKind.RightParen
                && arg.Length > 1 && arg[0] is '-' or '+' && (char.IsAsciiDigit(arg[1]) || arg[1] is '.' or '('))
            {
                // The whole command line with the operator spaced, in double quotes (which cmd.exe, PowerShell and POSIX
                // shells all accept; single quotes fail in cmd), and only when its parentheses balance (R7-CLI-7,
                // R7-ENG-9: 1e3 / 2 -1 suggested '2 - 1').
                var spaced = string.Join(' ', args.Take(i).Append($"{arg[0]} {arg[1..]}").Concat(args.Skip(i + 1)));
                var balanced = spaced.Count(c => c == '(') == spaced.Count(c => c == ')');
                throw CalcException.Usage(
                    $"'{Core.Format.Elide(args[i - 1], 30)}' and '{Core.Format.Elide(arg, 30)}' are separate arguments: a value and a signed number",
                    balanced && spaced.Length <= 80 && !spaced.Contains('"')
                        ? $"For arithmetic, quote it with spaces around the operator: calcx \"{spaced}\""
                        : "For arithmetic, quote the whole expression, with spaces around the operator.");
            }
            if (before.Count > 0 && after.Count > 0
                && before[^1].Kind is TokenKind.Number or TokenKind.Identifier or TokenKind.RightParen
                && after[0].Kind is TokenKind.Number or TokenKind.Identifier or TokenKind.LeftParen
                && !(before[^1].Kind == TokenKind.Identifier && Registry.Find(before[^1].Text) is not null))
            {
                throw CalcException.Usage(
                    $"'{Core.Format.Elide(args[i - 1], 30)}' and '{Core.Format.Elide(args[i], 30)}' are separate arguments; calcx joins arguments into one expression, where they would run together",
                    args.Any(IsUnitWord) && args.Contains("to")
                        ? $"To convert units: calcx convert {string.Join(' ', args.Where(a => a != "to"))}"
                        : "Quote one expression (calcx \"2 pi r\"), separate several with ';' (calcx \"sqrt(4); sqrt(9)\"), or pipe them one per line.");
            }
        }
    }

    private static bool IsUnitWord(string word)
    {
        try
        {
            Units.Find(word);
            return word.Any(char.IsLetter);
        }
        catch (CalcException)
        {
            return false;
        }
    }

    private static void RunScriptFile(Session s, string file)
    {
        if (file == "-")
        {
            s.RunScript(s.Io.Stdin, "stdin");
            return;
        }
        if (Directory.Exists(file))
        {
            throw CalcException.Usage($"{file} is a directory");
        }
        if (!File.Exists(file))
        {
            throw CalcException.Usage($"File not found: {file}");
        }
        using var reader = new StreamReader(new Input.LimitedStream(File.OpenRead(file), Limits.InputBytes, file));
        s.RunScript(reader, file);
    }

    private static int RunCommand(Session s, string command, List<string> args, List<string> opFlags)
    {
        var io = s.Io;
        if (opFlags.Count > 0)
        {
            throw CalcException.Usage($"Unrecognized option '--{opFlags[0]}'");
        }
        switch (command)
        {
            case "version":
                io.Out($"calcx {Version}\n");
                return ExitCodes.Success;
            case "map":
                s.RunMap(args);
                return s.ExitCode();
            case "list":
                io.Out(Help.ListOperations(args.FirstOrDefault(), s.Mode == OutputMode.Json));
                return ExitCodes.Success;
            case "units":
                io.Out(Help.ListUnits(args.FirstOrDefault(), s.Mode == OutputMode.Json));
                return ExitCodes.Success;
            case "completion":
                if (args.Count != 1)
                {
                    throw CalcException.Usage("Usage: calcx completion <bash|zsh|fish|pwsh>");
                }
                io.Out(Completion.Script(args[0]));
                return ExitCodes.Success;
            default: // batch
                // calcx 1.x: calcx batch <operation> <file> [--format f] [--column c] [--field f] [--delimiter d]
                if (args.Count != 2)
                {
                    throw CalcException.Usage("Usage: calcx batch <operation> <file>", "Prefer: calcx <operation> --input <file>");
                }
                var op = Registry.Find(args[0]) ?? throw UnknownOperation(args[0]);
                if (op.ListParam is null)
                {
                    throw CalcException.Usage($"{op.Name} doesn't take a list of numbers");
                }
                s.Options.Input = args[1];
                s.RunOperation(op, args[0], [], [], allowStdin: false);
                return s.ExitCode();
        }
    }
}
