namespace DragoAnt.Configuration.Expressions;

/// <summary>An expression in a configuration value is wrong or has no value, or the call that adds the expressions has a mistake.</summary>
/// <remarks>
/// The message says what is wrong and how to fix it, and it never has a result or the message of another exception. The check at the start
/// of a host puts all mistakes into one exception, one in each line:
/// <see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/>
/// </remarks>
/// <example><code>try { host.Run(); } catch (ExpressionException error) { Console.Error.WriteLine(error.Message); }</code></example>
public sealed class ExpressionException : InvalidOperationException
{
    internal ExpressionException(params IReadOnlyList<Mistake> mistakes)
        : base(string.Join(Environment.NewLine, mistakes.Select(mistake => mistake.Message)))
    {
        Details = mistakes;
        Mistakes = [.. mistakes.Select(mistake => new ExpressionMistake(mistake))];
        Keys = [.. mistakes.Select(mistake => mistake.Key).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
        Data[Errors.CodeInData] = Code;
    }

    /// <summary>The stable id of the mistake, such as <c>no-value</c>; it is also the last part of the link in the message.</summary>
    /// <remarks>
    /// With several mistakes it is the id of the first one, and <see cref="Mistakes"/> has all. <c>Data["Code"]</c> has the same id:
    /// <see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/>
    /// </remarks>
    /// <example><code>if (error.Code == "no-value") Console.Error.WriteLine(error.Keys[0]);</code></example>
    public string Code => Details[0].Code;

    /// <summary>Every mistake with its id, its key, its source and its line of the message.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>foreach (var mistake in error.Mistakes) Console.Error.WriteLine($"{mistake.Code} {mistake.Key}");</code></example>
    public IReadOnlyList<ExpressionMistake> Mistakes { get; }

    /// <summary>The configuration keys with an error, each one once; empty when the mistake is in the code and not in a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>foreach (var key in error.Keys) Console.Error.WriteLine(key);</code></example>
    public IReadOnlyList<string> Keys { get; }

    internal IReadOnlyList<Mistake> Details { get; }

    // Set when the context of a function made the error: it does not know the key, so the evaluator adds it.
    internal ErrorDetail? Detail { get; init; }

    // Set when a key needs itself or another thread that does not end: a function passes it on, and no fallback replaces it.
    internal bool IsMistake { get; init; }
}
