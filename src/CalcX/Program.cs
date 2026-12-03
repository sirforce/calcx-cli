using CalcX.Cli;

// Only Windows needs this (the console code page). On Unix, setting it initialises the terminal, which writes
// keypad-mode escape sequences on every run; calcx writes UTF-8 itself.
if (OperatingSystem.IsWindows())
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
}
using var io = ProcessIo.Create();
var code = await App.RunAsync(args, io);
var reported = io.IsBroken; // App reports a failure it meets; report one that only the last flush finds
try
{
    io.Flush();
}
catch (PipeClosedException)
{
    // The reader closed the pipe (calcx … | head): a normal end of a pipeline.
}
catch (OutputException e) when (!reported)
{
    // .NET already ignores a closed pipe (calcx … | head), so this is a real failure: results were lost.
    io.Err($"calcx: can't write the output: {e.Message}\n");
    return Math.Max(code, CalcX.Core.ExitCodes.Input);
}
catch (OutputException)
{
    return Math.Max(code, CalcX.Core.ExitCodes.Input);
}
return code;
