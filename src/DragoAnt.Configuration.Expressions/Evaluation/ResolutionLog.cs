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

    private readonly object _gate = new();
    private readonly SeenEntries _replaced = new("entries", 10_000);
    private readonly SeenEntries _fallbacks = new("fallback warnings", 1_000);
    private readonly HashSet<string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<Action<ILogger>> _waiting = new();
    private ILoggerFactory? _hostFactory;
    private bool _isWriting;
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
        _replaced,
        key,
        expression,
        logger =>
        {
            // The source is named by code of others, so it is asked only for an entry that is written.
            if (logger.IsEnabled(LogLevel.Debug))
                LogReplaced(logger, key, expression, ResultText(result), TimeText(time), raw.Source);
        });

    public void AddFallback(string key, string expression, FallbackKind kind, string reason) => Add(
        _fallbacks,
        key,
        expression,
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

    private void Add(SeenEntries seen, string key, string expression, Action<ILogger> write)
    {
        lock (_gate)
        {
            if (seen.TryAdd(key, expression))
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
                entry = _replaced.TakeMissing() ?? _fallbacks.TakeMissing();
            if (entry is null)
                return null;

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

    [LoggerMessage(4, LogLevel.Warning, "{Missing} {Kind} are missing in this log: only the first {Limit} are written.")]
    private static partial void LogMissing(ILogger logger, int missing, string kind, int limit);

    private sealed class SeenEntries(string kind, int limit)
    {
        private readonly HashSet<(string Key, string Expression)> _seen = [];
        private int _missing;
        private bool _isTold;

        public bool TryAdd(string key, string expression)
        {
            var entry = (key.ToUpperInvariant(), expression);
            if (_seen.Count < limit)
                return _seen.Add(entry);

            if (!_seen.Contains(entry))
                _missing++;
            return false;
        }

        public Action<ILogger>? TakeMissing()
        {
            if (_missing == 0 || _isTold)
                return null;

            _isTold = true;
            var missing = _missing;
            return logger => LogMissing(logger, missing, kind, limit);
        }
    }
}
