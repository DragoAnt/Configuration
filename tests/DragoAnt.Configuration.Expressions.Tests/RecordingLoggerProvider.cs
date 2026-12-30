using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record LogEntry(string Category, LogLevel Level, int Id, string Text);

internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    public const string ExpressionsCategory = "DragoAnt.Configuration.Expressions";

    private readonly ConcurrentQueue<LogEntry> _entries = new();
    private readonly ConcurrentDictionary<int, IReadOnlyDictionary<string, object?>> _properties = new();

    public IReadOnlyList<LogEntry> Entries => [.. _entries.Where(entry => entry.Category == ExpressionsCategory)];

    public Action<string> OnEntry { get; set; } = _ => { };

    /// <summary>The structured values of the last entry of the package with this id.</summary>
    public IReadOnlyDictionary<string, object?> PropertiesOf(int id) => _properties[id];

    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    public ILoggerFactory CreateFactory(LogLevel level = LogLevel.Trace) =>
        LoggerFactory.Create(logging => logging.SetMinimumLevel(level).AddProvider(this));

    public void Dispose()
    {
    }

    private sealed class Logger(RecordingLoggerProvider owner, string category) : ILogger
    {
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
            var text = formatter(state, exception);
            owner._entries.Enqueue(new(category, logLevel, eventId.Id, text));
            if (category != ExpressionsCategory)
                return;

            if (state is IEnumerable<KeyValuePair<string, object?>> properties)
                owner._properties[eventId.Id] = properties.ToDictionary(property => property.Key, property => property.Value);
            owner.OnEntry(text);
        }
    }
}
