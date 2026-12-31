using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A call on the configuration builder and a call on the host builder, in both orders.</summary>
public sealed class CallOrderTests : IDisposable
{
    private const string Check = "ExpressionStartupCheck";

    // The folder of the tests has the appsettings.json of TestWeb.
    private readonly TempFolder _temp = new();
    private readonly RecordingLoggerProvider _log = new();

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    [InlineData("Production", false)]
    public async Task Both_orders_give_the_same_result_and_one_check(string environment, bool isHostFirst)
    {
        var builder = CreateBuilder(environment);
        if (isHostFirst)
            builder.AddConfigurationExpressions(AddStand);
        builder.Configuration.AddExpressions(isHostFirst ? _ => { } : AddStand);
        if (!isHostFirst)
            builder.AddConfigurationExpressions(_ => { });

        await CheckStart(builder.Build(), environment);

        SourceOf(builder.Configuration).Options.ContentRoot.Should().Be(builder.Environment.ContentRootPath);
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    [InlineData("Production", false)]
    public async Task Both_orders_work_on_the_older_host_builder(string environment, bool isHostFirst)
    {
        var builder = Host.CreateDefaultBuilder(Arguments(environment))
            .ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection([new("Db", "~{stand}")]))
            .ConfigureServices(AddLog);
        if (isHostFirst)
            builder.AddConfigurationExpressions(AddStand);
        builder.ConfigureAppConfiguration(configuration => configuration.AddExpressions(isHostFirst ? _ => { } : AddStand));
        if (!isHostFirst)
            builder.AddConfigurationExpressions(_ => { });

        await CheckStart(builder.Build(), environment);
    }

    [Theory]
    [InlineData("Production", "Development")]
    [InlineData("Development", "Production")]
    public void The_stricter_environment_wins_when_the_code_has_changed_the_one_of_the_host(string before, string after)
    {
        var builder = CreateBuilder(before);
        builder.Environment.EnvironmentName = after;
        builder.Configuration.AddExpressions(AddStand);

        builder.AddConfigurationExpressions(_ => { });

        SourceOf(builder.Configuration).Settings.EnvironmentName.Should().Be("Production");
        builder.Configuration.Invoking(it => it["Db"]).Should().Throw<ExpressionException>().Which.Code.Should().Be("not-local");
    }

    [Fact]
    public void The_environment_of_the_host_is_in_the_error_when_both_are_not_local()
    {
        var builder = CreateBuilder("Production");
        builder.Environment.EnvironmentName = "Staging";
        builder.Configuration.AddExpressions(AddStand);

        builder.AddConfigurationExpressions(_ => { });

        SourceOf(builder.Configuration).Settings.EnvironmentName.Should().Be("Staging");
    }

    [Fact]
    public void A_call_with_the_mode_Reject_stays_strict_after_the_call_on_the_host()
    {
        var builder = CreateBuilder("Development");
        builder.Configuration.AddExpressions(ExpressionMode.Reject, AddStand);

        builder.AddConfigurationExpressions(_ => { }).AddConfigurationExpressions(_ => { });

        builder.Configuration.Invoking(it => it["Db"]).Should().Throw<ExpressionException>()
            .Which.Message.Should().Contain("the mode is Reject");
    }

    [Fact]
    public void A_call_with_the_mode_Expand_is_not_enough_on_a_host_that_is_not_local()
    {
        var builder = CreateBuilder("Production");
        builder.Configuration.AddExpressions(ExpressionMode.Expand, AddStand);

        builder.AddConfigurationExpressions(_ => { });

        builder.Configuration.Invoking(it => it["Db"]).Should().Throw<ExpressionException>().Which.Code.Should().Be("not-local");
    }

    [Theory]
    [InlineData(null, "host")]
    [InlineData("contoso", "contoso")]
    public void The_content_root_of_the_host_replaces_only_a_found_one(string? set, string expected)
    {
        var builder = CreateBuilder("Development");
        builder.Environment.ContentRootPath = "host";
        builder.Configuration.AddExpressions(o => o.ContentRoot = set ?? o.ContentRoot);

        builder.AddConfigurationExpressions(_ => { });

        SourceOf(builder.Configuration).Options.ContentRoot.Should().Be(expected);
    }

    [Fact]
    public async Task A_warning_from_before_the_host_call_is_in_the_log_of_the_host()
    {
        var builder = CreateBuilder("Development");
        builder.Configuration.AddInMemoryCollection([new("Db", "~{fail}")]);
        builder.Configuration.AddExpressions(o => o.AddFunc("fail", _ => throw new InvalidDataException()).AddFallback("fail", _ => "dev"));
        builder.Configuration["Db"].Should().Be("dev");
        builder.AddConfigurationExpressions(_ => { });

        using var host = builder.Build();
        await host.StartAsync(TestContext.Current.CancellationToken);

        _log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Which.Text.Should().StartWith("Db: ");
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static void AddStand(ExpressionOptions options) => options.AddFunc("stand", _ => "abc-50");

    private static ExpressionConfigurationSource SourceOf(IConfigurationBuilder builder) =>
        builder.Sources.OfType<ExpressionConfigurationSource>().Single();

    private async Task CheckStart(IHost host, string environment)
    {
        using (host)
        {
            var token = TestContext.Current.CancellationToken;
            if (environment == "Production")
            {
                var error = (await FluentActions.Awaiting(() => host.StartAsync(token)).Should().ThrowAsync<ExpressionException>()).Which;
                error.Mistakes.Select(mistake => (mistake.Key, mistake.Code)).Should().Equal(("Db", "not-local"));
                _log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical);
                return;
            }

            await host.StartAsync(token);
            host.Services.GetRequiredService<IConfiguration>()["Db"].Should().Be("abc-50");
            host.Services.GetServices<IHostedService>().Should().ContainSingle(service => service.GetType().Name == Check);
            _log.Entries.Should().ContainSingle(entry => entry.Id == 2);
            await host.StopAsync(token);
        }
    }

    private string[] Arguments(string environment) =>
        [$"--environment={environment}", $"--contentRoot={_temp.Path}", "--hostBuilder:reloadConfigOnChange=false"];

    private void AddLog(IServiceCollection services) =>
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));

    private HostApplicationBuilder CreateBuilder(string environment)
    {
        var builder = Host.CreateApplicationBuilder(Arguments(environment));
        builder.Configuration.AddInMemoryCollection([new("Db", "~{stand}")]);
        AddLog(builder.Services);
        return builder;
    }
}
