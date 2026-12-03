using CalcX.Cli;
using CalcX.Core;
using CalcX.Operations;

namespace CalcX.Tests;

public sealed class CliTests
{
    private static readonly string Dir = Directory.CreateTempSubdirectory("calcx-cli-").FullName;

    private static string File(string name, string content)
    {
        var path = Path.Combine(Dir, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    // ------------------------------------------------------------ modes

    [Theory]
    [InlineData("\"2 * (3 + 4)\"", "14")]
    [InlineData("2 + 2", "4")]
    [InlineData("pi / 2", "1.5707963267949")]
    [InlineData("add -5 3", "-2")]
    [InlineData("sin (-pi)", "0")]
    [InlineData("pmt 250000 0.065/12 30*12 -p 2", "1580.17")]
    [InlineData("max -1 -2 -.5", "-0.5")]
    [InlineData("SQRT 16", "4")]
    [InlineData("avg 1 2 3", "2")]
    [InlineData("-- -pi / 2", "-1.5707963267949")]
    public void One_shot(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Theory]
    [InlineData("sum", "1 2 3\n4\n", "10")]
    [InlineData("sqrt", "4\n9\n16\n", "2\n3\n4")]
    [InlineData("tohex", "255 4096", "ff\n1000")]
    [InlineData("convert - F C", "32\n212\n", "0\n100")]
    [InlineData("pow - 2", "3 4", "9\n16")]
    [InlineData("npv 0.1 -", "-1000 300 400 500", "-21.0368144252443")]
    [InlineData("percentile 50,90 -", "1 2 3 4 5", "3\n4.6")]
    [InlineData("distance 0 0 - -", "3 4\n6 8\n", "5\n10")]
    public void Piped_input(string args, string stdin, string expected) => Assert.Equal(expected, Run.Value(args, stdin));

    [Fact]
    public void Arguments_are_never_merged_with_input()
    {
        // Review: `percentile 99 90 50 -i lat.txt` merged 90 and 50 into the data.
        var path = File("lat.txt", "1 2 3 4 5 6 7 8 9 10");
        var r = Run.Calc($"percentile 99 90 50 -i {path}");
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("'-'", r.Err, StringComparison.Ordinal);
        Assert.Equal("9.91", Run.Value($"percentile 99 -i {path}"));
        Assert.Equal(ExitCodes.Usage, Run.Calc($"sum 1 2 3 -i {path}").Code);
        Assert.Equal("61", Run.Value($"sum 1 2 3 - -i {path}"));
    }

    [Fact]
    public void Arguments_alone_ignore_stdin()
    {
        // A `while read` loop calling calcx must not swallow the loop's input.
        Assert.Equal("6", Run.Value("add 1 5", "100"));
    }

    [Fact]
    public void Missing_list_with_piped_input_gets_a_hint()
    {
        var r = Run.Calc("percentile 90", "1 2 3");
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("calcx percentile 90 -", r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Placeholder_without_input_is_explained()
    {
        var r = Run.Calc("pow - 2");
        Assert.Equal(ExitCodes.Usage, r.Code);
        Assert.Contains("nothing is piped", r.Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Empty_input_sums_to_zero()
    {
        Assert.Equal("0", Run.Value("sum", ""));
        Assert.Equal("0", Run.Value("count", "\n"));
        Assert.Equal(ExitCodes.Input, Run.Calc("mean", "").Code);
        Assert.Equal("", Run.Value("sqrt", ""));
    }

    [Fact]
    public void Scripts_keep_variables_and_ans()
    {
        var r = Run.Calc([], "# comment\nx = 3\n\nx^2\nans + 1\nsqrt 16\nfib --sequence 4\n");
        Assert.Equal("9\n10\n4\n0\n1\n1\n2\n3\n", r.Out);
        Assert.Equal(0, r.Code);
    }

    [Fact]
    public void Scripts_report_each_failure_and_exit_with_the_worst()
    {
        var r = Run.Calc([], "1+1\n1/0\nnope\n3*3\n");
        Assert.Equal("2\nNA\nNA\n9\n", r.Out); // round 4: NA keeps one result per line
        Assert.Contains("stdin, line 2: Division by zero", r.Err, StringComparison.Ordinal);
        Assert.Contains("stdin, line 3: Unknown name 'nope'", r.Err, StringComparison.Ordinal);
        Assert.Equal(ExitCodes.Usage, r.Code);
    }

    [Fact]
    public void Script_file()
    {
        var path = File("script.calcx", "r = 2\npi * r^2\n");
        Assert.Equal("12.5663706143592", Run.Value($"-f {path}"));
        Assert.Contains("Global options", Run.Calc([], "sqrt 2 -p 2\n").Err, StringComparison.Ordinal);
    }

    [Fact]
    public void Input_files()
    {
        var csv = File("data.csv", "name,price\nA,1.50\nB,2.50\n\"C, Inc\",3\n");
        Assert.Equal("7", Run.Value($"sum -i {csv} --column price"));
        Assert.Equal("2.33333333333333", Run.Value($"batch mean {csv} --column 2"));
        Assert.Equal("4", Run.Value($"batch max {csv} --column 2") == "3" ? "4" : "x");
    }

    // ------------------------------------------------------------ output

    [Fact]
    public void Auto_output_is_text_on_a_terminal_and_raw_when_piped()
    {
        Assert.Equal("2, 3, 5, 7", Run.Value("primes 10", tty: true));
        Assert.Equal("2\n3\n5\n7", Run.Value("primes 10"));
        Assert.Equal("(1, 2)", Run.Value("midpoint 0 0 2 4", tty: true));
        Assert.Equal("1 2", Run.Value("midpoint 0 0 2 4"));
        Assert.Equal("1 2", Run.Value("--raw midpoint 0 0 2 4", tty: true));
    }

    [Theory]
    [InlineData("-o json factorial 25", "{\"result\":\"15511210043330985984000000\"}")]
    [InlineData("-o json factorial 5", "{\"result\":120}")]
    [InlineData("-o json primes 7", "{\"result\":[2,3,5,7]}")]
    [InlineData("-o json isprime 7", "{\"result\":true}")]
    [InlineData("-o json 0.1+0.2", "{\"result\":0.30000000000000004}")]
    [InlineData("-o json 2^0.5*1e21", "{\"result\":1.414213562373095e+21}")]
    [InlineData("-o json 1e21/1", "{\"result\":1e+21}")]
    [InlineData("-o json 10^21", "{\"result\":\"1000000000000000000000\"}")]
    [InlineData("-o json -p 2 2/3", "{\"result\":0.67}")]
    public void Json(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact]
    public void Json_errors_stay_aligned_with_input()
    {
        var r = Run.Calc(["-o", "json"], "1\n1/0\n2\n");
        Assert.Equal("{\"result\":1}\n{\"error\":\"stdin, line 2: Division by zero\",\"exitCode\":1}\n{\"result\":2}\n", r.Out);
    }

    [Theory]
    [InlineData("0.1 + 0.2", "0.3")]
    [InlineData("--full-precision 0.1 + 0.2", "0.30000000000000004")]
    [InlineData("-p 2 2/3", "0.67")]
    [InlineData("-p2 2/3", "0.67")]
    [InlineData("-p 2 1", "1")]
    [InlineData("-p 0 2.5", "3")]
    [InlineData("-p 2 1.005", "1.01")]
    [InlineData("-p 2 0.125", "0.13")]
    [InlineData("--sig 3 2.5", "2.50")]
    [InlineData("--sig 3 0.000123456", "0.000123")]
    [InlineData("--sig 2 123456", "120000")]
    [InlineData("--sig 2 1.5e15", "1.5e15")]
    [InlineData("--sci 12345", "1.2345e4")]
    [InlineData("--sig 3 factorial 25", "1.55e25")]
    [InlineData("6.02214076e23", "6.02214076e23")]
    [InlineData("--hex 255", "0xff")]
    [InlineData("--bin 10", "0b1010")]
    [InlineData("--base 36 1295", "zz")]
    [InlineData("--hex --bits 32 -1", "0xffffffff")]
    [InlineData("--hex --bits 8 -128", "0x80")]
    [InlineData("--bin --bits 8 5", "0b00000101")]
    [InlineData("1e21", "1e21")]
    [InlineData("10^21", "1000000000000000000000")]
    [InlineData("1e-7", "1e-7")]
    [InlineData("2^64/3", "6.14891469123652e18")]
    [InlineData("123456789012345678.5", "1.23456789012346e17")]
    [InlineData("convert 1 PiB B", "1125899906842624")]
    [InlineData("sum 9007199254740993 1", "9007199254740994")]
    [InlineData("mean 2^64 2^64+2", "18446744073709551617")]
    public void Number_formatting(string args, string expected) => Assert.Equal(expected, Run.Value(args));

    [Fact]
    public void Grouping_is_for_text_output_only()
    {
        Assert.Equal("1,234,567.891", Run.Value("--group 1234567.891", tty: true));
        Assert.Equal("1234567", Run.Value("--group 1234567"));
        Assert.Equal("1,993; 1,997; 1,999", Run.Value("--group primes 2000", tty: true)[^19..]);
        Assert.Equal("{\"result\":1234567}", Run.Value("--group -o json 1234567"));
    }

    [Fact]
    public void Bits_needs_a_base() => Assert.Equal(ExitCodes.Usage, Run.Calc("--bits 8 5").Code);

    [Fact]
    public void Environment_defaults()
    {
        Assert.Equal("0.667", Run.Value("2/3", env: new() { ["CALCX_PRECISION"] = "3" }));
        Assert.Equal("1", Run.Value("sin 90", env: new() { ["CALCX_ANGLE"] = "deg" }));
        Assert.Equal("{\"result\":2}", Run.Value("2", env: new() { ["CALCX_OUTPUT"] = "json" }));
        Assert.Equal(ExitCodes.Usage, Run.Calc("1", env: new() { ["CALCX_PRECISION"] = "x" }).Code);
    }

    // ------------------------------------------------------------ --check

    [Theory]
    [InlineData("--check 3 > 2", 0)]
    [InlineData("--check 3 < 2", 1)]
    [InlineData("--check isprime 97", 0)]
    [InlineData("--check isprime 91", 1)]
    [InlineData("--check 0", 1)]
    [InlineData("--check 1/0", 2)]
    [InlineData("--check nosuchop 1", 2)]
    public void Check(string args, int code)
    {
        var r = Run.Calc(args);
        Assert.Equal(code, r.Code);
        Assert.Equal("", r.Out);
    }

    [Fact]
    public void Check_requires_every_result_true() => Assert.Equal(1, Run.Calc("--check", "2>1\n1>2\n").Code);

    // ------------------------------------------------------------ errors

    [Theory]
    [InlineData("1/0", ExitCodes.CalculationError, "Division by zero")]
    [InlineData("sqrt -1", ExitCodes.CalculationError, "negative")]
    [InlineData("nosuchop 1 2", ExitCodes.Usage, "Unknown operation 'nosuchop'")]
    [InlineData("sqroot", ExitCodes.Usage, "sqrt")]
    [InlineData("mena 1 2", ExitCodes.Usage, "Did you mean: mean")]
    [InlineData("add", ExitCodes.Usage, "expected at least 1 argument")]
    [InlineData("sum", ExitCodes.Usage, "sum: expected")]
    [InlineData("sqrt 1 2", ExitCodes.Usage, "expected 1 argument, got 2")]
    [InlineData("sqrt abc", ExitCodes.Usage, "invalid <x> 'abc'")]
    [InlineData("--bogus 1", ExitCodes.Usage, "Unrecognized option '--bogus'")]
    [InlineData("-v", ExitCodes.Usage, "Unrecognized option '-v'")]
    [InlineData("10 -e", ExitCodes.Usage, "Unrecognized option '-e'")]
    [InlineData("sin -pi", ExitCodes.Usage, "(-pi)")]
    [InlineData("sqrt --sequence 4", ExitCodes.Usage, "Unrecognized option '--sequence'")]
    [InlineData("-p", ExitCodes.Usage, "needs a value")]
    [InlineData("-p 200 1", ExitCodes.Usage, "0 to 100")]
    [InlineData("-o xml 1", ExitCodes.Usage, "one of auto, text, raw, json")]
    [InlineData("convert 1 km kg", ExitCodes.Usage, "Can't convert length")]
    [InlineData("convert 1 km furlong", ExitCodes.Usage, "Unknown unit 'furlong'")]
    [InlineData("convert 1 mb B", ExitCodes.Usage, "MB (megabyte), Mb (megabit)")]
    [InlineData("convert 10 F dC", ExitCodes.Usage, "difference units")]
    [InlineData("seed 5", ExitCodes.Usage, "--seed")]
    [InlineData("percent 20 50", ExitCodes.Usage, "whatpercent")]
    [InlineData("diff 10 3", ExitCodes.Usage, "subtract")]
    [InlineData("root 8 3", ExitCodes.CalculationError, "No root")]
    [InlineData("1e400*1e-300", ExitCodes.CalculationError, "too large to represent")]
    [InlineData("1e-400", ExitCodes.CalculationError, "too small to represent")]
    [InlineData("factorial 100000", ExitCodes.Limit, "limited")]
    [InlineData("primes 1000000000", ExitCodes.Limit, "limited")]
    [InlineData("fib --sequence 100000", ExitCodes.Limit, "output")]
    [InlineData("--file /nonexistent/x", ExitCodes.Usage, "File not found")]
    [InlineData("sum -i /nonexistent/x", ExitCodes.Usage, "File not found")]
    [InlineData("sum --column price", ExitCodes.Usage, "")]
    [InlineData("--column price 1", ExitCodes.Usage, "--column")]
    public void Errors(string args, int code, string message)
    {
        var r = Run.Calc(args);
        Assert.Equal(code, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
        Assert.StartsWith("calcx: ", r.Err, StringComparison.Ordinal);
        Assert.Equal("", r.Out);
    }

    [Fact]
    public void Root_points_to_nthroot() => Assert.Contains("nthroot", Run.Value("help root"), StringComparison.Ordinal);

    [Fact]
    public void Echoed_input_is_escaped()
    {
        var r = Run.Calc(["convert", "1", "\u001b]52;c;aGk=\u0007", "m"]);
        Assert.DoesNotContain('\u001b', r.Err);
        Assert.Contains("\\x1b]52", r.Err, StringComparison.Ordinal);
        var forged = Run.Calc(["convert", "5", "km\nfake: line", "mi"]);
        Assert.Single(forged.Err.Trim('\n').Split('\n'), l => l.StartsWith("calcx:", StringComparison.Ordinal));
        Assert.DoesNotContain("\nfake: line", forged.Err, StringComparison.Ordinal);
        var json = Run.Calc(["-o", "json", "convert", "5", "km‮\u009b31m", "mi"]);
        Assert.DoesNotContain('‮', json.Out);
        Assert.DoesNotContain('\u009b', json.Out);
    }

    [Fact]
    public void Each_mode_reports_errors_per_number_and_keeps_going()
    {
        var r = Run.Calc("sqrt", "4 -1 9");
        Assert.Equal("2\nNA\n3\n", r.Out); // round 4: NA keeps one result per number
        Assert.Contains("sqrt -1", r.Err, StringComparison.Ordinal);
        Assert.Equal(1, r.Code);
        var json = Run.Calc("sqrt -o json", "4\nabc\n9\n");
        Assert.StartsWith("{\"result\":2}\n", json.Out, StringComparison.Ordinal);
    }

    [Fact]
    public void Non_numeric_input_is_located()
    {
        var r = Run.Calc("sum", "1 2\n3 x\n");
        Assert.Equal(ExitCodes.Input, r.Code);
        Assert.Contains("'x' at line 2, item 2", r.Err, StringComparison.Ordinal);
        Assert.Equal("6", Run.Value("sum --skip-invalid", "1 2\n3 x\n"));
        var thousands = Run.Calc("sum", "1,000\n");
        Assert.Equal(ExitCodes.Input, thousands.Code);
        Assert.Contains("Thousands separators", thousands.Err, StringComparison.Ordinal);
        Assert.Equal("6", Run.Value("sum --delimiter ,", "1,2,3"));
    }

    // ------------------------------------------------------------ random

    [Fact]
    public void Random_is_reproducible_with_a_seed_and_in_range()
    {
        var a = Run.Value("--seed 123 randomlist 5");
        Assert.Equal(a, Run.Value("--seed 123 randomlist 5"));
        Assert.NotEqual(a, Run.Value("--seed 124 randomlist 5"));
        var dice = Run.Value("--seed 9 randomlist 60000 1 6 --int").Split('\n').Select(int.Parse).ToList();
        Assert.Equal(1, dice.Min());
        Assert.Equal(6, dice.Max());
        for (var face = 1; face <= 6; face++)
        {
            var share = dice.Count(x => x == face) / (double)dice.Count;
            Assert.InRange(share, 0.155, 0.178);
        }
        var x = double.Parse(Run.Value("random"), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(x, 0, 1);
    }

    // ------------------------------------------------------------ help, list, units, version

    [Fact]
    public void Help()
    {
        var overview = Run.Value("--help");
        Assert.StartsWith("calcx ", overview, StringComparison.Ordinal);
        Assert.Contains("Exit codes:", overview, StringComparison.Ordinal);
        Assert.Equal(overview, Run.Value("help"));
        Assert.Equal(overview, Run.Value("2 --help"));
        foreach (var op in Registry.Operations)
        {
            var page = Run.Value(["help", op.Name]);
            Assert.Contains($"Usage: calcx {op.Name}", page, StringComparison.Ordinal);
            Assert.Equal(page, Run.Value([op.Name, "--help"]));
        }
        foreach (var topic in new[] { "expressions", "scripting", "units", "options", "windows", "batch" })
        {
            Assert.NotEqual("", Run.Value(["help", topic]));
        }
        Assert.Equal(ExitCodes.Usage, Run.Calc("help nope").Code);
    }

    [Fact]
    public void List_units_version()
    {
        Assert.Contains("Finance\n  fv", Run.Value("list"), StringComparison.Ordinal);
        Assert.Equal(Registry.Operations.Count, System.Text.Json.JsonDocument.Parse(Run.Value("list -o json")).RootElement.GetArrayLength());
        Assert.DoesNotContain("Statistics", Run.Value("list finance"), StringComparison.Ordinal);
        Assert.Matches(@"gibibyte\s+GiB", Run.Value("units data"));
        Assert.Matches(@"^calcx \d+\.\d+\.\d+$", Run.Value("--version"));
        Assert.Equal(Run.Value("-V"), Run.Value("version"));
    }

    // ------------------------------------------------------------ arguments and completion

    [Fact]
    public void Argument_parsing()
    {
        Assert.Equal(["add", "-5", "-.5", "-1e3"], Args.Parse(["add", "-5", "-.5", "-1e3"]).Positionals);
        var p = Args.Parse(["--", "-p", "--help"]);
        Assert.Equal(["-p", "--help"], p.Positionals);
        Assert.False(p.Options.Help);
        Assert.Equal(3, Args.Parse(["--precision=3"]).Options.Precision);
        Assert.Equal(["sequence"], Args.Parse(["fib", "--sequence", "5"]).OperationFlags);
    }

    [Theory]
    [InlineData("bash")]
    [InlineData("zsh")]
    [InlineData("fish")]
    [InlineData("pwsh")]
    public void Completion_scripts(string shell) => Assert.Contains("__complete", Run.Value(["completion", shell]), StringComparison.Ordinal);

    [Fact]
    public void Completion_candidates()
    {
        Assert.Contains("sqrt", Completion.Complete("calcx sq"));
        Assert.Contains("completion", Completion.Complete("calcx "));
        Assert.Equal(["--output"], Completion.Complete("calcx --out"));
        Assert.Equal(["auto", "text", "raw", "json"], Completion.Complete("calcx -o "));
        Assert.Equal(["--output=json"], Completion.Complete("calcx --output=j"));
        Assert.Contains("GiB", Completion.Complete("calcx convert 5 Gi"));
        Assert.Contains("mile", Completion.Complete("calcx convert 5 km mi"));
        Assert.Equal(["--sequence", "--seed"], Completion.Complete("calcx fib --se"));
        Assert.Equal(["exp", "sin", "cos", "ln"], Completion.Complete("calcx taylor "));
        Assert.Equal(["expressions"], Completion.Complete("calcx help expr"));
        Assert.Empty(Completion.Complete("calcx add 1 "));
        Assert.Equal("sqrt", Run.Value(["__complete", "calcx sqr"]));
        Assert.Equal(ExitCodes.Usage, Run.Calc("completion tcsh").Code);
    }
}
