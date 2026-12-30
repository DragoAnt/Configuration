using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record LogEntry(string Category, LogLevel Level, int Id, string Text);

internal sealed class RecordingLoggerProvider : ILoggerProvider
{
    public const string ExpressionsCategory = "DragoAnt.Configuration.Expressions";

    private readonly ConcurrentQueue<Exception> _exceptions = new();
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyCollection<Exception> Exceptions => _exceptions;

    public IReadOnlyList<LogEntry> Entries => [.. _entries.Where(entry => entry.Category == ExpressionsCategory)];

    public Action<string> OnEntry { get; set; } = _ => { };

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
            if (exception is not null)
                owner._exceptions.Enqueue(exception);

            var text = formatter(state, exception);
            owner._entries.Enqueue(new(category, logLevel, eventId.Id, text));
            if (category == ExpressionsCategory)
                owner.OnEntry(text);
        }
    }
}
