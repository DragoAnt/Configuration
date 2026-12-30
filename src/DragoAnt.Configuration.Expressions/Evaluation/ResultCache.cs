using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Evaluation;

internal sealed record Result(string? Value, Func<ErrorPlace, ExpressionException>? Error = null);

internal sealed class ResultCache
{
    [ThreadStatic]
    private static List<Lazy<Result>>? _running;

    private readonly ConcurrentDictionary<string, Lazy<Result>> _results = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<object, TimeSpan> _timeouts = new(ReferenceEqualityComparer.Instance);

    public Result Get(string name, IReadOnlyList<string> arguments, Func<Result> run)
    {
        var result = _results.GetOrAdd(
            KeyOf(name, arguments),
            _ => new(run, LazyThreadSafetyMode.ExecutionAndPublication));

        var running = _running ??= [];
        if (running.Contains(result))
            return new(null, Errors.ReadsItself);

        running.Add(result);
        try
        {
            return result.Value;
        }
        finally
        {
            running.RemoveAt(running.Count - 1);
        }
    }

    public void AddTimeout(object extensionKey, TimeSpan limit) => _timeouts.TryAdd(extensionKey, limit);

    public bool TryGetTimeout(object extensionKey, out TimeSpan limit) => _timeouts.TryGetValue(extensionKey, out limit);

    private static string KeyOf(string name, IReadOnlyList<string> arguments)
    {
        var key = new StringBuilder(name);
        foreach (var argument in arguments)
            key.Append(CultureInfo.InvariantCulture, $"|{argument.Length}|{argument}");
        return key.ToString();
    }
}
