using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal sealed record CommandResult(int ExitCode, string Output, string Error);

internal static class CommandRunner
{
    private static readonly TimeSpan PipeLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CancellationCheck = TimeSpan.FromMilliseconds(50);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string? Run(ExpressionContext context, string fileName, IEnumerable<string> arguments) =>
        Run(context, fileName, arguments, readsFailure: false) is { ExitCode: 0 } result
            ? WithoutLastLineBreak(result.Output)
            : null;

    public static CommandResult RunWithExitCode(ExpressionContext context, string fileName, IEnumerable<string> arguments) =>
        Run(context, fileName, arguments, readsFailure: true);

    private static CommandResult Run(
        ExpressionContext context,
        string fileName,
        IEnumerable<string> arguments,
        bool readsFailure)
    {
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        var file = CommandFinder.Find(fileName, Environment.GetEnvironmentVariable("PATH"))
            ?? throw Errors.CommandNotFound(fileName);

        var hasRoot = !string.IsNullOrEmpty(context.ContentRoot);
        if (hasRoot && !Directory.Exists(context.ContentRoot))
            throw Errors.ContentRootMissing(context.ContentRoot!);

        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = hasRoot ? context.ContentRoot : Path.GetDirectoryName(file),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        start.Isolate();

        using var process = Process.Start(start)!;
        process.StandardInput.Close();
        var output = new PipeReader(process.StandardOutput.BaseStream);
        var error = new PipeReader(process.StandardError.BaseStream);
        try
        {
            WaitForExit(process, cancellationToken);
            if (process.ExitCode != 0 && !readsFailure)
                return new(process.ExitCode, "", "");

            WaitForPipes(output, error);
            return new(process.ExitCode, output.Decode(StrictUtf8), error.Decode(process.StandardError.CurrentEncoding));
        }
        catch (DecoderFallbackException)
        {
            throw context.Fail(
                $"the output of the command '{fileName}' is not text in UTF-8.",
                "store the value as text, or make the command write UTF-8.");
        }
        finally
        {
            // A child that is left behind can write for ever.
            output.StopCollecting();
            error.StopCollecting();
        }
    }

    // Not WaitForExitAsync: it needs a free thread of the pool to end.
    private static void WaitForExit(Process process, CancellationToken cancellationToken)
    {
        while (!process.WaitForExit(CancellationCheck))
        {
            if (!cancellationToken.IsCancellationRequested)
                continue;

            Stop(process);
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private static void WaitForPipes(PipeReader output, PipeReader error)
    {
        // A child that still runs holds the pipes open; the output of the command itself is complete.
        var end = Task.WhenAll(output.End, error.End);
        if (Task.WaitAny([end], PipeLimit) == 0)
            end.GetAwaiter().GetResult();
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
        private const char ByteOrderMark = '\uFEFF';

        private readonly object _gate = new();
        private MemoryStream? _collected = new();

        // An own thread: a busy thread pool must not cut the output at the limit.
        public PipeReader(Stream stream) => End = Task.Factory.StartNew(
            () => Read(stream),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        public Task End { get; }

        public string Decode(Encoding encoding)
        {
            lock (_gate)
            {
                if (_collected is null)
                    return "";

                var length = (int)_collected.Length;
                var characters = new char[encoding.GetMaxCharCount(length)];
                // A child that still writes can be in the middle of a character, so only a closed pipe is read to its last byte.
                var count = encoding.GetDecoder().GetChars(_collected.GetBuffer(), 0, length, characters, 0, flush: End.IsCompleted);
                var start = count > 0 && characters[0] == ByteOrderMark ? 1 : 0;
                return new(characters, start, count - start);
            }
        }

        public void StopCollecting()
        {
            lock (_gate)
                _collected = null;
        }

        // Decodes nothing: a wrong byte must not stop the reading, because the command waits when the pipe is full.
        private void Read(Stream stream)
        {
            var bytes = new byte[4096];
            int count;
            while ((count = stream.Read(bytes, 0, bytes.Length)) > 0)
                Append(bytes, count);
        }

        // Its own method: a local copy of the stream in Read would keep it in memory while Read waits.
        private void Append(byte[] bytes, int count)
        {
            lock (_gate)
                _collected?.Write(bytes, 0, count);
        }
    }
}
