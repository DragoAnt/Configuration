namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class DockerTests
{
    private readonly SettingReader<DockerExtension> _reader = new();

    [ContainerFact]
    public async Task The_host_port_of_a_running_container_is_read_and_anything_else_is_an_error()
    {
        const string problem = "docker shows no IPv4 host port";
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = await OpenBao.Start(cancellation);

        _reader.Read($"http://localhost:~{{docker({container.Name}, {OpenBao.Port})}}")
            .Should().Be($"http://localhost:{container.HostPort}");
        _reader.Fail($"~{{docker({container.Name}, 8201)}}").Should().Contain(problem);
        _reader.Fail($"~{{docker('hunter2-{Guid.NewGuid():N}', {OpenBao.Port})}}").Should().Contain(problem);

        await container.Stop(cancellation);
        _reader.Fail($"~{{docker({container.Name}, {OpenBao.Port})}}").Should().Contain(problem).And.Contain("docker ps");
    }

    [Theory]
    [InlineData("")]
    [InlineData("--help")]
    [InlineData("-hunter2")]
    [InlineData(".hunter2")]
    [InlineData("hunter2 a")]
    [InlineData("hunter2/a")]
    [InlineData("hunter2é")]
    public void Another_container_name_is_an_error(string name) =>
        _reader.Fail($"~{{docker('{name}', 80)}}").Should().Contain("the container name is not valid");

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("+80")]
    [InlineData(" 80")]
    [InlineData("65536")]
    [InlineData("80/udp")]
    [InlineData("hunter2")]
    public void Another_port_is_an_error(string port) =>
        _reader.Fail($"~{{docker(abc-50, '{port}')}}").Should().Contain("the port is not a number from 1 to 65535");

    [Theory]
    [InlineData("0.0.0.0:32768\n[::]:32769", "32768")]
    [InlineData("[::]:32769\r\n127.0.0.1:32768\r\n0.0.0.0:32770", "32768")]
    [InlineData(":::32769\n0.0.0.0:32768", "32768")]
    [InlineData("[::]:32769", null)]
    [InlineData("32768", null)]
    [InlineData("hunter2", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_first_line_with_an_ipv4_address_counts(string? output, string? expected) =>
        DockerExtension.FindPort(output).Should().Be(expected);
}
