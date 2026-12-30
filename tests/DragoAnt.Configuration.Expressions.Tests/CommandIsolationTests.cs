#if NET11_0_OR_GREATER
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.CompilerServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>What the build for .NET 11 adds to a command that runs.</summary>
public sealed class CommandIsolationTests : IDisposable
{
    private const string FileVariable = "CONTOSO_HANGING_COMMAND_FILE";
    private const int Limit = 60_000;

    private readonly TempFolder _temp = new();

    private string IdFile => Path.Combine(_temp.Path, "id.txt");

    public void Dispose() => _temp.Dispose();

    // The test starts this assembly a second time, as the application that is killed.
    [ModuleInitializer]
    internal static void HangAsApplication()
    {
        if (Environment.GetEnvironmentVariable(FileVariable) is not { } file)
            return;

        new ExpressionContext(null, CancellationToken.None).RunCommand(Probe.File, "sleep", file);
        Environment.Exit(0);
    }

    [Fact(Timeout = Limit)]
    public async Task A_command_ends_when_the_application_is_killed()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows ends a command together with its application.");
        var cancellation = TestContext.Current.CancellationToken;
        var start = new ProcessStartInfo(Path.ChangeExtension(typeof(CommandIsolationTests).Assembly.Location, ".exe"))
        {
            CreateNoWindow = true,
            Environment = { [FileVariable] = IdFile },
        };

        using var application = Process.Start(start)!;
        int? command = null;
        try
        {
            command = await Probe.ReadProcessId(IdFile, cancellation);
            Probe.IsRunning(command.Value).Should().BeTrue();

            application.Kill();

            await Probe.WaitForEnd(command.Value, cancellation);
        }
        finally
        {
            application.Kill(entireProcessTree: true);
            if (command is { } id)
                await Probe.Stop(id, CancellationToken.None);
        }
    }

    [Fact(Timeout = Limit)]
    public async Task A_running_command_does_not_hold_a_pipe_of_the_application_open()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var context = new ExpressionContext(null, source.Token);
        using var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);

        var run = Task.Run(() => context.RunCommand(Probe.File, "sleep", IdFile), CancellationToken.None);
        try
        {
            await Probe.ReadProcessId(IdFile, cancellation);
            pipe.DisposeLocalCopyOfClientHandle();

            var end = await Task.Run(pipe.ReadByte, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10), cancellation);

            end.Should().Be(-1, "nobody can write to the pipe any more");
            run.IsCompleted.Should().BeFalse();
        }
        finally
        {
            await source.CancelAsync();
            await Task.WhenAny(run);
        }
    }
}
#endif
