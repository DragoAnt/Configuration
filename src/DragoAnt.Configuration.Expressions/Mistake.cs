namespace DragoAnt.Configuration.Expressions;

/// <summary>One mistake with its line of the message; the code is also the anchor of its section in the documentation.</summary>
internal sealed record Mistake(string Code, string? Key, string? Source, string Message)
{
    /// <summary>The same mistake for the key that was read, when the code that found it knew no key.</summary>
    public Mistake For(string key) => Key is null ? this with { Key = key, Message = $"{key}: {Message}" } : this;
}
