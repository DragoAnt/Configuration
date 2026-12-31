using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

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
    public async Task A_late_expression_is_replaced_when_the_test_adds_the_expressions_again()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(configuration => configuration
            .AddInMemoryCollection([new("ConnectionStrings:Main", "late ~{1pass(x)}")])
            .AddExpressions(_ => { })));
        using var client = factory.CreateClient();

        (await client.GetStringAsync("/db", cancellation)).Should().StartWith("late hunter2");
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
        var error = await FailStart(WithLateValue("~{1pass(x)}"));

        error.Keys.Should().Equal("ConnectionStrings:Main");
    }

    [Fact]
    public async Task Options_that_are_validated_at_the_start_do_not_hide_other_wrong_keys()
    {
        var error = await FailStart(_factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("Contoso:Db", "~{1pass(y)}")
            .ConfigureServices(services => services.AddValidatedSettings())));

        error.Keys.Should().Equal("ConnectionStrings:Main", "Contoso:Db");
    }

    [Fact]
    public async Task The_call_on_the_configuration_finds_the_environment_of_the_factory()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var factory = WithCallOnConfiguration("Development");
        using var client = factory.CreateClient();

        (await client.GetStringAsync("/db", cancellation)).Should().Be("hunter2 x 1");
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task The_check_after_Build_stops_the_start_in_another_environment_of_the_factory(string environment)
    {
        await using var factory = WithCallOnConfiguration(environment);

        var error = factory.Invoking(it => it.CreateClient()).Should().Throw<ExpressionException>().Which;

        error.Keys.Should().Equal("ConnectionStrings:Main");
        error.Message.Should().Contain($"in the environment '{environment}'");
    }

    private WebApplicationFactory<Program> WithCallOnConfiguration(string environment) => _factory.WithWebHostBuilder(builder =>
        builder.UseEnvironment(environment).UseSetting("Call", "configuration"));

    // CreateClient can throw an ObjectDisposedException instead: the application disposes its host while the factory still asks it for a service.
    private static async Task<ExpressionException> FailStart(WebApplicationFactory<Program> failing)
    {
        using var log = new StartErrorLog();
        await using var factory = failing.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddLogging(logging => logging.AddProvider(log))));

        Record.Exception(factory.CreateClient).Should().NotBeNull("the start must fail");

        var error = await log.Error.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return error.Should().BeOfType<ExpressionException>().Which;
    }

    private WebApplicationFactory<Program> WithLateValue(string value) => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection([new("ConnectionStrings:Main", value)])));

    /// <summary>Keeps the exception that the host logs when its start fails.</summary>
    private sealed class StartErrorLog : ILoggerProvider, ILogger
    {
        private const string HostCategory = "Microsoft.Extensions.Hosting.Internal.Host";
        private const string StartFailed = "Hosting failed to start";

        private readonly TaskCompletionSource<Exception> _error = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Exception> Error => _error.Task;

        public ILogger CreateLogger(string categoryName) => categoryName == HostCategory ? this : NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (exception is not null && formatter(state, exception) == StartFailed)
                _error.TrySetResult(exception);
        }

        public void Dispose()
        {
        }
    }
}
