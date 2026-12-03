using System.Runtime.InteropServices;

namespace CalcX.Cli;

/// <summary>
/// stdout or stderr on Unix, written with write(2) on the file descriptor itself.
/// </summary>
/// <remarks>
/// Neither of .NET's ways to write to a descriptor is right for a command-line tool:
/// <list type="bullet">
/// <item>Console streams initialise the terminal and write keypad-mode escape sequences (ESC[?1h ESC=) on every
/// run, even with output redirected (QA round 2, R2-CLI-10).</item>
/// <item>A FileStream over the descriptor keeps its own position and writes with pwrite(2) when the descriptor
/// is a regular file. It never moves the offset the shell shares with other processes and ignores O_APPEND, so
/// <c>(calcx 1; calcx 2) &gt; f</c> kept only the last result and <c>calcx … &gt;&gt; log</c> overwrote the
/// start of the log (QA round 3, R3-CLI-1).</item>
/// </list>
/// write(2) advances the shared offset, honours O_APPEND, works for terminals, pipes and files alike, and
/// reports EPIPE (a closed pipe), EFBIG and ENOSPC as errors with their errno in HResult.
/// </remarks>
internal sealed class UnixOutput(int fd) : Stream
{
    private const int EINTR = 4;
    private const int EAGAIN_LINUX = 11;
    private const int EAGAIN_MACOS = 35;

    static UnixOutput()
    {
        // "libc" is libc.so.6 on Linux (glibc) and part of libSystem on macOS.
        NativeLibrary.SetDllImportResolver(typeof(UnixOutput).Assembly, static (name, assembly, path) =>
            name == "libc"
                ? OperatingSystem.IsMacOS() ? NativeLibrary.Load("/usr/lib/libSystem.B.dylib", assembly, path) : LoadLinuxLibc(assembly, path)
                : IntPtr.Zero);
    }

    /// <summary>glibc's libc.so.6, or musl's (Alpine) for a source build there.</summary>
    private static IntPtr LoadLinuxLibc(System.Reflection.Assembly assembly, DllImportSearchPath? path)
    {
        foreach (var name in new[] { "libc.so.6", "libc.musl-x86_64.so.1", "libc.musl-aarch64.so.1", "libc.so" })
        {
            if (NativeLibrary.TryLoad(name, assembly, path, out var handle))
            {
                return handle;
            }
        }
        return NativeLibrary.Load("libc.so.6", assembly, path);
    }

    [DllImport("libc", EntryPoint = "write", SetLastError = true)]
    private static extern nint Write(int fd, ref byte buffer, nint count);

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var busy = 0;
        while (!buffer.IsEmpty)
        {
            var written = Write(fd, ref MemoryMarshal.GetReference(buffer), buffer.Length);
            if (written >= 0)
            {
                busy = 0;
                buffer = buffer[(int)written..];
                continue;
            }
            var errno = Marshal.GetLastPInvokeError();
            if (errno == EINTR)
            {
                continue;
            }
            if (errno is EAGAIN_LINUX or EAGAIN_MACOS)
            {
                // A non-blocking descriptor that's full (a parent set O_NONBLOCK): wait for the reader, as a blocking
                // write would, backing off to 10 ms. A reader that goes away ends this with EPIPE.
                Thread.Sleep(Math.Min(10, 1 + busy++ / 100));
                continue;
            }
            throw new IOException(Describe(errno), errno);
        }
    }

    private static string Describe(int errno) => errno switch
    {
        32 => "the output pipe was closed",
        27 => "the file size limit was reached",
        28 => "no space left on the device",
        5 => "an input/output error",
        9 => "the output is closed",
        11 or 35 => "the output stayed full",
        _ => $"write failed (errno {errno})",
    };

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();
}
