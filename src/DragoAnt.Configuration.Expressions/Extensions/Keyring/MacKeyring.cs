using System.Text;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace DragoAnt.Configuration.Expressions;

internal static partial class MacKeyring
{
    public const string Command = "/usr/bin/security";

    private const int NotFound = 44;
    private const string HexadecimalPattern = "^password: 0x((?:[0-9A-Fa-f]{2})+)";
    private const RegexOptions HexadecimalOptions = RegexOptions.Multiline | RegexOptions.CultureInvariant;

    public static string? Read(ExpressionContext context, string command, string service, string? user)
    {
        string[] account = user is null ? [] : ["-a", user];
        string[] entry = ["find-generic-password", "-s", service, .. account];
        var result = CommandRunner.RunWithExitCode(context, command, [.. entry, "-w"]);
        if (result.ExitCode == NotFound)
            return null;

        RequireSuccess(context, result);
        // The tool adds one line break; one of the password itself comes as hexadecimal text.
        var output = result.Output.EndsWith('\n') ? result.Output[..^1] : result.Output;
        if (!CanBeHexadecimal(output))
            return output;

        var details = CommandRunner.RunWithExitCode(context, command, [.. entry, "-g"]);
        RequireSuccess(context, details);
        var hexadecimal = HexadecimalPassword().Match(details.Error);
        if (!hexadecimal.Success)
            return output;

        var bytes = Convert.FromHexString(hexadecimal.Groups[1].Value);
        return Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : throw context.Fail(
            "the entry is not text in UTF-8.",
            "store the password again as text, for example with security add-generic-password.");
    }

    private static void RequireSuccess(ExpressionContext context, CommandResult result)
    {
        if (result.ExitCode != 0)
        {
            throw context.Fail(
                $"the keychain did not give the entry (exit code {result.ExitCode}).",
                "run security unlock-keychain in a terminal, and allow the access when macOS asks.");
        }
    }

    // With -w, a password with other characters than printable ASCII comes as hexadecimal text, without a sign that it is so; -g has one.
    private static bool CanBeHexadecimal(string output) =>
        output.Length > 0
        && output.Length % 2 == 0
        && output.All(char.IsAsciiHexDigitLower)
        && Convert.FromHexString(output).Any(value => value is < 0x20 or > 0x7E);

    [GeneratedRegex(HexadecimalPattern, HexadecimalOptions)]
    private static partial Regex HexadecimalPassword();
}
