using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Logging;

namespace Web.Tests;

/// <summary>Keeps the error that the host logs when its start fails.</summary>
internal sealed class StartErrorLog : ILoggerProvider, ILogger
{
    private readonly TaskCompletionSource<ExpressionException> _error = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<ExpressionException> Error => _error.Task;

    public ILogger CreateLogger(string categoryName) => this;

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
        if (exception is ExpressionException error)
            _error.TrySetResult(error);
    }

    public void Dispose()
    {
    }
}
