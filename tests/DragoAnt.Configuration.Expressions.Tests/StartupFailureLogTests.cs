using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The one entry that the check at the start of a host writes before it throws.</summary>
public sealed class StartupFailureLogTests
{
    private const string Secret = "hunter2";

    private readonly RecordingLoggerProvider _log = new();

    [Fact]
    public async Task The_entry_has_the_same_mistakes_as_the_exception_and_appears_once()
    {
        var error = await FailStart(
            o => o.AddFunc("none", (_, _) => null).AddFunc("secret", _ => Secret).AddFunc("fail", _ => throw new InvalidDataException(Secret)),
            ("A", $"~{{none('{Secret}') }}"),
            ("B", "~{fail}~{secret}"),
            ("ConfigurationExpressions:Vars:Typo", Secret));

        error.Mistakes.Select(mistake => mistake.Code).Should().BeEquivalentTo("unused-variable", "no-value", "function-failed");
        var entry = _log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical).Which;
        entry.Id.Should().Be(6);
        entry.Text.Should().Be(error.Message).And.NotContain(Secret);

        var properties = _log.PropertiesOf(6);
        properties["Count"].Should().Be(3);
        for (var index = 0; index < error.Mistakes.Count; index++)
        {
            var mistake = error.Mistakes[index];
            mistake.Source.Should().Be("MemoryConfigurationProvider");
            properties[$"Code{index + 1}"].Should().Be(mistake.Code);
            properties[$"Key{index + 1}"].Should().Be(mistake.Key);
            properties[$"Source{index + 1}"].Should().Be(mistake.Source);
            properties[$"Docs{index + 1}"].Should().Be($"https://dragoant.github.io/Configuration/errors/#{mistake.Code}");
        }

        properties.Values.Select(value => $"{value}").Should().NotContain(value => value.Contains(Secret));
    }

    [Fact]
    public async Task A_mistake_without_a_key_is_written_too()
    {
        var builder = CreateBuilder();
        builder.AddConfigurationExpressions(o => o.MustBeLast = true);

        // The host reads its own settings in Build, so an earlier source would already stop that call.
        var error = await FailStart(builder, () => builder.Configuration.AddInMemoryCollection([new("Plain", "x")]));

        _log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical).Which.Text.Should().Be(error.Message);
        _log.PropertiesOf(6)["Code1"].Should().Be("must-be-last");
        _log.PropertiesOf(6)["Key1"].Should().BeNull();
        _log.PropertiesOf(6)["Source1"].Should().Be("MemoryConfigurationProvider");
    }

    [Fact]
    public async Task A_configuration_without_expressions_is_written_too()
    {
        var builder = CreateBuilder();
        builder.AddConfigurationExpressions(_ => { });
        builder.Services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());

        await FailStart(builder);

        _log.PropertiesOf(6)["Code1"].Should().Be("expressions-missing");
    }

    [Fact]
    public void A_check_without_a_host_writes_no_entry()
    {
        var root = new ConfigurationBuilder().AddInMemoryCollection([new("A", "~{none}")])
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = _log.CreateFactory();
                o.AddFunc("none", _ => null);
            })
            .Build();

        var verify = root.VerifyExpressions;

        verify.Should().Throw<ExpressionException>();
        _log.Entries.Should().BeEmpty();
    }

    private Task<ExpressionException> FailStart(Action<ExpressionOptions> configure, params (string Key, string Value)[] values)
    {
        var builder = CreateBuilder();
        builder.Configuration.AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)));
        builder.AddConfigurationExpressions(configure);
        return FailStart(builder);
    }

    private static async Task<ExpressionException> FailStart(HostApplicationBuilder builder, Action? afterBuild = null)
    {
        using var host = builder.Build();
        afterBuild?.Invoke();
        var start = () => host.StartAsync(TestContext.Current.CancellationToken);
        return (await start.Should().ThrowAsync<ExpressionException>()).Which;
    }

    private HostApplicationBuilder CreateBuilder()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new() { EnvironmentName = "Development" });
        builder.Services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(_log));
        return builder;
    }
}
