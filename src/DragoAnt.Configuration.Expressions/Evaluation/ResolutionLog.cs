using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal enum FallbackKind
{
    InCode,
    InText,
}

/// <summary>Logs each expression once; entries wait in memory until there is a log.</summary>
internal sealed partial class ResolutionLog(ExpressionOptions options)
{
    private const string Category = "DragoAnt.Configuration.Expressions";
    private const int Limit = 10_000;

    private readonly object _gate = new();
    private readonly HashSet<(string Key, string Expression, bool AfterFailure)> _seen = [];
    private readonly HashSet<string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<Action<ILogger>> _waiting = new();
    private ILoggerFactory? _hostFactory;
    private bool _isWriting;
    private bool _toldMissing;
    private int _missing;
    private int _calls;
    private TimeSpan _callTime;

    public void UseHost(ILoggerFactory factory)
    {
        lock (_gate)
            _hostFactory = factory;
        Write();
    }

    public void CountValue(string key)
    {
        lock (_gate)
            _values.Add(key);
    }

    public void CountCall(TimeSpan time)
    {
        lock (_gate)
        {
            _calls++;
            _callTime += time;
        }
    }

    public void AddReplaced(string key, string expression, RawValue raw, string? result, TimeSpan? time) => Add(
        (key.ToUpperInvariant(), expression, false),
        logger =>
        {
            // The source is named by code of others, so it is asked only for an entry that is written.
            if (logger.IsEnabled(LogLevel.Debug))
                LogReplaced(logger, key, expression, ResultText(result), TimeText(time), raw.Source);
        });

    public void AddFallback(string key, string expression, FallbackKind kind, string reason) => Add(
        (key.ToUpperInvariant(), expression, true),
        logger => LogFallback(logger, key, expression, kind == FallbackKind.InCode ? "in code" : "in the text (??)", reason));

    public void AddSummary()
    {
        lock (_gate)
        {
            var (values, calls, milliseconds) = (_values.Count, _calls, Milliseconds(_callTime));
            _waiting.Enqueue(logger => LogSummary(logger, values, calls, milliseconds));
        }

        Write();
    }

    private void Add((string Key, string Expression, bool AfterFailure) entry, Action<ILogger> write)
    {
        lock (_gate)
        {
            if (_seen.Count == Limit)
                _missing += _seen.Contains(entry) ? 0 : 1;
            else if (_seen.Add(entry))
                _waiting.Enqueue(write);
        }

        Write();
    }

    // The logger runs outside of the lock: it can read the configuration, also on another thread.
    private void Write()
    {
        while (TakeNext() is { } next)
        {
            try
            {
                next.Entry(next.Factory.CreateLogger(Category));
            }
            catch (Exception)
            {
                // A broken log must not break a read.
            }
            finally
            {
                lock (_gate)
                    _isWriting = false;
            }
        }
    }

    private (Action<ILogger> Entry, ILoggerFactory Factory)? TakeNext()
    {
        lock (_gate)
        {
            if (_isWriting || (options.LoggerFactory ?? _hostFactory) is not { } factory)
                return null;

            if (!_waiting.TryDequeue(out var entry))
            {
                if (_missing == 0 || _toldMissing)
                    return null;
                var missing = _missing;
                entry = logger => LogMissing(logger, missing, Limit);
                _toldMissing = true;
            }

            _isWriting = true;
            return (entry, factory);
        }
    }

    private static string ResultText(string? result) => result is null ? "" : $" = {result}";

    private static string TimeText(TimeSpan? time) =>
        time is { } value ? string.Create(CultureInfo.InvariantCulture, $" in {Milliseconds(value)} ms") : "";

    private static long Milliseconds(TimeSpan time) => (long)time.TotalMilliseconds;

    [LoggerMessage(1, LogLevel.Debug, "{Key}: replaced {Expression}{Result}{Time}. Source: {Source}")]
    private static partial void LogReplaced(
        ILogger logger,
        string key,
        string expression,
        string result,
        string time,
        string source);

    [LoggerMessage(2, LogLevel.Information, "Expressions were replaced in {Values} values. Functions ran {Calls} times and took {Milliseconds} ms.")]
    private static partial void LogSummary(ILogger logger, int values, int calls, long milliseconds);

    [LoggerMessage(3, LogLevel.Warning, "{Key}: {Expression} uses its fallback {Fallback}, because the function {Reason}. The value stays until the application ends.")]
    private static partial void LogFallback(ILogger logger, string key, string expression, string fallback, string reason);

    [LoggerMessage(4, LogLevel.Warning, "{Missing} entries are missing in this log: only the first {Limit} are written.")]
    private static partial void LogMissing(ILogger logger, int missing, int limit);
}
