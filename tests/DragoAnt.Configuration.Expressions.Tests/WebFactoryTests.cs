using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class WebFactoryTests : IDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task A_late_plain_value_replaces_the_expression_and_the_function_never_runs()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var factory = WithLateValue("plain");
        using var client = factory.CreateClient();

        (await client.GetStringAsync("/db", cancellation)).Should().Be("plain");
        (await client.GetStringAsync("/runs", cancellation)).Should().Be("0");
    }

    [Fact]
    public async Task Without_a_late_value_the_expression_is_replaced()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var client = _factory.CreateClient();

        (await client.GetStringAsync("/db", cancellation)).Should().Be("hunter2 x 1");
        (await client.GetStringAsync("/runs", cancellation)).Should().Be("1");
    }

    [Fact]
    public async Task A_late_expression_stops_the_start()
    {
        var log = new RecordingLoggerProvider();
        await using var late = WithLateValue("~{1pass(x)}");
        await using var factory = late.WithWebHostBuilder(builder =>
            builder.ConfigureLogging(logging => logging.AddProvider(log)));

        var start = () => factory.CreateClient();

        // The application can dispose its host before the factory has read the error, so the type here is not certain.
        start.Should().Throw<Exception>();
        log.Exceptions.OfType<ExpressionException>().Should().ContainSingle()
            .Which.Keys.Should().Equal("ConnectionStrings:Main");
    }

    private WebApplicationFactory<Program> WithLateValue(string value) => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection([new("ConnectionStrings:Main", value)])));
}
