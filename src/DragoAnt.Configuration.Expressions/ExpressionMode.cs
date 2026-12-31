namespace DragoAnt.Configuration.Expressions;

/// <summary>What happens to an expression in a configuration value.</summary>
/// <remarks>
/// The environment chooses the mode; pass one only when your program decides by itself:
/// <see href="https://dragoant.github.io/Configuration/environments/#modes"/>
/// </remarks>
/// <example><code>var mode = isLocal ? ExpressionMode.Expand : ExpressionMode.Reject;</code></example>
public enum ExpressionMode
{
    /// <summary>An expression is an error when its value is read, and no function runs.</summary>
    /// <remarks>
    /// Only the value that counts is checked: a plain value in a later source replaces the expression. An escape becomes its text as in the other mode:
    /// <see href="https://dragoant.github.io/Configuration/environments/#modes"/>
    /// </remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Reject, o => o.AddContoso()); // must be last</code></example>
    Reject,

    /// <summary>An expression is replaced when its value is read, and its functions run then.</summary>
    /// <remarks>
    /// Everybody who can write a configuration source can run your functions:
    /// <see href="https://dragoant.github.io/Configuration/environments/#modes"/>
    /// </remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddContoso()); // must be last</code></example>
    Expand,
}
