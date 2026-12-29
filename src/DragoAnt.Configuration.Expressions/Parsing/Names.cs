namespace DragoAnt.Configuration.Expressions.Parsing;

internal static class Names
{
    public const string Directive = "prefix";

    private static readonly string[] Reserved = [Directive, "config", "var", "arg", "preset"];

    public static bool IsWordCharacter(char value) => char.IsAsciiLetterOrDigit(value) || value is '-' or '_';

    public static bool IsWord(string text) => text.Length > 0 && text.All(IsWordCharacter);

    public static bool IsReserved(string name) => Reserved.Contains(name, StringComparer.Ordinal);
}
