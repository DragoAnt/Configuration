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
    private const string AccountPattern = """^[ \t]*"acct"<blob>=(?:0x(?<hexadecimal>(?:[0-9A-Fa-f]{2})+)|"(?<text>.*)"$)""";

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
        return hexadecimal.Success ? DecodeHexadecimal(context, hexadecimal.Groups[1].Value) : output;
    }

    public static string ReadUser(ExpressionContext context, string command, string service)
    {
        // Neither -w nor -g: they read the password.
        var result = CommandRunner.RunWithExitCode(context, command, ["find-generic-password", "-s", service]);
        if (result.ExitCode == NotFound)
            throw KeyringExtension.NoEntry(StoreFix(exists: false));

        RequireSuccess(context, result);
        var account = Account().Match(result.Output);
        var login = account.Groups["hexadecimal"] is { Success: true } hexadecimal
            ? DecodeHexadecimal(context, hexadecimal.Value)
            : account.Groups["text"].Value;
        return login.Length > 0 ? login : throw Errors.NoLogin(StoreFix(exists: true));
    }

    // A new entry does not replace one without a login.
    private static string StoreFix(bool exists) =>
        $"run {(exists ? "security delete-generic-password -s NAME, then " : "")}"
        + $"security add-generic-password -s NAME -a LOGIN -w in a terminal; {KeyringExtension.StoreHint}";

    private static string DecodeHexadecimal(ExpressionContext context, string hexadecimal)
    {
        var bytes = Convert.FromHexString(hexadecimal);
        return Utf8.IsValid(bytes) ? Encoding.UTF8.GetString(bytes) : throw context.Fail(
            "the entry is not text in UTF-8.",
            "store the entry again as text, for example with security add-generic-password.");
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

#pragma warning disable MA0009 // Both patterns match a line in only one way, so they need no time limit.
    [GeneratedRegex(HexadecimalPattern, HexadecimalOptions)]
    private static partial Regex HexadecimalPassword();

    [GeneratedRegex(AccountPattern, HexadecimalOptions)]
    private static partial Regex Account();
#pragma warning restore MA0009
}
