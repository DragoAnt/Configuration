namespace DragoAnt.Configuration.Expressions.Evaluation;

internal readonly record struct RawValue(string? Text, object? Provider)
{
    // ToString of a provider is code of others, so only an error may call it.
    public string Source => Provider?.ToString() ?? "";
}

internal interface IRawValues
{
    RawValue ReadBefore(string key);

    RawValue ReadFinal(string key);
}
