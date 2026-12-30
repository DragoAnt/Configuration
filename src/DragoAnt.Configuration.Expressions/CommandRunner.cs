using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal static class CommandRunner
{
    public static string? Run(ExpressionContext context, string fileName, IEnumerable<string> arguments)
    {
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        var file = CommandFinder.Find(
                fileName,
                Environment.GetEnvironmentVariable("PATH"),
                Environment.GetEnvironmentVariable("PATHEXT"))
            ?? throw Errors.CommandNotFound(context.Key, fileName);

        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = string.IsNullOrEmpty(context.ContentRoot) ? Path.GetDirectoryName(file) : context.ContentRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            // A child of the command can hold the pipes open, so the wait for them is cancelled too.
            Task.WhenAll(output, error, process.WaitForExitAsync(CancellationToken.None))
                .WaitAsync(cancellationToken)
                .GetAwaiter()
                .GetResult();
        }
        catch (OperationCanceledException)
        {
            Stop(process);
            throw;
        }

        return process.ExitCode == 0 ? WithoutLastLineBreak(output.Result) : null;
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is AggregateException or InvalidOperationException or Win32Exception)
        {
            // The caller must see the timeout, not that a process was already gone.
        }
    }

    private static string WithoutLastLineBreak(string text) =>
        text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2]
        : text.EndsWith('\n') ? text[..^1]
        : text;
}
