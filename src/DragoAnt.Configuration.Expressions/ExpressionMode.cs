namespace DragoAnt.Configuration.Expressions;

/// <summary>What happens to an expression in a configuration value.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/environments/#modes"/></remarks>
/// <example><code>var mode = isLocal ? ExpressionMode.Expand : ExpressionMode.Verify;</code></example>
public enum ExpressionMode
{
    /// <summary>An expression is an error, and no function runs.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/#modes"/></remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Verify, o => o.AddContoso());</code></example>
    Verify,

    /// <summary>An expression is replaced when its value is read.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/environments/#modes"/></remarks>
    /// <example><code>builder.AddExpressions(ExpressionMode.Expand, o => o.AddContoso());</code></example>
    Expand,
}
