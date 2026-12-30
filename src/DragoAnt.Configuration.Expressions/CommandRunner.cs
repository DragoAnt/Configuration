using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal static class CommandRunner
{
    private static readonly TimeSpan PipeLimit = TimeSpan.FromSeconds(1);

    public static string? Run(ExpressionContext context, string fileName, IEnumerable<string> arguments)
    {
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        var file = CommandFinder.Find(fileName, Environment.GetEnvironmentVariable("PATH"))
            ?? throw Errors.CommandNotFound(fileName);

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
        var output = new PipeReader(process.StandardOutput);
        var error = new PipeReader(process.StandardError);
        try
        {
            process.WaitForExitAsync(cancellationToken).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            Stop(process);
            throw;
        }

        if (process.ExitCode != 0)
            return null;

        try
        {
            Task.WhenAll(output.End, error.End).WaitAsync(PipeLimit, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (TimeoutException)
        {
            // A child that still runs holds the pipes open; the output of the command itself is complete.
        }

        return WithoutLastLineBreak(output.Take());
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

    private sealed class PipeReader
    {
        private readonly StringBuilder _text = new();
        private bool _isTaken;

        // An own thread: a busy thread pool must not cut the output at the limit.
        public PipeReader(StreamReader reader) => End = Task.Factory.StartNew(
            () => Read(reader),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        public Task End { get; }

        public string Take()
        {
            lock (_text)
            {
                _isTaken = true;
                return _text.ToString();
            }
        }

        private void Read(StreamReader reader)
        {
            var buffer = new char[4096];
            int count;
            while ((count = reader.Read(buffer)) > 0)
            {
                lock (_text)
                {
                    if (!_isTaken)
                        _text.Append(buffer, 0, count);
                }
            }
        }
    }
}
