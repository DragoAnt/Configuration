using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Reads one value through the real provider and checks that no error and no log entry has the secret.</summary>
internal sealed class ExtensionReader<T> : IDisposable
    where T : ExpressionExtension, new()
{
    public const string Secret = "hunter2";

    private const string Key = "Db";

    private readonly RecordingLoggerProvider _log = new();
    private readonly ILoggerFactory _factory;

    public ExtensionReader() => _factory = _log.CreateFactory();

    public IReadOnlyList<LogEntry> Entries => _log.Entries;

    public void Dispose() => _factory.Dispose();

    public string? Read(string text, Action<T>? configure = null)
    {
        using var root = (ConfigurationRoot)new ConfigurationBuilder()
            .AddInMemoryCollection([KeyValuePair.Create(Key, (string?)text)])
            .AddExpressions(ExpressionMode.Expand, o =>
            {
                o.LoggerFactory = _factory;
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
            Entries.Should().NotContain(entry => entry.Text.Contains(Secret));
        }
    }

    public string Fail(string text, Action<T>? configure = null)
    {
        ExpressionException? error = null;
        string? value = null;
        try
        {
            value = Read(text, configure);
        }
        catch (ExpressionException exception)
        {
            error = exception;
        }

        error.Should().NotBeNull("the value was '{0}'", value);
        error!.ToString().Should().NotContain(Secret);
        error.Message.Should().StartWith($"{Key}: ").And.Contain("Fix: ").And.Contain("Docs: ");
        return error.Message;
    }
}
