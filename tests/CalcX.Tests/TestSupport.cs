using System.Text;
using CalcX.Cli;

namespace CalcX.Tests;

/// <summary>In-memory stdin/stdout/stderr for running calcx in-process.</summary>
internal sealed class FakeIo(string? stdin, IReadOnlyDictionary<string, string?> env, bool tty) : IIo
{
    private readonly StringBuilder _out = new();
    private readonly StringBuilder _err = new();

    public IReadOnlyDictionary<string, string?> Environment => env;

    public bool StdinIsTerminal => stdin is null;

    public bool StdoutIsTerminal => tty;

    public bool StderrIsTerminal => false;

    public TextReader Stdin { get; } = new StringReader(stdin ?? "");

    public string Output => _out.ToString();

    public string Errors => _err.ToString();

    public void Out(string text) => _out.Append(text);

    public void Err(string text) => _err.Append(text);
}

internal sealed record Result(int Code, string Out, string Err);

internal static class Run
{
    /// <summary>Runs calcx in-process. stdin null means stdin is a terminal.</summary>
    public static Result Calc(string args, string? stdin = null, Dictionary<string, string?>? env = null, bool tty = false) =>
        Calc(Words.Split(args), stdin, env, tty);

    public static Result Calc(IReadOnlyList<string> args, string? stdin = null, Dictionary<string, string?>? env = null, bool tty = false)
    {
        var io = new FakeIo(stdin, env ?? [], tty);
        var code = App.RunAsync(args, io).GetAwaiter().GetResult();
        return new Result(code, io.Output, io.Errors);
    }

    /// <summary>Runs calcx and returns trimmed stdout, failing with stderr if it exits non-zero.</summary>
    public static string Value(string args, string? stdin = null, Dictionary<string, string?>? env = null, bool tty = false)
    {
        var r = Calc(args, stdin, env, tty);
        Assert.True(r.Code == 0, $"calcx {args} exited {r.Code}: {r.Err}");
        return r.Out.TrimEnd('\n');
    }

    public static string Value(IReadOnlyList<string> args, string? stdin = null, bool tty = false)
    {
        var r = Calc(args, stdin, tty: tty);
        Assert.True(r.Code == 0, $"calcx {string.Join(' ', args)} exited {r.Code}: {r.Err}");
        return r.Out.TrimEnd('\n');
    }

    /// <summary>Runs a documented example such as "seq 5 12 | calcx count" (on a terminal, as help shows it).</summary>
    public static Result Example(string command)
    {
        string? stdin = null;
        var rest = command;
        var seq = System.Text.RegularExpressions.Regex.Match(command, @"^seq (\d+)(?: (\d+))? \| (.*)$");
        if (seq.Success)
        {
            var (from, to) = seq.Groups[2].Success
                ? (int.Parse(seq.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), int.Parse(seq.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))
                : (1, int.Parse(seq.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            stdin = string.Join('\n', Enumerable.Range(from, to - from + 1)) + "\n";
            rest = seq.Groups[3].Value;
        }
        var words = Words.Split(rest);
        Assert.Equal("calcx", words[0]);
        return Calc(words.Skip(1).ToList(), stdin, tty: true);
    }
}
