using System.Collections.Concurrent;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>The calls with a failure that a text after ?? replaced; only expressions with ?? look here.</summary>
internal sealed class ReplacedFailures
{
    private readonly ConcurrentDictionary<string, Result> _failures = new(StringComparer.Ordinal);

    public Result? Find(FunctionEntry function, IReadOnlyList<string> arguments) =>
        _failures.GetValueOrDefault(CallId.Of(function, arguments));

    public void Add(FunctionEntry function, IReadOnlyList<string> arguments, Result failure) =>
        _failures.TryAdd(CallId.Of(function, arguments), failure);
}
