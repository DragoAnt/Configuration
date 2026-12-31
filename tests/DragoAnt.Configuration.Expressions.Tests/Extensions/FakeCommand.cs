using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record Reply(int ExitCode, string Output = "", string Error = "");

/// <summary>The command probe under another name; the test gives the reply for each call.</summary>
internal sealed class FakeCommand : IDisposable
{
    private readonly ConcurrentQueue<string[]> _calls = new();
    private readonly ConcurrentQueue<string> _locales = new();
    private readonly ConcurrentQueue<string> _charsets = new();
    private readonly CancellationTokenSource _end = new();
    private readonly Func<string[], Reply?> _answer;
    private readonly Task _listener;

    /// <param name="name">The name without an extension.</param>
    /// <param name="answer">Gets the arguments; without a reply the command waits.</param>
    public FakeCommand(string name, Func<string[], Reply?> answer)
    {
        _answer = answer;
        Folder = Directory.CreateTempSubdirectory("expressions-").FullName;

        var program = Path.GetFileName(Probe.File);
        foreach (var file in Directory.GetFiles(Probe.Folder, $"{Probe.Name}*"))
        {
            var copy = Path.GetFileName(file);
            System.IO.File.Copy(file, Path.Combine(Folder, copy == program ? name + Path.GetExtension(program) : copy));
        }

        System.IO.File.WriteAllText(Path.Combine(Folder, "pipe.txt"), PipeName);
        File = Path.Combine(Folder, name + Path.GetExtension(program));
        _listener = Task.Factory.StartNew(Listen, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    public string Folder { get; }

    public string File { get; }

    public string PipeName { get; } = Guid.NewGuid().ToString("N");

    public IReadOnlyList<string[]> Calls => [.. _calls];

    /// <summary>The variable LC_ALL of each call, or an empty text.</summary>
    public IReadOnlyList<string> Locales => [.. _locales];

    /// <summary>The variable CHARSET of each call, or an empty text.</summary>
    public IReadOnlyList<string> Charsets => [.. _charsets];

    public void Dispose()
    {
        _end.Cancel();
        _listener.Wait(TimeSpan.FromSeconds(10));
        _end.Dispose();
        DeleteFolder();
    }

    private void Listen()
    {
        try
        {
            while (true)
            {
                using var pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                try
                {
                    pipe.WaitForConnectionAsync(_end.Token).GetAwaiter().GetResult();
                    Answer(pipe);
                }
                catch (IOException)
                {
                    // The command was stopped in the middle of its call.
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The test is over.
        }
    }

    private void Answer(NamedPipeServerStream pipe)
    {
        var reader = new StreamReader(pipe);
        // A command that is stopped early closes the pipe without a line.
        if (reader.ReadLine() is not { } line)
            return;

        var call = JsonSerializer.Deserialize<string[]>(line)!;
        string[] arguments = [.. call.Skip(2)];
        _locales.Enqueue(call[0]);
        _charsets.Enqueue(call[1]);
        _calls.Enqueue(arguments);
        if (GetReply(arguments) is not { } reply)
        {
            // Ends when the command is stopped.
            reader.ReadLine();
            return;
        }

        string[] parts = [reply.ExitCode.ToString(CultureInfo.InvariantCulture), reply.Output, reply.Error];
        var writer = new StreamWriter(pipe);
        writer.WriteLine(JsonSerializer.Serialize(parts));
        writer.Flush();
        // Ends when the command has read the reply and closed the pipe.
        reader.ReadLine();
    }

    private Reply? GetReply(string[] arguments)
    {
        try
        {
            return _answer(arguments);
        }
        catch (Exception error)
        {
            return new(70, Error: error.ToString());
        }
    }

    // A program that was just stopped can still hold its file for a moment.
    private void DeleteFolder()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(Folder, recursive: true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException && attempt < 100)
            {
                Thread.Sleep(50);
            }
        }
    }
}
