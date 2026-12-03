using System.Diagnostics;
using CalcX.Core;
using CalcX.Input;

namespace CalcX.Tests;

public sealed class InputTests
{
    private static (List<double> Values, int Missing, int Invalid) ReadAll(string content, InputOptions? opts = null, int columns = 1)
    {
        var (numbers, missing, invalid) = NumberReader.ReadAll(new StringReader(content), "in", opts ?? new InputOptions(), columns);
        return ([.. numbers.Select(n => n.Value)], missing, invalid);
    }

    private static List<double> Read(string content, InputOptions? opts = null) => ReadAll(content, opts).Values;

    private static void Fails(Action action, int code, string? contains = null)
    {
        var e = Assert.Throws<CalcException>(action);
        Assert.Equal(code, e.ExitCode);
        if (contains is not null)
        {
            Assert.Contains(contains, e.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-3.5", -3.5)]
    [InlineData("+7", 7)]
    [InlineData(".25", 0.25)]
    [InlineData("1e3", 1000)]
    [InlineData("0x1F", 31)]
    [InlineData("0b101", 5)]
    [InlineData("-0xff", -255)]
    public void Text_tokens(string s, double expected) => Assert.Equal(expected, NumberReader.ParseToken(s)!.Value.Value);

    [Theory]
    [InlineData("")]
    [InlineData("12abc")]
    [InlineData("1,5")]
    [InlineData("1.2.3")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1e999")]
    [InlineData("1_000")]
    [InlineData("--1")]
    [InlineData("0x")]
    [InlineData(".")]
    [InlineData("e5")]
    public void Not_tokens(string s) => Assert.Null(NumberReader.ParseToken(s));

    [Theory]
    [InlineData("0x10")]
    [InlineData("0b1")]
    public void Data_files_accept_plain_decimals_only(string s) => Assert.Null(NumberReader.ParseToken(s, data: true));

    [Fact]
    public void Integer_tokens_stay_exact() =>
        Assert.Equal("9007199254740993", NumberReader.ParseToken("9007199254740993")!.Value.Exact!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Pathological_tokens_are_rejected_quickly()
    {
        // Security review: a regex took O(n²) on long digit runs.
        var sw = Stopwatch.StartNew();
        Assert.Null(NumberReader.ParseToken(new string('1', 80_000) + "x"));
        Fails(() => Read(new string('1', 5_000_000) + "x"), ExitCodes.Input);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"took {sw.Elapsed}");
    }

    [Fact]
    public void Text_splits_on_whitespace_and_skips_comments() =>
        Assert.Equal([1, 2, 3, 4, 5, 6], Read("1 2\t3\n\n# note\n4 5 6\r\n"));

    [Fact]
    public void Text_with_a_delimiter_counts_empty_fields_as_missing()
    {
        Assert.Equal([1, 2, 3], Read("1|2|3", new InputOptions { Delimiter = "|" }));
        var (values, missing, _) = ReadAll("1,,3", new InputOptions { Delimiter = "," });
        Assert.Equal([1, 3], values);
        Assert.Equal(1, missing);
    }

    [Fact]
    public void Invalid_values_fail_with_their_location_or_are_counted()
    {
        Fails(() => Read("1 2\n3 four"), ExitCodes.Input, "'four' at line 2, item 2");
        var (values, _, invalid) = ReadAll("1 2\n3 four\nBLQ", new InputOptions { SkipInvalid = true });
        Assert.Equal([1, 2, 3], values);
        Assert.Equal(2, invalid);
    }

    [Fact]
    public void Csv_quoting()
    {
        var rows = NumberReader.CsvRows(new StringReader("a,\"b, c\",\"say \"\"hi\"\"\"\n1,\"2\n3\",4\n"), ',').ToList();
        Assert.Equal(["a", "b, c", "say \"hi\""], rows[0]);
        Assert.Equal(["1", "2\n3", "4"], rows[1]);
        Fails(() => _ = NumberReader.CsvRows(new StringReader("a,\"b\n"), ',').ToList(), ExitCodes.Input, "unterminated");
    }

    private const string Csv = "item,qty,price\napple,3,0.5\n\"pear, green\",2,0.75\nplum,,1\n";

    [Fact]
    public void Csv_columns_and_missing_cells()
    {
        var csv = new InputOptions { Format = InputFormat.Csv, Column = "qty" };
        var (values, missing, _) = ReadAll(Csv, csv);
        Assert.Equal([3, 2], values);
        Assert.Equal(1, missing); // reported, not silently dropped
        Assert.Equal([0.5, 0.75, 1], Read(Csv, new InputOptions { Format = InputFormat.Csv, Column = "PRICE" }));
        Assert.Equal([3, 2], Read(Csv, new InputOptions { Format = InputFormat.Csv, Column = "2" }));
        Fails(() => Read(Csv, new InputOptions { Format = InputFormat.Csv }), ExitCodes.Usage, "several numeric columns");
        Fails(() => Read(Csv, new InputOptions { Format = InputFormat.Csv, Column = "cost" }), ExitCodes.Usage, "no column 'cost'");
        Fails(() => Read(Csv, new InputOptions { Format = InputFormat.Csv, Column = "9" }), ExitCodes.Usage, "has 3 columns");
        Fails(() => Read("a,a\n1,2\n", new InputOptions { Format = InputFormat.Csv, Column = "a" }), ExitCodes.Usage, "2 columns named 'a'");
        Assert.Equal([1, 2], Read("name,score\na,1\nb,2\n", new InputOptions { Format = InputFormat.Csv }));
        Assert.Equal([2, 4], Read("a\tb\n1\t2\n3\t4\n", new InputOptions { Format = InputFormat.Tsv, Column = "b" }));
    }

    [Fact]
    public void Csv_short_rows_count_as_missing()
    {
        var (values, missing, _) = ReadAll("id,conc\n1,10\n2\n3,30\n4,40,\n", new InputOptions { Format = InputFormat.Csv, Column = "conc" });
        Assert.Equal([10, 30, 40], values); // a trailing empty field is harmless
        Assert.Equal(1, missing);
    }

    [Fact]
    public void Csv_long_rows_are_errors()
    {
        // QA round 2 (R2-PHARMA-1): "1,5" unquoted read as 1 silently. A long row means the columns shifted.
        Fails(() => Read("conc\n1,5\n2,5\n", new InputOptions { Format = InputFormat.Csv, Column = "conc" }), ExitCodes.Input, "row 2 has 2 fields but the header has 1");
        Fails(() => Read("subj,conc\n1,1,234\n", new InputOptions { Format = InputFormat.Csv, Column = "conc" }), ExitCodes.Input, "row 2 has 3 fields");
    }

    [Fact]
    public void Csv_several_columns_read_as_pairs()
    {
        var pairs = new InputOptions { Format = InputFormat.Csv, Column = "t,c" };
        var (values, missing, _) = ReadAll("t,c\n0,0\n1,10\n2,\n4,5\n", pairs, columns: 2);
        Assert.Equal([0, 0, 1, 10, 4, 5], values); // the row with a missing value is left out whole
        Assert.Equal(1, missing);
    }

    [Fact]
    public void Csv_rejects_hex_and_underscores() =>
        Fails(() => Read("v\n0x10\n1_000\n", new InputOptions { Format = InputFormat.Csv }), ExitCodes.Input);

    [Fact]
    public void Json()
    {
        var json = new InputOptions { Format = InputFormat.Json };
        Assert.Equal([1, 2.5, 3], Read("[1, 2.5, \"3\"]", json));
        var (values, missing, _) = ReadAll("[{\"a\":{\"b\":1}},{\"a\":{\"b\":2}},{\"a\":{}},{\"a\":{\"b\":null}}]", new InputOptions { Format = InputFormat.Json, Field = "a.b" });
        Assert.Equal([1, 2], values);
        Assert.Equal(2, missing);
        Assert.Equal([4, 5], Read("{\"values\":[4,5]}", new InputOptions { Format = InputFormat.Json, Field = "values" }));
        Fails(() => Read("[{\"a\":1}]", json), ExitCodes.Usage, "--field");
        Fails(() => Read("[1,", json), ExitCodes.Input, "not valid JSON");
        Fails(() => Read("{\"a\":1}", json), ExitCodes.Input, "array");
        Fails(() => Read("[1, true]", json), ExitCodes.Input, "index 1");
        // A field no record has (here, one named like a JavaScript property) is an error, not an empty column (R5-CLI-5).
        Fails(() => Read("[{\"x\":1}]", new InputOptions { Format = InputFormat.Json, Field = "toString" }), ExitCodes.Usage, "no record has the field 'toString'");
    }

    [Fact]
    public void Json_lines()
    {
        Assert.Equal([1, 2], Read("{\"v\":1}\n\n{\"v\":2}\n", new InputOptions { Format = InputFormat.Jsonl, Field = "v" }));
        Fails(() => Read("{\"v\":1}\n{oops\n", new InputOptions { Format = InputFormat.Jsonl, Field = "v" }), ExitCodes.Input, "line 2");
    }

    [Fact]
    public void Value_count_is_limited_while_streaming()
    {
        // Security review: a 240 MB file of "1\n" exhausted memory before the count limit applied.
        Fails(() => NumberReader.ReadAll(new LazyLines(Limits.InputValues + 10), "in", new InputOptions()), ExitCodes.Limit, "more than");
    }

    [Fact]
    public void Formats_from_extension()
    {
        Assert.Equal(InputFormat.Csv, NumberReader.DetectFormat("a.CSV"));
        Assert.Equal(InputFormat.Tsv, NumberReader.DetectFormat("a.tsv"));
        Assert.Equal(InputFormat.Json, NumberReader.DetectFormat("a.json"));
        Assert.Equal(InputFormat.Jsonl, NumberReader.DetectFormat("a.ndjson"));
        Assert.Equal(InputFormat.Text, NumberReader.DetectFormat("a"));
    }

    [Fact]
    public void Binary_input_is_rejected() => Fails(() => Read("1 2\0 3"), ExitCodes.Input, "binary");

    /// <summary>A reader producing "1\n" lines on demand, without holding them in memory.</summary>
    private sealed class LazyLines(int count) : TextReader
    {
        private int _left = count;

        public override string? ReadLine() => _left-- > 0 ? "1" : null;
    }
}
