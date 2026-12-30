using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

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
        var error = await FailStart(() => WithLateValue("~{1pass(x)}"));

        error.Keys.Should().Equal("ConnectionStrings:Main");
    }

    [Fact]
    public async Task Options_that_are_validated_at_the_start_do_not_hide_other_wrong_keys()
    {
        var error = await FailStart(() => _factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("Contoso:Db", "~{1pass(y)}")
            .ConfigureServices(services => services.AddValidatedSettings())));

        error.Keys.Should().Equal("ConnectionStrings:Main", "Contoso:Db");
    }

    // The application can dispose its host before the factory asks it for a service; only that start is repeated.
    private static async Task<ExpressionException> FailStart(Func<WebApplicationFactory<Program>> create)
    {
        Exception? error = null;
        for (var attempt = 0; attempt < 5 && error is (null or ObjectDisposedException); attempt++)
        {
            await using var factory = create();
            error = Record.Exception(factory.CreateClient);
            error.Should().NotBeNull("the start must fail");
        }

        return error.Should().BeOfType<ExpressionException>().Which;
    }

    private WebApplicationFactory<Program> WithLateValue(string value) => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection([new("ConnectionStrings:Main", value)])));
}
