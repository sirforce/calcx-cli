using CalcX.Operations;

namespace CalcX.Tests;

/// <summary>Every example shown by `calcx help &lt;operation&gt;` is executed here, so the documentation can't drift.</summary>
public sealed class ExampleTests
{
    public static TheoryData<string, string> Examples()
    {
        var data = new TheoryData<string, string>();
        foreach (var op in Registry.Operations)
        {
            foreach (var (command, output) in op.Examples)
            {
                data.Add(command, output);
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void Example_produces_documented_output(string command, string expected)
    {
        var r = Run.Example(command);
        Assert.Equal("", r.Err);
        Assert.Equal(expected, r.Out.TrimEnd('\n'));
        Assert.Equal(0, r.Code);
    }
}
