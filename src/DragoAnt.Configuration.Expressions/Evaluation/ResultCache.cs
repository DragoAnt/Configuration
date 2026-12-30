using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed record Result(string? Value, Func<ErrorPlace, ExpressionException>? Error = null, bool IsTimeout = false);

internal sealed class ResultCache(TimeProvider? time = null)
{
    private static readonly TimeSpan ExtraWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(int.MaxValue);

    private readonly TimeProvider _time =time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<object, Moment> _timeouts = new(ReferenceEqualityComparer.Instance);

    public Result Get(FunctionEntry function, IReadOnlyList<string> arguments, TimeSpan limit, Func<Result> run)
    {
        var entry = _entries.GetOrAdd(KeyOf(function.Name, arguments), _ => new());
        if (Find(entry) is { } kept)
            return kept;

        // Two functions that read each other on two threads would wait for ever without the limit.
        if (Monitor.IsEntered(entry) || !Monitor.TryEnter(entry, WaitFor(limit)))
            return new(null, Errors.ReadsItself);

        try
        {
            return Find(entry) ?? Run(entry, function.ExtensionKey, limit, run);
        }
        finally
        {
            Monitor.Exit(entry);
        }
    }

    // The call itself can end at the limit, so a thread that waits for it gives up later.
    private static TimeSpan WaitFor(TimeSpan limit) => limit < LongestWait - ExtraWait ? limit + ExtraWait : LongestWait;

    private Result? Find(Entry entry) =>
        entry.Kept is { } kept && (kept.Result.Error is null || !IsOver(kept.At)) ? kept.Result : null;

    private Result Run(Entry entry, object extensionKey, TimeSpan limit, Func<Result> run)
    {
        // This answer is not kept: it must end together with the block of the extension.
        if (_timeouts.TryGetValue(extensionKey, out var timeout) && !IsOver(timeout))
            return new(null, place => Errors.SkippedAfterTimeout(place, timeout.Limit));

        var result = run();
        var now = new Moment(_time.GetTimestamp(), limit);
        if (result.IsTimeout)
            _timeouts[extensionKey] = now;
        entry.Kept = new(result, now);
        return result;
    }

    private bool IsOver(Moment moment) => _time.GetElapsedTime(moment.Timestamp) >= moment.Limit;

    private static string KeyOf(string name, IReadOnlyList<string> arguments)
    {
        var key = new StringBuilder(name);
        foreach (var argument in arguments)
            key.Append(CultureInfo.InvariantCulture, $"|{argument.Length}|{argument}");
        return key.ToString();
    }

    private readonly record struct Moment(long Timestamp, TimeSpan Limit);

    private sealed record KeptResult(Result Result, Moment At);

    private sealed class Entry
    {
        private volatile KeptResult? _kept;

        public KeptResult? Kept
        {
            get => _kept;
            set => _kept = value;
        }
    }
}
