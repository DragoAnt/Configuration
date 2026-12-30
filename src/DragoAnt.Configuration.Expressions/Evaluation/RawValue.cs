namespace DragoAnt.Configuration.Expressions.Evaluation;

internal readonly record struct RawValue(string? Text, string Source);

internal interface IRawValues
{
    RawValue ReadBefore(string key);

    RawValue ReadFinal(string key);
}
