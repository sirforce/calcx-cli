using CalcX.Cli;
using CalcX.Core;

namespace CalcX.Tests;

public sealed class ReplTests
{
    /// <summary>Feeds keys to the line editor and records what it draws.</summary>
    private sealed class FakeKeys(string keys) : IKeyConsole
    {
        private readonly Queue<ConsoleKeyInfo> _keys = new(keys.Select(ToKey));

        public string Screen { get; private set; } = "";

        private static ConsoleKeyInfo ToKey(char c) => c switch
        {
            '\n' => new('\r', ConsoleKey.Enter, false, false, false),
            '\t' => new('\t', ConsoleKey.Tab, false, false, false),
            '\u0004' => new('\u0004', ConsoleKey.D, false, false, true),
            '\u0003' => new('\u0003', ConsoleKey.C, false, false, true),
            '\u0015' => new('\u0015', ConsoleKey.U, false, false, true),
            '↑' => new('\0', ConsoleKey.UpArrow, false, false, false),
            '←' => new('\0', ConsoleKey.LeftArrow, false, false, false),
            '\b' => new('\b', ConsoleKey.Backspace, false, false, false),
            _ => new(c, ConsoleKey.A, false, false, false),
        };

        public ConsoleKeyInfo ReadKey() => _keys.Count > 0 ? _keys.Dequeue() : new('\u0004', ConsoleKey.D, false, false, true);

        public void Write(string text) => Screen += text;
    }

    private static (string Out, string Err) Session(string keys, Dictionary<string, string?>? env = null)
    {
        var home = Directory.CreateTempSubdirectory("calcx-repl-").FullName;
        env ??= new() { ["CALCX_HOME"] = home };
        var io = new FakeIo(null, env, true);
        var s = new Session(io, new Options());
        Repl.RunAsync(s, new FakeKeys(keys)).GetAwaiter().GetResult();
        return (io.Output, io.Errors);
    }

    [Fact]
    public void Evaluates_lines_with_variables_and_ans()
    {
        var (output, errors) = Session("x = 2^64\nx + 1\nsqrt 16\nans * 2\n:quit\n");
        Assert.Contains("18446744073709551616\n18446744073709551617\n4\n8\n", output, StringComparison.Ordinal);
        Assert.Equal("", errors);
    }

    [Fact]
    public void Errors_dont_end_the_session_and_hints_point_at_help()
    {
        var (output, errors) = Session("1/0\nnope\n2+2\n");
        Assert.Contains("Division by zero", errors, StringComparison.Ordinal);
        Assert.Contains(":help expressions", errors, StringComparison.Ordinal);
        Assert.Contains("4\n", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Meta_commands()
    {
        var (output, _) = Session(":degrees\nsin(30)\n:precision 2\n2/3\n:output json\n1\n:vars\n:reset\n:vars\nhelp\n:history 2\n");
        Assert.Contains("0.5\n", output, StringComparison.Ordinal);
        Assert.Contains("0.67\n", output, StringComparison.Ordinal);
        Assert.Contains("{\"result\":1}", output, StringComparison.Ordinal);
        Assert.Contains("(no variables or functions)", output, StringComparison.Ordinal);
        Assert.Contains("Interactive mode", output, StringComparison.Ordinal);
    }

    [Fact]
    public void Line_editing_history_and_completion()
    {
        var keys = new FakeKeys("2+3\n↑\n12\b←← 9\nsqr\t16\n\u0003");
        var editor = new LineEditor(keys, before => Repl.Complete(before, new Context()));
        Assert.Equal("2+3", editor.ReadLine("> "));
        Assert.Equal("2+3", editor.ReadLine("> ")); // ↑ recalls it
        Assert.Equal(" 91", editor.ReadLine("> ")); // backspace, then insert at the start
        Assert.Equal("sqrt 16", editor.ReadLine("> ")); // Tab completes sqr → sqrt
        Assert.Null(editor.ReadLine("> ")); // Ctrl+C on an empty line ends input
    }

    [Fact]
    public void History_is_saved_owner_only_and_reloaded()
    {
        var home = Directory.CreateTempSubdirectory("calcx-hist-").FullName;
        Session("1+1\n2+2\n", new() { ["CALCX_HOME"] = home });
        var path = Path.Combine(home, "history");
        Assert.Equal(["1+1", "2+2"], File.ReadAllLines(path));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
        Assert.Equal(["1+1", "2+2"], Repl.LoadHistory(path));
    }

    [Fact]
    public void History_never_follows_a_symlink_or_uses_a_shared_folder()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var home = Directory.CreateTempSubdirectory("calcx-hist-").FullName;
        var target = Path.Combine(home, "target.txt");
        File.WriteAllText(target, "secret\n");
        File.CreateSymbolicLink(Path.Combine(home, "history"), target);
        Assert.Empty(Repl.LoadHistory(Path.Combine(home, "history")));
        Repl.SaveHistory(Path.Combine(home, "history"), ["1+1"]);
        Assert.Equal("secret\n", File.ReadAllText(target)); // the link was replaced, not followed

        var shared = Directory.CreateTempSubdirectory("calcx-shared-").FullName;
        File.SetUnixFileMode(shared, (UnixFileMode)0b111_111_111);
        Repl.SaveHistory(Path.Combine(shared, "history"), ["1+1"]);
        Assert.False(File.Exists(Path.Combine(shared, "history")));
    }

    [Fact]
    public void History_can_be_turned_off()
    {
        Assert.Null(Repl.HistoryPath(new Dictionary<string, string?> { ["CALCX_HISTORY"] = "0" }, false));
        Assert.Null(Repl.HistoryPath(new Dictionary<string, string?>(), true));
        Assert.EndsWith("history", Repl.HistoryPath(new Dictionary<string, string?> { ["CALCX_HOME"] = "/x" }, false), StringComparison.Ordinal);
    }
}
