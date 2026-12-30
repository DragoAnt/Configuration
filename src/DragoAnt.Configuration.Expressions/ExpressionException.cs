namespace DragoAnt.Configuration.Expressions;

/// <summary>An expression in a configuration value is wrong or has no value, or two functions have the same name.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/errors/"/></remarks>
/// <example><code>try { host.Run(); } catch (ExpressionException error) { Console.Error.WriteLine(error.Message); }</code></example>
public sealed class ExpressionException : InvalidOperationException
{
    internal ExpressionException(string message, params IReadOnlyList<string> keys)
        : base(message) => Keys = keys;

    /// <summary>The configuration keys with an error; empty when the registration is wrong.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/"/></remarks>
    /// <example><code>foreach (var key in error.Keys) Console.Error.WriteLine(key);</code></example>
    public IReadOnlyList<string> Keys { get; }

    // Set when the context of a function made the error: it does not know the key, so the evaluator adds it.
    internal ErrorDetail? Detail { get; init; }

    // Set when a key needs itself or another thread that does not end: a function passes it on, and no fallback replaces it.
    internal bool IsMistake { get; init; }
}
