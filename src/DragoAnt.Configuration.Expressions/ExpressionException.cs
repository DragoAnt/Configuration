namespace DragoAnt.Configuration.Expressions;

/// <summary>An expression in a configuration value is wrong or has no value, or two functions have the same name.</summary>
public sealed class ExpressionException : InvalidOperationException
{
    internal ExpressionException(string message, params IReadOnlyList<string> keys)
        : base(message) => Keys = keys;

    /// <summary>The configuration keys with an error; empty when the registration is wrong.</summary>
    public IReadOnlyList<string> Keys { get; }
}
