using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads one value with the AWS functions through the real provider.</summary>
internal static class AwsReader
{
    public const string Secret = "hunter2";

    public static string? Read(string value, Action<AwsExtension> configure) => Build(configure, ("Db", value))["Db"];

    /// <summary>Returns the message of the error, after a check that neither it nor the log has the secret.</summary>
    public static string Fail(string expression, Action<AwsExtension> configure)
    {
        using var log = new RecordingLoggerProvider();
        using var factory = log.CreateFactory();
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Db"] = $"~{{{expression}}}",
                ["Logged"] = $"~{{{expression} ?? abc-50}}",
            })
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = factory;
                o.AddExtension<AwsExtension>(aws =>
                {
                    aws.FallbackOnFailure = true;
                    configure(aws);
                });
            })
            .Build();

        var read = () => root["Db"];

        var error = read.Should().Throw<ExpressionException>().Which;
        error.ToString().Should().NotContain(Secret);
        root["Logged"].Should().Be("abc-50");
        log.Entries.Should().ContainSingle(entry => entry.Text.Contains("because the function"))
            .Which.Text.Should().NotContain(Secret);
        return error.Message;
    }

    public static IConfigurationRoot Build(Action<AwsExtension> configure, params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .AddExpressions(ExpressionMode.Expand, o => o.AddExtension(configure))
            .Build();
}
