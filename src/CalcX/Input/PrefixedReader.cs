namespace CalcX.Input;

/// <summary>A reader that replays text already read (a sniffed first line), then continues with the rest.</summary>
public sealed class PrefixedReader(string prefix, TextReader rest) : TextReader
{
    private int _at;

    public override int Peek() => _at < prefix.Length ? prefix[_at] : rest.Peek();

    public override int Read() => _at < prefix.Length ? prefix[_at++] : rest.Read();

    public override string? ReadLine()
    {
        if (_at >= prefix.Length)
        {
            return rest.ReadLine();
        }
        var end = prefix.IndexOf('\n', _at);
        if (end >= 0)
        {
            var line = prefix[_at..end].TrimEnd('\r');
            _at = end + 1;
            return line;
        }
        var head = prefix[_at..];
        _at = prefix.Length;
        return head + rest.ReadLine();
    }
}
