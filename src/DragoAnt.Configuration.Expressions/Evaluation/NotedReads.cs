using System.Collections.Concurrent;

namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>What the expressions have read, each with the keys whose reads started it.</summary>
internal sealed class NotedReads<T>(IEqualityComparer<T> comparer)
    where T : notnull
{
    private readonly ConcurrentDictionary<T, ConcurrentDictionary<string, bool>> _readers = new(comparer);

    public void Add(T read, string reader) =>
        _readers.GetOrAdd(read, _ => new(StringComparer.OrdinalIgnoreCase)).TryAdd(reader, true);

    /// <summary>The reads that one of these readers started; without a condition all of them.</summary>
    public IReadOnlyCollection<T> By(Func<string, bool>? isReader) =>
    [
        .. _readers.Where(read => isReader is null || read.Value.Keys.Any(isReader)).Select(read => read.Key),
    ];
}
