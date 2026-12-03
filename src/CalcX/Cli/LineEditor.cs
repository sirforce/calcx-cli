using System.Text;

namespace CalcX.Cli;

/// <summary>The keyboard and screen the line editor uses; a fake in tests.</summary>
public interface IKeyConsole
{
    ConsoleKeyInfo ReadKey();

    void Write(string text);
}

public sealed class SystemKeyConsole : IKeyConsole
{
    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);

    public void Write(string text) => Console.Out.Write(text);
}

/// <summary>
/// A small line editor for interactive mode: editing, history (↑/↓, filtered by what's typed), Tab completion,
/// and the usual Ctrl keys. Uses VT escape sequences, which every current terminal (including Windows Terminal
/// and conhost) understands.
/// </summary>
public sealed class LineEditor(IKeyConsole console, Func<string, (List<string> Candidates, int Start)> complete)
{
    public List<string> History { get; } = [];

    /// <summary>Reads a line; null at end of input (Ctrl+D on an empty line, or Ctrl+C on an empty line).</summary>
    public string? ReadLine(string prompt)
    {
        var buffer = new StringBuilder();
        var cursor = 0;
        var historyIndex = History.Count;
        string? draft = null;
        var lastWasTab = false;
        console.Write(prompt);

        void Render()
        {
            var back = buffer.Length - cursor;
            console.Write("\r" + prompt + buffer + "\u001b[K" + (back > 0 ? $"\u001b[{back}D" : ""));
        }

        void Replace(string text)
        {
            buffer.Clear().Append(text);
            cursor = buffer.Length;
            Render();
        }

        while (true)
        {
            var key = console.ReadKey();
            var tab = key.Key == ConsoleKey.Tab;
            var ctrl = (key.Modifiers & ConsoleModifiers.Control) != 0;
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    console.Write("\r\n");
                    var line = buffer.ToString();
                    if (line.Trim().Length > 0 && (History.Count == 0 || History[^1] != line))
                    {
                        History.Add(line);
                    }
                    return line;
                case ConsoleKey.C when ctrl:
                    if (buffer.Length == 0)
                    {
                        console.Write("\r\n");
                        return null;
                    }
                    console.Write("^C\r\n" + prompt);
                    buffer.Clear();
                    cursor = 0;
                    break;
                case ConsoleKey.D when ctrl:
                    if (buffer.Length == 0)
                    {
                        console.Write("\r\n");
                        return null;
                    }
                    if (cursor < buffer.Length)
                    {
                        buffer.Remove(cursor, 1);
                        Render();
                    }
                    break;
                case ConsoleKey.Backspace:
                    if (cursor > 0)
                    {
                        buffer.Remove(--cursor, 1);
                        Render();
                    }
                    break;
                case ConsoleKey.Delete:
                    if (cursor < buffer.Length)
                    {
                        buffer.Remove(cursor, 1);
                        Render();
                    }
                    break;
                case ConsoleKey.LeftArrow or ConsoleKey.B when key.Key == ConsoleKey.LeftArrow || ctrl:
                    if (cursor > 0)
                    {
                        cursor--;
                        Render();
                    }
                    break;
                case ConsoleKey.RightArrow or ConsoleKey.F when key.Key == ConsoleKey.RightArrow || ctrl:
                    if (cursor < buffer.Length)
                    {
                        cursor++;
                        Render();
                    }
                    break;
                case ConsoleKey.Home or ConsoleKey.A when key.Key == ConsoleKey.Home || ctrl:
                    cursor = 0;
                    Render();
                    break;
                case ConsoleKey.End or ConsoleKey.E when key.Key == ConsoleKey.End || ctrl:
                    cursor = buffer.Length;
                    Render();
                    break;
                case ConsoleKey.U when ctrl:
                    buffer.Remove(0, cursor);
                    cursor = 0;
                    Render();
                    break;
                case ConsoleKey.K when ctrl:
                    buffer.Remove(cursor, buffer.Length - cursor);
                    Render();
                    break;
                case ConsoleKey.W when ctrl:
                    {
                        var start = cursor;
                        while (start > 0 && buffer[start - 1] == ' ')
                        {
                            start--;
                        }
                        while (start > 0 && buffer[start - 1] != ' ')
                        {
                            start--;
                        }
                        buffer.Remove(start, cursor - start);
                        cursor = start;
                        Render();
                        break;
                    }
                case ConsoleKey.L when ctrl:
                    console.Write("\u001b[2J\u001b[H");
                    Render();
                    break;
                case ConsoleKey.UpArrow or ConsoleKey.P when key.Key == ConsoleKey.UpArrow || ctrl:
                    {
                        // Recall earlier lines; with text typed, only lines that start with it.
                        draft ??= buffer.ToString();
                        var i = historyIndex - 1;
                        while (i >= 0 && !History[i].StartsWith(draft, StringComparison.Ordinal))
                        {
                            i--;
                        }
                        if (i >= 0)
                        {
                            historyIndex = i;
                            Replace(History[i]);
                        }
                        break;
                    }
                case ConsoleKey.DownArrow or ConsoleKey.N when key.Key == ConsoleKey.DownArrow || ctrl:
                    {
                        if (draft is null)
                        {
                            break;
                        }
                        var i = historyIndex + 1;
                        while (i < History.Count && !History[i].StartsWith(draft, StringComparison.Ordinal))
                        {
                            i++;
                        }
                        historyIndex = i;
                        Replace(i < History.Count ? History[i] : draft);
                        if (i >= History.Count)
                        {
                            draft = null;
                        }
                        break;
                    }
                case ConsoleKey.Tab:
                    {
                        var (candidates, start) = complete(buffer.ToString(0, cursor));
                        if (candidates.Count == 0)
                        {
                            break;
                        }
                        var word = buffer.ToString(start, cursor - start);
                        var common = candidates.Aggregate((a, b) => new string(a.TakeWhile((c, i) => i < b.Length && b[i] == c).ToArray()));
                        if (common.Length > word.Length)
                        {
                            buffer.Remove(start, cursor - start).Insert(start, common);
                            cursor = start + common.Length;
                            if (candidates.Count == 1 && !common.EndsWith('('))
                            {
                                buffer.Insert(cursor++, ' '); // a function completes with "(", ready for its arguments
                            }
                            Render();
                        }
                        else if (lastWasTab && candidates.Count > 1)
                        {
                            console.Write("\r\n" + string.Join("  ", candidates.Take(60)) + (candidates.Count > 60 ? "  …" : "") + "\r\n");
                            Render();
                        }
                        break;
                    }
                default:
                    if (key.KeyChar >= ' ' && !ctrl)
                    {
                        buffer.Insert(cursor++, key.KeyChar);
                        draft = null;
                        historyIndex = History.Count;
                        if (cursor == buffer.Length)
                        {
                            console.Write(key.KeyChar.ToString());
                        }
                        else
                        {
                            Render();
                        }
                    }
                    break;
            }
            lastWasTab = tab;
        }
    }
}
