namespace DragoAnt.Configuration.Expressions.Evaluation;

internal readonly record struct RawValue(string? Text, object? Provider, string? Preset = null)
{
    // ToString of a provider is code of others, so only an error may call it.
    public string Source => Preset is null ? $"{Provider}" : $"{Provider}, preset '{Preset}'";
}

internal interface IRawValues
{
    string? Preset { get; }

    /// <summary>True when the reader needs every key, also one that only a kept result has read.</summary>
    bool RemembersReads { get; }

    RawValue ReadFinal(string key);
}
