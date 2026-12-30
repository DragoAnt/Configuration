using DragoAnt.Configuration.Expressions.Hosting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

    // CreateClient can throw an ObjectDisposedException instead: the application disposes its host while the factory still asks it for a service.
    private static async Task<ExpressionException> FailStart(WebApplicationFactory<Program> failing)
    {
        using var log = new StartErrorLog();
        await using var factory = failing.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddLogging(logging => logging.AddProvider(log));
#if !NET10_0_OR_GREATER
            LogErrorOfCheck(services);
#endif
        }));

        Record.Exception(factory.CreateClient).Should().NotBeNull("the start must fail");

        var error = await log.Error.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        return error.Should().BeOfType<ExpressionException>().Which;
    }

#if !NET10_0_OR_GREATER
    // The host of .NET 8 does not log an error of a constructor, as the one of .NET 10 does.
    private static void LogErrorOfCheck(IServiceCollection services)
    {
        var check = services.Single(service => service.ImplementationType == typeof(ExpressionStartupCheck));
        services[services.IndexOf(check)] = ServiceDescriptor.Singleton<IHostedService>(provider =>
        {
            try
            {
                return ActivatorUtilities.CreateInstance<ExpressionStartupCheck>(provider);
            }
            catch (Exception error)
            {
                provider.GetRequiredService<ILoggerFactory>().CreateLogger(StartErrorLog.HostCategory)
                    .LogError(error, StartErrorLog.StartFailed);
                throw;
            }
        });
    }
#endif

    private WebApplicationFactory<Program> WithLateValue(string value) => _factory.WithWebHostBuilder(builder =>
        builder.ConfigureAppConfiguration(configuration =>
            configuration.AddInMemoryCollection([new("ConnectionStrings:Main", value)])));

    /// <summary>Keeps the exception that the host logs when its start fails.</summary>
    private sealed class StartErrorLog : ILoggerProvider, ILogger
    {
        public const string HostCategory = "Microsoft.Extensions.Hosting.Internal.Host";
        public const string StartFailed = "Hosting failed to start";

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
