namespace CalcX.Tests;

/// <summary>
/// Regression tests for QA round 8's data-input findings and --strict (docs/qa/round-8.md). Expected values are
/// worked by hand or with R, not taken from calcx.
/// </summary>
public sealed class QaRound8InputTests
{
    private static void Refuses(string args, int code, string message, string? stdin = null)
    {
        var r = Run.Calc(args, stdin);
        Assert.Equal(code, r.Code);
        Assert.Contains(message, r.Err, StringComparison.Ordinal);
    }

    private static string File(string name, string content)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("calcx-r8-").FullName, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private const string WidePk = "USUBJID,0,0.5,1,2\nABC-001,0,1.2,2.5,3.1\nABC-003,0,1.0,2.0,2.8\nABC-004,0,1.4,2.6,1.0\n";

    [Fact] // R8-PHARMA-1: piped comma CSV is read as the same file would be
    public void Piped_csv_with_text_ids_is_refused_like_the_file()
    {
        Refuses("mean --column 4", 2, "could be a header or data", WidePk);
        Refuses("mean --column 4", 2, "could be a header or data", WidePk.Replace(',', '\t'));
        Refuses("mean --column 4", 2, "could be a header or data", "USUBJID,0,0.5,1,2\nABC-001,0,1.2,2.5,3.1\n");
        Assert.Equal("2.36666666666667", Run.Value("mean --column 4 --header", WidePk));
        // Tool output (tabs, a number first) is still data (R7-PU-3).
        Assert.Equal("152", Run.Value("sum --column 1", "100\tsrc\n52\tzz\n"));
    }

    [Fact] // R8-PHARMA-2: --column compares names as numbers (2 and 2.0)
    public void Numeric_column_names_compare_as_numbers()
    {
        var w = File("w3.csv", "subj,0.5,1.0,2.0,4.0\nS1,1.1,2,5.3,4\nS2,0.9,2,4.7,4\n");
        Refuses($"mean -i {w} --header --column 2", 2, "--column 2 is ambiguous");
        Assert.Equal("5", Run.Value($"mean -i {w} --header --column 2.0"));
        Assert.Equal("5", Run.Value($"mean -i {w} --header --column _2_0"));
        Assert.Equal("1", Run.Value($"mean -i {w} --header --column _0_5"));
    }

    [Theory] // R8-PHARMA-3: n·p/100 is exact for whole p (SAS PCTLDEF 5 = R type 2; exact arithmetic)
    [InlineData("--pctldef 5", "14", "14.5")]
    [InlineData("--pctldef 5", "57", "57.5")]
    [InlineData("--type 2", "7", "7.5")]
    [InlineData("--type 1", "14", "14")]
    [InlineData("--pctldef 2", "57", "57")]
    public void Step_percentiles_are_exact_at_whole_n_p(string flag, string p, string expected)
    {
        var data = string.Join(' ', Enumerable.Range(1, 100));
        Assert.Equal(expected, Run.Value($"percentile {flag} {p} {data}"));
    }

    [Fact] // R8-PHARMA-3: every whole percentile of 1…n, against exact rational arithmetic
    public void Pctldef5_matches_exact_arithmetic()
    {
        foreach (var n in new[] { 7, 10, 25, 100, 200 })
        {
            var sorted = Enumerable.Range(1, n).Select(i => (double)i).ToList();
            for (var p = 1; p < 100; p++)
            {
                // Type 2: j = floor(n·p/100), g = n·p/100 − j; g > 0 → x(j+1), else the mean of x(j) and x(j+1).
                var np = n * p;
                var j = np / 100;
                var expected = np % 100 != 0 ? sorted[Math.Min(j, n - 1)] : (sorted[Math.Max(j - 1, 0)] + sorted[Math.Min(j, n - 1)]) / 2;
                Assert.True(Core.Statistics.Percentile(sorted, p, 2) == expected, $"n={n} p={p}: {Core.Statistics.Percentile(sorted, p, 2)} ≠ {expected}");
            }
        }
    }

    [Fact] // R8-PHARMA-4: a decimal comma isn't skipped by --skip-invalid
    public void Decimal_commas_survive_skip_invalid()
    {
        var dc = File("dc.csv", "subj;conc\nS1;12,5\nS2;10\nS3;10\n");
        Refuses($"mean -i {dc} --column conc --skip-invalid", 3, "'12,5' at row 2");
        Refuses($"mean -i {dc} --column conc --skip-invalid -q", 3, "isn't supported");
        Assert.DoesNotContain("Or pass --skip-invalid", Run.Calc($"mean -i {dc} --column conc").Err, StringComparison.Ordinal);
        Refuses($"sqrt -i {dc} --column conc --skip-invalid", 3, "'12,5'");
        Refuses("sum --skip-invalid", 3, "'1,234'", "1,234\n5\n");
        Refuses($"map conc*2 -i {dc} --skip-invalid", 3, "'12,5'");
    }

