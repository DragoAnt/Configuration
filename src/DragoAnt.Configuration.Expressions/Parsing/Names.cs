using System.Text;

namespace DragoAnt.Configuration.Expressions.Parsing;

internal static class Names
{
    public const string Directive = "prefix";
    public const string Config = "config";
    public const string Var = "var";
    public const string Preset = "preset";

    /// <summary>The rule for the name of a function, a schema and a format.</summary>
    public const string Rule = "A name has only the letters a-z, digits and single '-' between them.";

    private const string VarsSection = "Vars";

    private static readonly string[] Reserved = [Directive, Config, Var, "arg", Preset];

    public static bool ReadsKey(string name) => name is Config or Var;

    /// <summary>The key that config or var reads: var is the short form of config for the section Vars.</summary>
    public static string KeyOf(string name, string argument) => name == Var ? $"{VarsSection}:{argument}" : argument;

    /// <summary>Also true for a character that breaks the rule, so that an error can point to the whole name.</summary>
    public static bool IsWordCharacter(char value) => char.IsAsciiLetterOrDigit(value) || value is '-' or '_';

    public static bool IsValid(string name)
    {
        var needsLetter = true;
        foreach (var character in name)
        {
            var isHyphen = character == '-';
            if (isHyphen ? needsLetter : character is not (>= 'a' and <= 'z' or >= '0' and <= '9'))
                return false;
            needsLetter = isHyphen;
        }

        return !needsLetter;
    }

    /// <summary>A correct name for a wrong one, or null when it has nothing to use.</summary>
    public static string? Correct(string name)
    {
        var correct = new StringBuilder(name.Length);
        var wasLower = false;
        foreach (var character in name)
        {
            var isUpper = character is >= 'A' and <= 'Z';
            var isUsable = char.IsAsciiLetterOrDigit(character);
            if ((!isUsable || (isUpper && wasLower)) && correct.Length > 0 && correct[^1] != '-')
                correct.Append('-');
            if (isUsable)
                correct.Append(char.ToLowerInvariant(character));
            wasLower = isUsable && !isUpper;
        }

        var text = correct.ToString().TrimEnd('-');
        return text.Length == 0 || IsReserved(text) ? null : text;
    }

    public static bool IsReserved(string name) => Reserved.Contains(name, StringComparer.Ordinal);
}
