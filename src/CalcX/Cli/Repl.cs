using System.Text;
using CalcX.Core;
using CalcX.Expressions;
using CalcX.Operations;

namespace CalcX.Cli;

/// <summary>Interactive mode.</summary>
public static class Repl
{
    private const int HistoryLimit = 1000;

    private const string MetaHelp = """
        Interactive mode

          Type an expression (2^10, r = 3, pi * r^2) or an operation (sqrt 2, convert 5 km mi, fib --sequence 10).
          'ans' is the previous result. Tab completes names; ↑/↓ recall history (filtered by what you've typed);
          Ctrl+C clears the line; Ctrl+D or :quit exits.

          :help [topic]          this help, or help for an operation or topic (expressions, scripting, units)
          list, units            operations and units (also :list, :units)
          :vars                  list variables and the functions you defined
          :reset                 forget all variables and functions
          :clear                 clear the screen
          :degrees, :radians     angle unit for trigonometry
          :precision <n|off>     round results to n decimal places
          :output <mode>         auto, text, raw or json
          :history [n]           the last n lines (default 20)
          :quit                  exit (also :q, exit, quit)

        """;

    /// <summary>History file; null when history is off (CALCX_HISTORY=0 or --no-history).</summary>
    public static string? HistoryPath(IReadOnlyDictionary<string, string?> env, bool noHistory)
    {
        // CALC_HISTORY=0 from before the rename to calcx still turns history off: a privacy setting shouldn't lapse.
        var setting = env.GetValueOrDefault("CALCX_HISTORY") ?? env.GetValueOrDefault("CALC_HISTORY");
        if (noHistory || setting?.ToLowerInvariant() is "0" or "off" or "no" or "false")
        {
            return null;
        }
        if (env.GetValueOrDefault("CALCX_HOME") is { Length: > 0 } home)
        {
            return Path.Combine(home, "history");
        }
        if (OperatingSystem.IsWindows())
        {
            var local = env.GetValueOrDefault("LOCALAPPDATA") ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, "calcx", "history");
        }
        var state = env.GetValueOrDefault("XDG_STATE_HOME") is { Length: > 0 } xdg
            ? xdg
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "state");
        return Path.Combine(state, "calcx", "history");
    }

    private static bool IsSymlink(string path) => new FileInfo(path).LinkTarget is not null;

    /// <summary>Loads history, ignoring anything that isn't a plain file of reasonable size.</summary>
    public static List<string> LoadHistory(string? path)
    {
        try
        {
            // A FIFO or device reports length 0 (and opening a FIFO would block): an empty history has nothing
            // to load anyway, so only files with content are opened. Like saving, loading skips a folder others
            // can write to.
            if (path is null || !File.Exists(path) || IsSymlink(path) || new FileInfo(path).Length is 0 or > 1024 * 1024)
            {
                return [];
            }
            if (!OperatingSystem.IsWindows() && Path.GetDirectoryName(path) is { Length: > 0 } dir
                && (File.GetUnixFileMode(dir) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            {
                return [];
            }
            return [.. File.ReadLines(path).Where(l => l.Length > 0).TakeLast(HistoryLimit)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Saves history readable only by the user: the folder is created 0700, and nothing is saved into a folder
    /// that others can write to. The file is written to a temporary name (0600) and renamed over the old one, so
    /// a symlink planted at the history path is replaced, never followed.
    /// </summary>
    public static void SaveHistory(string? path, IReadOnlyList<string> history)
    {
        if (path is null)
        {
            return;
        }
        try
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            if (!Directory.Exists(dir))
            {
                if (OperatingSystem.IsWindows())
                {
                    Directory.CreateDirectory(dir);
                }
                else
                {
                    Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
            }
            else if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(dir) & (UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) != 0)
            {
                return; // a shared folder: someone else could swap the file
            }
            var temp = Path.Combine(dir, $".history.{Environment.ProcessId}.tmp");
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }
            using (var stream = new FileStream(temp, options))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                foreach (var line in history.TakeLast(HistoryLimit))
                {
                    writer.Write(line.Replace('\n', ' ') + "\n");
                }
            }
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // History is a convenience: never fail a session because it couldn't be saved.
        }
    }

    /// <summary>Tab-completion candidates for the word before the cursor.</summary>
    public static (List<string> Candidates, int Start) Complete(string before, Context ctx)
    {
        var start = before.Length;
        while (start > 0 && (char.IsLetterOrDigit(before[start - 1]) || before[start - 1] is '_' or ':' or '-'))
        {
            start--;
        }
        var word = before[start..];
        var isFirst = before[..start].Trim().Length == 0;
        IEnumerable<string> pool = word.StartsWith(':')
            ? [":help", ":vars", ":reset", ":clear", ":degrees", ":radians", ":precision", ":output", ":history", ":quit"]
            // Functions complete with "(" — except at the start of a line, where an operation of the same name
            // (sqrt 16) is the likelier meaning.
            : [.. isFirst ? Registry.Names : [], .. Functions.Names.Where(f => !(isFirst && Registry.Find(f) is not null)).Select(f => f + "("),
                .. Functions.Constants.Keys, .. ctx.Variables.Keys, .. ctx.Functions.Keys.Select(f => f + "(")];
        return ([.. pool.Distinct().Where(c => c.StartsWith(word, StringComparison.Ordinal)).Order(StringComparer.Ordinal)], start);
    }

    /// <summary>Handles a ':' command or a bare help/list/units/quit. Returns false to exit.</summary>
    private static bool Meta(Session s, LineEditor editor, string line)
    {
        var parts = line.TrimStart(':').Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var command = parts.Length > 0 ? parts[0].ToLowerInvariant() : "";
        var arg = parts.Length > 1 ? parts[1] : null;
        switch (command)
        {
            case "help" or "h" or "?":
                s.Io.Out(arg is null ? MetaHelp : Help.For(arg));
                return true;
            case "list":
                s.Io.Out(Help.ListOperations(arg, false));
                return true;
            case "units":
                s.Io.Out(Help.ListUnits(arg, false));
                return true;
            case "vars":
                s.Io.Out(s.Ctx.Variables.Count == 0 && s.Ctx.Functions.Count == 0 ? "(no variables or functions)\n"
                    : string.Concat(s.Ctx.Variables.Select(v => $"{v.Key} = {(v.Value.Exact is { } e ? Format.Whole(e, s.Format) : Format.Real(v.Value.Value, s.Format))}\n"))
                      + string.Concat(s.Ctx.Functions.Select(f => $"{f.Key}({string.Join(", ", f.Value.Parameters)})\n")));
                return true;
            case "reset":
                s.Ctx.Variables.Clear();
                s.Ctx.Functions.Clear();
                return true;
            case "clear":
                s.Io.Out("\u001b[2J\u001b[H");
                return true;
            case "degrees" or "deg":
                s.Ctx.Angle = AngleUnit.Degrees;
                return true;
            case "radians" or "rad":
                s.Ctx.Angle = AngleUnit.Radians;
                return true;
            case "precision":
                s.Format.Precision = arg is null or "off" ? null
                    : int.TryParse(arg, out var p) && p is >= 0 and <= 100 ? p
                    : throw CalcException.Usage(":precision takes a number of decimal places (0–100) or off");
                return true;
            case "output":
                OutputMode? mode = arg is null ? null : Args.OutputModes.GetValueOrDefault(arg.ToLowerInvariant(), (OutputMode)(-1));
                s.Mode = mode switch
                {
                    OutputMode.Auto => s.Io.StdoutIsTerminal ? OutputMode.Text : OutputMode.Raw,
                    OutputMode m when Enum.IsDefined(m) => m,
                    _ => throw CalcException.Usage(":output takes auto, text, raw or json"),
                };
                return true;
            case "history":
                var n = arg is not null && int.TryParse(arg, out var count) && count > 0 ? count : 20;
                s.Io.Out(string.Concat(editor.History.TakeLast(n).Select(h => h + "\n")));
                return true;
            case "quit" or "q" or "exit":
                return false;
        }
        throw CalcException.Usage($"Unknown command :{command}", "Type :help for the list.");
    }

    public static Task<int> RunAsync(Session s, IKeyConsole? console = null)
    {
        s.TrackErrors = false;
        s.Interactive = true;
        var path = HistoryPath(s.Io.Environment, s.Options.NoHistory);
        var editor = new LineEditor(console ?? new SystemKeyConsole(), before => Complete(before, s.Ctx));
        editor.History.AddRange(LoadHistory(path));
        s.Io.Out($"calcx {App.Version} — type :help for help, Tab to complete, ↑/↓ for history, :quit to exit\n");
        try
        {
            while (editor.ReadLine("calcx> ") is { } input)
            {
                s.Ctx.ResetTotal();
                var line = input.Trim();
                if (line.StartsWith('#'))
                {
                    continue; // a comment, as in a script ("The expression is empty" before; R6-CLI-9)
                }
                // A line that ends mid-expression continues at a "...>" prompt, as in a script or one argument.
                while (!line.StartsWith(':') && Lexer.EndsIncomplete(line) && editor.ReadLine("   ...> ") is { } more)
                {
                    line += "\n" + more.Trim();
                }
                // A line that starts with an operator works on the last result, as in bc: "+ 2" is ans + 2
                // (it was 2; R5-CLI-8). A sign needs the space: "-5" is still a negative number.
                if (Lexer.ContinuesLine(line) && s.Ctx.Variables.ContainsKey("ans"))
                {
                    line = "ans " + line;
                }
                try
                {
                    var bare = line.Split(' ')[0].ToLowerInvariant();
                    if (line.StartsWith(':') || bare is "help" or "list" or "units" or "quit" or "exit")
                    {
                        if (!Meta(s, editor, line))
                        {
                            break;
                        }
                    }
                    else if (line.Length > 0 && s.RunLine(line, true) is { } value)
                    {
                        s.Print(value);
                        s.SetAnswer(value);
                    }
                }
                catch (Exception e) when (e is CalcException or OutOfMemoryException or InsufficientExecutionStackException)
                {
                    s.Fail(e);
                }
            }
        }
        finally
        {
            SaveHistory(path, editor.History);
            if (console is null && !OperatingSystem.IsWindows() && s.Io.StdoutIsTerminal)
            {
                // Reading keys switched the terminal to keypad mode (ESC[?1h ESC=); switch it back.
                s.Io.Out("\u001b[?1l\u001b>");
            }
        }
        return Task.FromResult(ExitCodes.Success);
    }
}
