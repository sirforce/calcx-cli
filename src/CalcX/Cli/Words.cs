using System.Text;

namespace CalcX.Cli;

public static class Words
{
    /// <summary>Splits a script line into words, honouring "double" (with \ escapes) and 'single' quotes.</summary>
    public static List<string> Split(string line)
    {
        var words = new List<string>();
        var current = new StringBuilder();
        var inWord = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (char.IsWhiteSpace(c))
            {
                if (inWord)
                {
                    words.Add(current.ToString());
                    current.Clear();
                    inWord = false;
                }
                continue;
            }
            inWord = true;
            if (c is '"' or '\'')
            {
                var quote = c;
                for (i++; i < line.Length && line[i] != quote; i++)
                {
                    if (quote == '"' && line[i] == '\\' && i + 1 < line.Length)
                    {
                        i++;
                    }
                    current.Append(line[i]);
                }
            }
            else
            {
                current.Append(c);
            }
        }
        if (inWord)
        {
            words.Add(current.ToString());
        }
        return words;
    }
}
