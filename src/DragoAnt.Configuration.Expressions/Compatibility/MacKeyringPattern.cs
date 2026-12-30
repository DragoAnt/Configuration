using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions
{
    // The generator of the expression runs only for .NET 7 and later.
    internal static partial class MacKeyring
    {
        private static readonly Regex Hexadecimal = new(HexadecimalPattern, HexadecimalOptions);

        private static partial Regex HexadecimalPassword() => Hexadecimal;
    }
}

namespace System.Text.RegularExpressions
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class GeneratedRegexAttribute(string pattern, RegexOptions options) : Attribute
    {
        public string Pattern { get; } = pattern;

        public RegexOptions Options { get; } = options;
    }
}
