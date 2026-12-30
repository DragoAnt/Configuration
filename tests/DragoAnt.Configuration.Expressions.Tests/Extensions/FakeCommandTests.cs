using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class FakeCommandTests
{
    [Fact]
    public void The_socket_of_the_pipe_has_a_path_that_macos_allows()
    {
        // The temp folder of a user on macOS, and the prefix that .NET puts before a pipe name.
        const string start = "/var/folders/ab/0123456789abcdef0123456789abcd/T/CoreFxPipe_";
        const int limit = 104;
        using var command = new FakeCommand("contoso", _ => new(0));

        // The path ends with a zero byte.
        (Encoding.UTF8.GetByteCount(start + command.PipeName) + 1).Should().BeLessThanOrEqualTo(limit);
    }
}