    [Fact] // R8-PHARMA-5: comment rows before the data get a note, in CSV and in text
    public void Leading_comment_rows_get_a_note()
    {
        var r = Run.Calc($"sum -i {File("c.csv", "# 99\n3\n4\n")}");
        Assert.Equal("7", r.Out.Trim());
        Assert.Contains("comment rows are left out (the first is row 1)", r.Err, StringComparison.Ordinal);
        var nonmem = Run.Calc($"mean -i {File("nm.csv", "# ID,TIME,DV\n1,0,5\n1,1,7\n")} --column DV");
        Assert.Contains("commented-out header", nonmem.Err, StringComparison.Ordinal);
        Assert.Contains("comment lines are left out (the first is line 1)", Run.Calc("sum", "# x\n3\n4\n").Err, StringComparison.Ordinal);
    }

    [Fact] // R8-PHARMA-6: a record with a dash isn't a units row; real units rows still are (R7-ENG-5)
    public void A_dash_record_is_not_a_units_row()
    {
        Refuses($"stats -i {File("u.csv", "conc,subj\n-,S1\n3,S2\n")} --column conc", 3, "'-' at row 2");
        Assert.Equal("500", Run.Value($"sum -i {File("t.csv", "Tag,Flow,Head\ntag,gpm,ft\nP-1,500,120\n")} --column Flow"));
        Assert.Equal("500", Run.Value($"sum -i {File("t2.csv", "Tag,Flow,Head\n,GPM,FT\nP-1,500,120\n")} --column Flow"));
    }

    [Fact] // R8-PHARMA-7: an all-numbers first row named by --column is refused, not switched to a header silently
    public void All_number_first_row_named_by_column_is_ambiguous()
    {
        var n = File("n.csv", "101,102,103\n1,2,3\n4,5,6\n");
        Refuses($"mean -i {n} --column 101", 2, "could be a header or data");
        Assert.Equal("2.5", Run.Value($"mean -i {n} --column 101 --header"));
        Assert.Equal("35.3333333333333", Run.Value($"mean -i {n} --column 1 --no-header"));
        Refuses($"mean -i {File("h.csv", "0,0.5,1\n1,2,3\n")} --column 0.5", 2, "could be a header or data");
        // Names beside numbers are still a header (subj,2023,2024: R5-PHARMA-1).
        Assert.Equal("20", Run.Value($"sum -i {File("y.csv", "subj,2023,2024\nA,10,20\n")} --column 2024 --header"));
    }

    [Fact] // R8-PHARMA-9: a column name with a comma can be chosen, quoted, and the column list can be read back
    public void Column_names_with_commas()
    {
        var tc = File("tc.csv", "\"Time, h\",conc\n1,2\n3,4\n");
        Assert.Equal("4", Run.Value(["sum", "-i", tc, "--column", "\"Time, h\""]));
        Assert.Equal("4", Run.Value(["sum", "-i", tc, "--column", "Time__h"]));
        var r = Run.Calc(["sum", "-i", tc, "--column", "nope"]);
        Assert.Contains("Columns: \"Time, h\", conc", r.Err, StringComparison.Ordinal);
        Assert.Contains("Time__h", r.Err, StringComparison.Ordinal);
        Assert.Contains("a quote is not closed", Run.Calc(["sum", "--column", "\"a"], "1\n").Err, StringComparison.Ordinal);
    }

    [Fact] // --strict: nothing about the layout is guessed
    public void Strict_refuses_guesses()
    {
        var pk = File("pk.csv", WidePk);
        Refuses($"mean --strict -i {pk} --column 2", 2, "--strict: ");
        Assert.Equal("1.2", Run.Value($"mean --strict --header -i {pk} --column 0.5"));
        Refuses("sum --strict --header --column a", 3, "--strict: stdin: row 2 (gpm, ft) is read as units", "a,b\ngpm,ft\n1,2\n");
        Refuses($"sum --strict --header -i {File("cm.csv", "a\n# out\n1\n2\n")}", 3, "--strict: ");
        Refuses($"sum --strict --header -i {File("sc.csv", "a;b\n1;2\n")} --column a", 3, "--strict: ");
        Assert.Equal("1", Run.Value($"sum --strict --header --delimiter ; -i {File("sc2.csv", "a;b\n1;2\n")} --column a"));
        // Text: --column needs --header / --no-header; a plain list of numbers doesn't.
        Assert.Equal("6", Run.Value("sum --strict", "1\n2\n3\n"));
        Refuses("sum --strict --column 2", 2, "--strict: ", "1 2\n3 4\n");
        Refuses("sum --strict", 3, "'PID' at line 1", "PID RSS\n1 2\n"); // no header is guessed without --column anyway
        // map: a missing value is an error unless --skip-invalid says NA.
        var m = File("m.csv", "a,b\n1,\n2,3\n");
        Refuses($"map a+b --strict --header -i {m}", 3, "--strict: 'b' is missing");
        Assert.Contains("NA", Run.Calc($"map a+b --strict --header --skip-invalid -i {m}").Out, StringComparison.Ordinal);
        Refuses("--strict 1+1", 2, "--strict need an operation");
    }

    [Fact] // R3-PU-12: --base on a non-integer is refused, not printed in decimal as if it were hex
    public void Base_refuses_non_integers()
    {
        Refuses("--hex 2.5", 3, "isn't one");
        Assert.Equal("0xff", Run.Value("--hex 255"));
    }

    [Fact] // R2-SEC-12: zero-width characters are escaped when echoed
    public void Zero_width_characters_are_escaped()
    {
        Assert.Contains("k\\u200bm", Run.Calc(["convert", "5", "k\u200bm", "mi"]).Err, StringComparison.Ordinal);
        Assert.Contains("\\ufeff", Run.Calc(["convert", "5", "\ufeffkm", "mi"]).Err, StringComparison.Ordinal);
    }

    [Fact] // --strict is listed in help
    public void Strict_is_in_help() =>
        Assert.Contains("--strict", Run.Calc("--help").Out, StringComparison.Ordinal);
}
