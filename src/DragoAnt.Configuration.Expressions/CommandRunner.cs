using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal sealed record CommandResult(int ExitCode, string Output, string Error);

internal static class CommandRunner
{
    private const int WindowsNameTooLong = 206;
    private const int UnixArgumentsTooLong = 7;
    private const int LongestWindowsFolder = 258;

    private static readonly TimeSpan PipeLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(50);
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <remarks>The variables take the place of those of this process; null removes one.</remarks>
    public static string? Run(
        ExpressionContext context,
        string fileName,
        IEnumerable<string> arguments,
        IReadOnlyList<(string Name, string? Value)>? variables = null) =>
        Run(context, fileName, arguments, readsFailure: false, variables ?? []) is { ExitCode: 0 } result
            ? WithoutLastLineBreak(result.Output)
            : null;

    public static CommandResult RunWithExitCode(
        ExpressionContext context,
        string fileName,
        IEnumerable<string> arguments,
        IReadOnlyList<(string Name, string? Value)>? variables = null) =>
        Run(context, fileName, arguments, readsFailure: true, variables ?? []);

    private static CommandResult Run(
        ExpressionContext context,
        string fileName,
        IEnumerable<string> arguments,
        bool readsFailure,
        IReadOnlyList<(string Name, string? Value)> variables)
    {
        var cancellationToken = context.CancellationToken;
        cancellationToken.ThrowIfCancellationRequested();

        var file = CommandFinder.Find(fileName, Environment.GetEnvironmentVariable("PATH"))
            ?? throw Errors.CommandNotFound(fileName);

        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = string.IsNullOrEmpty(context.ContentRoot)
                ? Path.GetDirectoryName(file)
                : context.RequireExistingContentRoot(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        foreach (var (name, value) in variables)
        {
            start.Environment.Remove(name);
            if (value is not null)
                start.Environment[name] = value;
        }

        start.Isolate();

        using var process = Start(context, fileName, start);
        process.StandardInput.Close();
        var output = new PipeReader(process.StandardOutput.BaseStream);
        var error = new PipeReader(process.StandardError.BaseStream);
        try
        {
            WaitForExit(process, CheckSize, cancellationToken);
            WaitForPipes(output, error);
            CheckSize();
            if (process.ExitCode != 0 && !readsFailure)
                return new(process.ExitCode, "", "");

            var result = new CommandResult(
                process.ExitCode,
                output.Decode(StrictUtf8),
                error.Decode(process.StandardError.CurrentEncoding));

            // Last: a child that still writes can reach the limit at any time, and then the text is empty.
            CheckSize();
            return result;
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

        void CheckSize()
        {
            if (output.IsTooLarge || error.IsTooLarge)
                throw context.Fail($"the command '{fileName}' wrote more than 16 MB.", "make the command write only the value.");
        }
    }

    private static Process Start(ExpressionContext context, string fileName, ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start)!;
        }
        catch (Win32Exception) when (OperatingSystem.IsWindows() && start.WorkingDirectory.Length > LongestWindowsFolder)
        {
            throw context.Fail(
                $"the command '{fileName}' cannot be started, because the path of the content root is too long.",
                $"move the project to a folder with a path of at most {LongestWindowsFolder} characters: Windows starts no program in a longer one.");
        }
        catch (Win32Exception error) when (error.NativeErrorCode == (OperatingSystem.IsWindows() ? WindowsNameTooLong : UnixArgumentsTooLong))
        {
            throw context.Fail(
                $"the arguments for the command '{fileName}' are too long.",
                "pass shorter arguments, or write the long text into a file and pass its path.");
        }
        catch (Win32Exception)
        {
            throw context.Fail(
                $"the command '{fileName}' cannot be started.",
                $"check that '{start.FileName}' is a program for this system, and that this user may execute it and open the folder it runs in; "
                + "to use another program with this name, put its folder before this one in PATH.");
        }
    }

    // Not WaitForExitAsync: it needs a free thread of the pool to end.
    private static void WaitForExit(Process process, Action check, CancellationToken cancellationToken)
    {
        try
        {
            while (!process.WaitForExit(CheckInterval))
            {
                cancellationToken.ThrowIfCancellationRequested();
                check();
            }
        }
        catch (Exception error) when (error is OperationCanceledException or ExpressionException)
        {
            Stop(process);
            throw;
        }
    }

    private static void WaitForPipes(PipeReader output, PipeReader error)
    {
        // A child that still runs holds the pipes open; the output of the command itself is complete.
        var end = Task.WhenAll(output.End, error.End);
#pragma warning disable VSTHRD002 // A configuration value is read without await.
        if (Task.WaitAny([end], PipeLimit) == 0)
            end.GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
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
        private const int SizeLimit = 16 * 1024 * 1024;

        private readonly object _gate = new();
        private MemoryStream? _collected = new();
        private volatile bool _isTooLarge;

        // An own thread: a busy thread pool must not cut the output at the limit.
        public PipeReader(Stream stream) => End = Task.Factory.StartNew(
            () => Read(stream),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        public Task End { get; }

        public bool IsTooLarge => _isTooLarge;

        public string Decode(Encoding encoding)
        {
            lock (_gate)
            {
                if (_collected is null)
                    return "";

                var length = (int)_collected.Length;
                var characters = new char[encoding.GetMaxCharCount(length)];
                var count = encoding.GetDecoder().GetChars(_collected.GetBuffer(), 0, length, characters, 0, flush: true);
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
            {
                if (_collected?.Length + count > SizeLimit)
                {
                    _collected = null;
                    _isTooLarge = true;
                }

                _collected?.Write(bytes, 0, count);
            }
        }
    }
}
