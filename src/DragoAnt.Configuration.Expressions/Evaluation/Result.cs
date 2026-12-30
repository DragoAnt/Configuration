namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>Why a function or a fallback did not end; the reason is for the log and has no message of an exception, except the problem of Fail.</summary>
internal sealed record Failure(string Reason, Func<ErrorPlace, ExpressionException> Error)
{
    public bool IsTimeout { get; init; }

    /// <summary>A mistake in the program or in the settings: no fallback replaces it and it is not kept.</summary>
    public bool IsMistake { get; init; }
}

/// <summary>The end of one call: a value, no value, or an error.</summary>
internal sealed record Result(string? Value, Failure? Failure = null)
{
    public bool IsFallback { get; init; }

    /// <summary>The settings of the package that the call has read.</summary>
    public IReadOnlyCollection<string> Settings { get; init; } = [];

    public bool AllowsTextAfterFailure { get; init; }

    public bool BlocksExtension { get; init; }

    public bool IsError => Value is null && Failure is not null && !AllowsTextAfterFailure;

    public bool IsReplacedByText => Value is null && Failure is not null && AllowsTextAfterFailure;
}
