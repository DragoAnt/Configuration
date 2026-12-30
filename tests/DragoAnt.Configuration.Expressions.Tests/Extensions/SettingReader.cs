using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads one value through the real provider with one extension, and checks that no text shows the secret.</summary>
internal sealed class SettingReader<T>(Action<T>? configure = null)
    where T : ExpressionExtension, new()
{
    public const string Secret = "hunter2";

    private const string Key = "Main";

    public string? Read(string text) => Read(text, configure, out _);

    /// <summary>Returns the message of the error; the same failure is also checked in the log, as the reason of a fallback.</summary>
    public string Fail(string expression)
    {
        var read = () => Read(expression);
        var error = read.Should().Throw<ExpressionException>().Which;
        error.ToString().Should().NotContain(Secret);
        error.Message.Should().StartWith($"{Key}: ").And.Contain("Fix: ").And.Contain("Docs: ");

        expression.Should().EndWith("}");
        Read($"{expression[..^1]} ?? none}}", AllowFallback, out var log).Should().Be("none");
        log.Should().ContainSingle();
        return error.Message;
    }

    private void AllowFallback(T extension)
    {
        configure?.Invoke(extension);
        extension.FallbackOnFailure = true;
    }

    private static string? Read(string text, Action<T>? configure, out IReadOnlyList<LogEntry> log)
    {
        var recorder = new RecordingLoggerProvider();
        using var factory = recorder.CreateFactory();
        var root = new ConfigurationBuilder()
            .AddInMemoryCollection([KeyValuePair.Create(Key, (string?)text)])
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = factory;
                o.FunctionTimeout = RealCommand.Timeout;
                o.AddExtension(configure);
            })
            .Build();
        try
        {
            return root[Key];
        }
        finally
        {
            log = recorder.Entries;
            log.Should().NotContain(entry => entry.Text.Contains(Secret));
        }
    }
}
