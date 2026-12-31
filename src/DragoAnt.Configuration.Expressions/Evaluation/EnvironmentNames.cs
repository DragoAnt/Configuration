namespace DragoAnt.Configuration.Expressions.Evaluation;

/// <summary>The names that decide if the environment is local: all that count must be local.</summary>
internal sealed record EnvironmentNames
{
    /// <summary>What the host itself has said; it always counts.</summary>
    public IReadOnlyList<string> OfHost { get; init; } = [];

    /// <summary>What a call without the host has found; <see cref="ExpressionOptions.EnvironmentName"/> replaces it.</summary>
    public IReadOnlyList<string> Found { get; init; } = [];

    /// <summary>Says if a host cannot have another environment than the found one.</summary>
    public bool IsCertain { get; init; } = true;
}
