namespace DragoAnt.Configuration.Expressions.Parsing;

internal static class Names
{
    public const string Directive = "prefix";
    public const string Config = "config";
    public const string Var = "var";
    public const string Preset = "preset";

    private const string VarsSection = "Vars";

    private static readonly string[] Reserved = [Directive, Config, Var, "arg", Preset];

    public static bool ReadsKey(string name) => name is Config or Var;

    /// <summary>The key that config or var reads: var is the short form of config for the section Vars.</summary>
    public static string KeyOf(string name, string argument) => name == Var ? $"{VarsSection}:{argument}" : argument;

    public static bool IsWordCharacter(char value) => char.IsAsciiLetterOrDigit(value) || value is '-' or '_';

    public static bool IsWord(string text) => text.Length > 0 && text.All(IsWordCharacter);

    public static bool IsReserved(string name) => Reserved.Contains(name, StringComparer.Ordinal);
}
