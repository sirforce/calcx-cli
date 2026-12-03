using System.Text;
using CalcX.Core;

namespace CalcX.Cli;

/// <summary>Everything calcx touches in the outside world, injectable so the whole CLI can be tested in-process.</summary>
public interface IIo
{
    IReadOnlyDictionary<string, string?> Environment { get; }

    bool StdinIsTerminal { get; }

    bool StdoutIsTerminal { get; }

    bool StderrIsTerminal { get; }

    /// <summary>stdin as text (UTF-8, BOM removed, size-limited).</summary>
    TextReader Stdin { get; }

    void Out(string text);

    void Err(string text);

    /// <summary>Writes any buffered output.</summary>
    void Flush()
    {
    }
}

/// <summary>
/// The real process. stdout is buffered for throughput when it isn't a terminal, and flushed at least every 100 ms
/// so results still stream promptly (tail -f … | calcx sqrt); on a terminal every write is flushed at once.
/// </summary>
public sealed class ProcessIo : IIo, IDisposable
{
    private readonly Lazy<TextReader> _stdin;

    private static TextReader OpenStdin(Action beforeRead)
    {
        try
        {
            return new StreamReader(new LimitedInput(Console.OpenStandardInput(), "stdin", beforeRead), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return new UnreadableInput(); // calcx sum <&-: report it when stdin is used, as an input problem
        }
    }

    /// <summary>stdin that can't be opened (closed): every read is an input error, not an internal one.</summary>
    private sealed class UnreadableInput : TextReader
    {
        private static CalcException Closed() => CalcException.Input("stdin can't be read (it's closed, or open for writing only)");

        public override int Peek() => throw Closed();

        public override int Read() => throw Closed();

        public override string? ReadLine() => throw Closed();

        public override string ReadToEnd() => throw Closed();
    }

    private readonly StreamWriter _stdout = new(Open(1), new UTF8Encoding(false), 1 << 16) { AutoFlush = false };
    private readonly Stream _stderr = Open(2);
    private bool _closedPipe;

    /// <summary>
    /// stdout (1) or stderr (2): on Unix, write(2) on the descriptor (see <see cref="UnixOutput"/>); on Windows, the
    /// console streams (they handle the console code page).
    /// </summary>
    private static Stream Open(int fd) => OperatingSystem.IsWindows()
        ? fd == 1 ? Console.OpenStandardOutput() : Console.OpenStandardError()
        : new UnixOutput(fd);

    /// <summary>The reader closed the pipe (calcx primes 1e7 | head): EPIPE on Unix, ERROR_BROKEN_PIPE/NO_DATA on Windows.</summary>
    private static bool IsClosedPipe(Exception e) =>
        e is IOException { HResult: 32 or unchecked((int)0x8007006D) or unchecked((int)0x800700E8) } and not OutputException;
    private readonly Lock _lock = new();
    private readonly Timer? _flusher;
    private bool _dirty;
    private bool _broken;
    private string? _failure;

    private ProcessIo()
    {
        // Pending output is flushed whenever stdin is about to be read from the pipe, which is when calcx may wait:
        // a co-process gets each answer at once, not after the 100 ms timer (50 round trips took 5 s; R7-PU-4).
        _stdin = new(() => OpenStdin(FlushIfDirty));
        if (Console.IsOutputRedirected)
        {
            _flusher = new Timer(_ => FlushIfDirty(), null, 100, 100);
        }
    }

    private void FlushIfDirty()
    {
        lock (_lock)
        {
            if (!_dirty || _broken)
            {
                return;
            }
            try
            {
                _stdout.Flush();
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                Broke(e); // the main thread finds out on its next write
            }
            _dirty = false;
        }
    }

    public static ProcessIo Create() => new();

    /// <summary>Whether a write to stdout has failed (App has reported it).</summary>
    public bool IsBroken
    {
        get
        {
            lock (_lock)
            {
                return _broken;
            }
        }
    }

    public IReadOnlyDictionary<string, string?> Environment { get; } = System.Environment.GetEnvironmentVariables()
        .Cast<System.Collections.DictionaryEntry>()
        .ToDictionary(e => (string)e.Key, e => (string?)e.Value, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    public bool StdinIsTerminal => !Console.IsInputRedirected;

    public bool StdoutIsTerminal => !Console.IsOutputRedirected;

    public bool StderrIsTerminal => !Console.IsErrorRedirected;

    public TextReader Stdin => _stdin.Value;

    public void Out(string text)
    {
        lock (_lock)
        {
            if (_broken)
            {
                throw _closedPipe ? new PipeClosedException() : new OutputException(_failure ?? "the output was closed");
            }
            try
            {
                _stdout.Write(text);
                if (_flusher is null)
                {
                    _stdout.Flush();
                }
                else
                {
                    _dirty = true;
                }
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                Broke(e);
                throw _closedPipe ? new PipeClosedException() : new OutputException(_failure!);
            }
        }
    }

    public void Err(string text)
    {
        try
        {
            Flush(); // keep stdout and stderr in order when both go to the same place
        }
        catch (OutputException)
        {
            // stdout is broken; stderr may still work, and the failure is what's being reported
        }
        var bytes = Encoding.UTF8.GetBytes(text);
        try
        {
            _stderr.Write(bytes);
            _stderr.Flush();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException)
        {
            // stderr is gone too (closed, full, over the file-size limit): there's nowhere left to report anything
        }
    }

    public void Flush()
    {
        lock (_lock)
        {
            if (_broken)
            {
                throw _closedPipe ? new PipeClosedException() : new OutputException(_failure ?? "the output was closed");
            }
            try
            {
                _stdout.Flush();
                _dirty = false;
            }
            catch (Exception e) when (IsWriteFailure(e))
            {
                Broke(e);
                throw _closedPipe ? new PipeClosedException() : new OutputException(_failure!);
            }
        }
    }

    /// <summary>
    /// A failed write to stdout. .NET's console stream already ignores a closed pipe (EPIPE: calcx … | head ends
    /// quietly), so what's left is a real failure — a full disk (ENOSPC, an IOException) or a file-size limit
    /// (EFBIG, which .NET reports as ArgumentOutOfRangeException) — and output has been lost.
    /// </summary>
    private static bool IsWriteFailure(Exception e) => e is IOException or ArgumentOutOfRangeException or UnauthorizedAccessException;

    private void Broke(Exception e)
    {
        _broken = true;
        _closedPipe |= IsClosedPipe(e) && _failure is null;
        // Native AOT trims resource strings, so describe the two cases in plain words.
        _failure ??= e is ArgumentOutOfRangeException ? "the file size limit was reached" : e.Message;
        try
        {
            _stdout.BaseStream.Flush(); // drop what can't be written, so Dispose doesn't retry
        }
        catch (Exception)
        {
            // already failing
        }
    }

    public void Dispose()
    {
        _flusher?.Dispose();
        try
        {
            Flush();
        }
        catch (IOException)
        {
            // Already reported by Program, or a closed pipe; nothing more can be written.
        }
    }

    private sealed class LimitedInput(Stream inner, string name, Action? beforeRead = null) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int n;
            beforeRead?.Invoke();
            try
            {
                n = inner.Read(buffer, offset, count);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                // calcx sum <&- (stdin closed) or 0>file (opened for writing): an input problem, not a bug.
                throw CalcException.Input("stdin can't be read (it's closed, or open for writing only)");
            }
            _read += n;
            return _read > Limits.InputBytes ? throw CalcException.Limit($"{name} is larger than {Limits.InputBytes / 1024 / 1024} MiB") : n;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}

public static class Terminal
{
    /// <summary>
    /// Escapes control characters (C0 including newlines, DEL, C1) and bidirectional controls in text that calcx
    /// echoes back, such as an unknown unit name in an error, so input can't inject terminal escape sequences or
    /// forge extra lines.
    /// </summary>
    public static string Sanitize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c < 0x20 || c is >= '\u007f' and <= '\u009f' || c is >= '‪' and <= '‮' || c is >= '⁦' and <= '⁩'
                || c is '‎' or '‏' or '؜' or '\u2028' or '\u2029' // line and paragraph separators break lines in logs (R7-SEC-4)
                || c is '\u200b' or '\u2060' or '\ufeff') // invisible: a unit name 'k\u200bm' looked like km in an error (R2-SEC-12)
            {
                sb.Append(c <= 0xff ? $"\\x{(int)c:x2}" : $"\\u{(int)c:x4}");
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    /// <summary>Whether to color stderr: a terminal, and neither NO_COLOR, --no-color nor TERM=dumb.</summary>
    public static bool UseColor(IIo io, bool noColorFlag) =>
        !noColorFlag
        && string.IsNullOrEmpty(io.Environment.GetValueOrDefault("NO_COLOR"))
        && io.Environment.GetValueOrDefault("TERM") != "dumb"
        && io.StderrIsTerminal;
}

/// <summary>Writing the results failed (a full disk, a file-size limit): reported on stderr, exit code 3.</summary>
public sealed class OutputException(string message) : IOException(message);

/// <summary>The reader of stdout went away (calcx primes 1e7 | head): a normal, quiet end of a pipeline.</summary>
public sealed class PipeClosedException() : IOException("The output pipe was closed");
