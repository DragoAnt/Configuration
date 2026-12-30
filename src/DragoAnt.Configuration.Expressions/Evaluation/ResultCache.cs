using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed class ResultCache(TimeProvider? time = null)
{
    private static readonly TimeSpan ExtraWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMilliseconds(int.MaxValue);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<object, Moment> _timeouts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Returns the kept result or runs the call, which gets the failure that stops the function after a timeout of its extension.</summary>
    public Result Get(
        FunctionEntry function,
        IReadOnlyList<string> arguments,
        TimeSpan limit,
        Func<Failure?, Result> run,
        out TimeSpan? time)
    {
        time = null;
        var entry = _entries.GetOrAdd(KeyOf(function.Name, arguments), _ => new());
        if (Find(entry) is { } kept)
            return kept;

        // Two functions that read each other on two threads would wait for ever without the limit.
        if (Monitor.IsEntered(entry) || !Monitor.TryEnter(entry, WaitFor(limit, function.Fallback is not null)))
            return new(null, new("reads itself", place => Errors.ReadsItself(place, limit)));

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
    internal static TimeSpan WaitFor(TimeSpan limit, bool hasFallback)
    {
        var wait = (hasFallback ? limit * 2 : limit) + ExtraWait;
        return wait < LongestWait ? wait : LongestWait;
    }

    private Result? Find(Entry entry) =>
        entry.Kept is { } kept && !(kept.Result.IsError && IsOver(kept.At)) ? kept.Result : null;

    private Result Run(Entry entry, object extensionKey, TimeSpan limit, Func<Failure?, Result> run, out TimeSpan? time)
    {
        var skipped = FindTimeout(extensionKey);
        var start = _time.GetTimestamp();
        var result = run(skipped);
        time = _time.GetElapsedTime(start);

        var now = new Moment(_time.GetTimestamp(), limit);
        if (result.BlocksExtension)
            _timeouts[extensionKey] = now;

        // An error of a skipped call is not kept: it must end together with the block of the extension.
        if (skipped is null || !result.IsError)
            entry.Kept = new(result, now);
        return result;
    }

    private Failure? FindTimeout(object extensionKey) =>
        _timeouts.TryGetValue(extensionKey, out var timeout) && !IsOver(timeout)
            ? new("was skipped after a timeout of its extension", place => Errors.SkippedAfterTimeout(place, timeout.Limit))
            : null;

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
