using System.Globalization;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal enum FallbackKind
{
    InCode,
    InText,
}

/// <summary>An expression of a key; the full text can have a secret, so it only tells two expressions with the same masked text apart.</summary>
internal readonly record struct LoggedExpression(string Key, string MaskedText, string FullText);

/// <summary>Logs each expression once; entries wait in memory until there is a log.</summary>
internal sealed partial class ResolutionLog(ExpressionOptions options)
{
    private const string Category = "DragoAnt.Configuration.Expressions";

    private readonly object _gate = new();
    private readonly SeenEntries _replaced = new("replaced expressions", 10_000);
    private readonly SeenEntries _fallbacks = new("fallback warnings", 1_000);
    private readonly HashSet<string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _laterSources = new(StringComparer.Ordinal);
    private readonly HashSet<string> _foreignKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failures = new(StringComparer.Ordinal);
    private readonly Queue<Action<ILogger>> _waiting = new();
    private ILoggerFactory? _hostFactory;
    private bool _isWriting;
    private bool _isUncheckedTold;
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

    public void AddReplaced(LoggedExpression expression, RawValue raw, string? result, TimeSpan? time) => Add(
        _replaced,
        expression,
        logger =>
        {
            // The source is named by code of others, so it is asked only for an entry that is written.
            if (logger.IsEnabled(LogLevel.Debug))
                LogReplaced(logger, expression.Key, expression.MaskedText, ResultText(result), TimeText(time), raw.Source);
        });

    public void AddFallback(LoggedExpression expression, FallbackKind kind, string reason) => Add(
        _fallbacks,
        expression,
        logger => LogFallback(
            logger,
            expression.Key,
            expression.MaskedText,
            kind == FallbackKind.InCode ? "in code" : "in the text (??)",
            reason));

    public void AddLaterSources(string sources)
    {
        lock (_gate)
        {
            if (_laterSources.Add(sources))
                _waiting.Enqueue(logger => LogLaterSources(logger, sources));
        }
    }

    public void AddUncheckedVariables(string key)
    {
        lock (_gate)
        {
            if (!_isUncheckedTold)
                _waiting.Enqueue(logger => LogUncheckedVariables(logger, key));
            _isUncheckedTold = true;
        }
    }

    public void AddForeignKey(string key)
    {
        lock (_gate)
        {
            if (_foreignKeys.Add(key))
                _waiting.Enqueue(logger => LogForeignKey(logger, key));
        }
    }

    /// <summary>Adds one entry with all mistakes that stop the start; the same error comes again when the host is asked again.</summary>
    public void AddFailure(ExpressionException error)
    {
        lock (_gate)
        {
            if (_failures.Add(error.Message))
                _waiting.Enqueue(logger => LogFailure(logger, error));
        }
    }

    public void AddSummary()
    {
        lock (_gate)
        {
            var (values, calls, milliseconds) = (_values.Count, _calls, Milliseconds(_callTime));
            _waiting.Enqueue(logger => LogSummary(logger, values, calls, milliseconds));
        }

        Write();
    }

    private void Add(SeenEntries seen, LoggedExpression expression, Action<ILogger> write)
    {
        lock (_gate)
        {
            if (seen.Next(expression, write) is { } next)
                _waiting.Enqueue(next);
        }
    }

    // The logger runs outside of the lock: it can read the configuration, also on another thread.
    public void Write()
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
            if (_isWriting
                || (options.LoggerFactory ?? _hostFactory) is not { } factory
                || !_waiting.TryDequeue(out var entry))
            {
                return null;
            }

            _isWriting = true;
            return (entry, factory);
        }
    }

    private static string ResultText(string? result) => result is null ? "" : $" = {result}";

    private static string TimeText(TimeSpan? time) =>
        time is { } value ? $" in {Milliseconds(value).ToString(CultureInfo.InvariantCulture)} ms" : "";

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

    [LoggerMessage(4, LogLevel.Warning, "This log has too many {Kind}: further entries are not written.")]
    private static partial void LogLimit(ILogger logger, string kind);

    [LoggerMessage(5, LogLevel.Error, "These sources were added after the expressions: {Sources}. Move the call to the end, or call it again there.")]
    private static partial void LogLaterSources(ILogger logger, string sources);

    [LoggerMessage(7, LogLevel.Information, "{Key}: an expression computes the name of a variable, so unused variables are not looked for. Declare the variables with o.AddVar to keep them known.")]
    private static partial void LogUncheckedVariables(ILogger logger, string key);

    [LoggerMessage(8, LogLevel.Information, "{Key}: this environment variable was not replaced, because nothing in the application names it. To replace it, give it a section (Db__Main) or a prefix, put the key into appsettings.json too, or read it with config().")]
    private static partial void LogForeignKey(ILogger logger, string key);

    // The number of mistakes is open, and most loggers keep only simple values, so each value has its own numbered name.
    private static void LogFailure(ILogger logger, ExpressionException error)
    {
        List<KeyValuePair<string, object?>> values = [new("Count", error.Details.Count)];
        for (var index = 0; index < error.Details.Count; index++)
        {
            var (mistake, number) = (error.Details[index], index + 1);
            values.Add(new($"Code{number}", mistake.Code));
            values.Add(new($"Key{number}", mistake.Key));
            values.Add(new($"Source{number}", mistake.Source));
            values.Add(new($"Docs{number}", Errors.LinkTo(mistake.Code)));
        }

        logger.Log(LogLevel.Critical, new EventId(6, nameof(LogFailure)), values, null, (_, _) => error.Message);
    }

    private sealed class SeenEntries(string kind, int limit)
    {
        private readonly HashSet<(string Key, string FullText)> _seen = [];
        private bool _isLimitTold;

        /// <summary>Returns the entry when it is new, and once the entry about the limit.</summary>
        public Action<ILogger>? Next(LoggedExpression expression, Action<ILogger> entry)
        {
            var id = (expression.Key.ToUpperInvariant(), expression.FullText);
            if (_isLimitTold || _seen.Contains(id))
                return null;
            if (_seen.Count < limit)
            {
                _seen.Add(id);
                return entry;
            }

            _isLimitTold = true;
            return logger => LogLimit(logger, kind);
        }
    }
}
