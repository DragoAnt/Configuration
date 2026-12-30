using System.IO.Pipes;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A path that blocks who reads it, because nobody writes.</summary>
internal sealed class SilentPipe : IDisposable
{
    private readonly List<NamedPipeServerStream> _servers = [];

    public SilentPipe(string folder)
    {
        var name = $"contoso-{Guid.NewGuid():N}";
        if (OperatingSystem.IsWindows())
        {
            // A check whether the path exists can already take one of them.
            const int count = 4;
            File = $@"\\.\pipe\{name}";
            for (var index = 0; index < count; index++)
                _servers.Add(new(name, PipeDirection.Out, count));
            return;
        }

        File = Path.Combine(folder, name);
        new ExpressionContext(folder, TestContext.Current.CancellationToken).RunCommand("mkfifo", File)
            .Should().NotBeNull();
    }

    public string File { get; }

    public void Dispose()
    {
        _servers.ForEach(server => server.Dispose());

        // Opening a pipe for both directions does not wait, and it wakes a reader that is left behind.
        if (!OperatingSystem.IsWindows())
            new FileStream(File, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite).Dispose();
    }
}
