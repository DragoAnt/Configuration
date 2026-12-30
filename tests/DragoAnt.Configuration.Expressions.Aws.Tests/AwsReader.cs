using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads values with the AWS functions through the real provider; no error and no log entry may have the secret.</summary>
internal static class AwsReader
{
    public const string Secret = "hunter2";

    private const string FallbackWarning = "because the function";

    public static string? Read(string value, Action<AwsExtension> configure)
    {
        using var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        try
        {
            return Build(configure, factory, ("Db", value))["Db"];
        }
        finally
        {
            HasNoSecret(log);
        }
    }

    /// <summary>Checks that the function has no value, which is not a failure.</summary>
    public static void HasNoValue(string expression, Action<AwsExtension> configure)
    {
        using var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        var root = Build(configure, factory, ("Db", $"~{{{expression}}}"), ("Logged", $"~{{{expression} ?? abc-50}}"));

        ReadError(root).Should().Contain("has no value");
        root["Logged"].Should().Be("abc-50");

        log.Entries.Should().NotBeEmpty().And.NotContain(entry => entry.Text.Contains(FallbackWarning));
        HasNoSecret(log);
    }

    /// <summary>Checks that the function fails, and returns the message.</summary>
    public static string Fail(string expression, Action<AwsExtension> configure)
    {
        using var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        var root = Build(
            aws =>
            {
                aws.FallbackOnFailure = true;
                configure(aws);
            },
            factory,
            ("Db", $"~{{{expression}}}"),
            ("Logged", $"~{{{expression} ?? abc-50}}"));

        var message = ReadError(root);
        root["Logged"].Should().Be("abc-50");

        log.Entries.Should().ContainSingle(entry => entry.Text.Contains(FallbackWarning));
        HasNoSecret(log);
        return message;
    }

    public static IConfigurationRoot Build(
        Action<AwsExtension> configure,
        ILoggerFactory? factory,
        params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = factory;
                o.AddExtension(configure);
            })
            .Build();

    private static string ReadError(IConfigurationRoot root)
    {
        var read = () => root["Db"];
        var error = read.Should().Throw<ExpressionException>().Which;
        error.ToString().Should().NotContain(Secret);
        return error.Message;
    }

    private static void HasNoSecret(RecordingLoggerProvider log) =>
        log.Entries.Should().NotContain(entry => entry.Text.Contains(Secret));
}
