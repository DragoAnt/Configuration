using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads values through the real provider with one extension, and checks every error for the secret.</summary>
internal sealed class LocalValues<T> : IDisposable
    where T : ExpressionExtension, new()
{
    public const string Secret = "hunter2";

    private readonly RecordingLoggerProvider _log = new();
    private readonly ILoggerFactory _factory;
    private readonly IConfigurationRoot _root;
    private int _count;

    public LocalValues(string? contentRoot, Action<T>? configure = null)
    {
        _factory = _log.CreateFactory();
        _root = new ConfigurationBuilder()
            .AddInMemoryCollection()
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.ContentRoot = contentRoot;
                o.LoggerFactory = _factory;
                o.FunctionTimeout = RealCommand.Timeout;
                o.AddExtension(configure);
            })
            .Build();
    }

    public IEnumerable<string> Log => _log.Entries.Select(entry => entry.Text);

    public string? Read(string text)
    {
        var key = $"Key{_count++}";
        _root[key] = text;
        return _root[key];
    }

    public string Fail(string text)
    {
        var read = () => Read(text);

        var error = read.Should().Throw<ExpressionException>().Which;

        error.ToString().Should().NotContain(Secret);
        Log.Should().NotContain(entry => entry.Contains(Secret));
        error.Message.Should().Contain("Fix: ").And.Contain("Docs: ");
        return error.Message;
    }

    public void Dispose() => _factory.Dispose();
}
