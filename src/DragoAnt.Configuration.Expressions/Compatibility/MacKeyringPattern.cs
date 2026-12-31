using System.Text.RegularExpressions;

namespace DragoAnt.Configuration.Expressions
{
    // The generator of the expression runs only for .NET 7 and later.
    internal static partial class MacKeyring
    {
#pragma warning disable MA0009 // Both patterns match a line in only one way, so they need no time limit.
        private static readonly Regex Hexadecimal = new(HexadecimalPattern, HexadecimalOptions);

        private static readonly Regex AccountLine = new(AccountPattern, HexadecimalOptions);
#pragma warning restore MA0009

        private static partial Regex HexadecimalPassword() => Hexadecimal;

        private static partial Regex Account() => AccountLine;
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
