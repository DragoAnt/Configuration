using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads values with the Azure function through the real provider.</summary>
internal static class AzureReader
{
    public const string Secret = "hunter2";

    public static string? Read(string value, Action<AzureExtension> configure) => Build(configure, ("Db", value))["Db"];

    /// <summary>Returns the message of the error, after a check that neither it nor the log has the secret.</summary>
    public static string Fail(string expression, Action<AzureExtension> configure)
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
                o.AddExtension<AzureExtension>(azure =>
                {
                    azure.FallbackOnFailure = true;
                    configure(azure);
                });
            })
            .Build();

        var read = () => root["Db"];

        var error = read.Should().Throw<ExpressionException>().Which;
        error.ToString().Should().NotContain(Secret);
        root["Logged"].Should().Be("abc-50");
        log.Entries.Should().NotContain(entry => entry.Text.Contains(Secret))
            .And.ContainSingle(entry => entry.Text.Contains("because the function"));
        return error.Message;
    }

    public static IConfigurationRoot Build(Action<AzureExtension> configure, params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => KeyValuePair.Create(value.Key, (string?)value.Value)))
            .AddExpressions(ExpressionMode.Expand, o => o.AddExtension(configure))
            .Build();
}
