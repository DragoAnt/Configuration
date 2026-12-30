namespace DragoAnt.Configuration.Expressions;

/// <summary>One mistake of an <see cref="ExpressionException"/>, for a program that does not want to read the text.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
/// <example><code>foreach (var mistake in error.Mistakes) Console.Error.WriteLine($"{mistake.Code} {mistake.Key}");</code></example>
public sealed class ExpressionMistake
{
    internal ExpressionMistake(Mistake mistake) =>
        (Code, Key, Source, Message) = (mistake.Code, mistake.Key, mistake.Source, mistake.Message);

    /// <summary>The stable id, such as <c>no-value</c>; it is also the last part of the link in the message.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>var isMissing = error.Mistakes.Any(mistake => mistake.Code == "no-value");</code></example>
    public string Code { get; }

    /// <summary>The configuration key, or null when the mistake is in the code and not in a value.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>foreach (var mistake in error.Mistakes) Console.Error.WriteLine(mistake.Key ?? "in the code");</code></example>
    public string? Key { get; }

    /// <summary>The configuration source with the mistake, such as the name of a file; null when no source has it.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>foreach (var mistake in error.Mistakes) Console.Error.WriteLine(mistake.Source);</code></example>
    public string? Source { get; }

    /// <summary>The line of this mistake in the message of the exception, with its fix and its link.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/errors/#read-an-error"/></remarks>
    /// <example><code>foreach (var mistake in error.Mistakes) Console.Error.WriteLine(mistake.Message);</code></example>
    public string Message { get; }
}
