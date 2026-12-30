using System.Collections.Concurrent;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed class ResultCache(TimeProvider? time = null, TimeSpan? extraWait = null)
{
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(int.MaxValue);

    private readonly TimeSpan _extraWait = extraWait ?? TimeSpan.FromSeconds(5);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<object, Period> _timeouts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Returns the kept result or runs the call, which gets the failure that stops the function after a timeout of its extension.</summary>
    public Result Get(
        FunctionEntry function,
        IReadOnlyList<string> arguments,
        TimeSpan limit,
        Func<Failure?, Result> run,
        out TimeSpan? time)
    {
        time = null;
        var entry = _entries.GetOrAdd(CallId.Of(function, arguments), _ => new());
        if (Find(entry) is { } kept)
            return kept;

        // Two functions that read each other on two threads would wait for ever without the limit.
        if (Monitor.IsEntered(entry) || !Monitor.TryEnter(entry, WaitFor(limit, function.Fallback is not null)))
            return new(null, new("reads itself", place => Errors.ReadsItself(place, limit)) { IsMistake = true });

        try
        {
            return Find(entry) ?? Run(entry, function.ExtensionKey, limit, run, out time);
        }
        finally
        {
            Monitor.Exit(entry);
        }
    }

    // The call itself can end at the limit, so a thread that waits for it gives up later.
    private TimeSpan WaitFor(TimeSpan limit, bool hasFallback)
    {
        if (limit == Timeout.InfiniteTimeSpan)
            return limit;

        var wait = (hasFallback ? limit + limit : limit) + _extraWait;
        return wait < LongestWait ? wait : LongestWait;
    }

    private Result? Find(Entry entry) =>
        entry.Kept is { } kept && !(kept.Period is { } period && IsOver(period)) ? kept.Result : null;

    private Result Run(Entry entry, object extensionKey, TimeSpan limit, Func<Failure?, Result> run, out TimeSpan? time)
    {
        Period? block = _timeouts.TryGetValue(extensionKey, out var timeout) && !IsOver(timeout) ? timeout : null;
        var start = _time.GetTimestamp();
        var result = run(block is null
            ? null
            : new("was skipped after a timeout of its extension", place => Errors.SkippedAfterTimeout(place, timeout.Limit)));
        time = _time.GetElapsedTime(start);

        // Without a limit a failure would stay for ever.
        var period = new Period(_time.GetTimestamp(), limit == Timeout.InfiniteTimeSpan ? ExpressionOptions.DefaultTimeout : limit);
        if (result.BlocksExtension)
            _timeouts[extensionKey] = period;

        var isFinal = result.Value is not null || result.Failure is null;
        if (result.Failure is not { IsMistake: true })
            entry.Kept = new(result, isFinal ? null : block ?? period);
        return result;
    }

    private bool IsOver(Period period) => _time.GetElapsedTime(period.Start) >= period.Limit;

    private readonly record struct Period(long Start, TimeSpan Limit);

    private sealed record KeptResult(Result Result, Period? Period);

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
