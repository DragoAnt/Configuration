namespace DragoAnt.Configuration.Expressions;

internal static class LinuxKeyring
{
    public const string Command = "secret-tool";

    public static string? Read(ExpressionContext context, string command, string service, string? user)
    {
        string[] account = user is null ? [] : ["username", user];
        // Without "--" a user like -h is an option, and the help text would be the value.
        string[] attributes = ["--", "service", service, .. account];
        var result = Run(context, command, ["lookup", .. attributes]);
        if (result.ExitCode == 0)
            return result.Output;
        if (result.ExitCode != 1 || result.Error.Length > 0)
            throw Failed(context, result, user);

        // A locked keyring gives the same answer as a missing entry, but a search still finds the entry.
        var search = Run(context, command, ["search", .. attributes]);
        if (search.ExitCode != 0)
            throw Failed(context, search, user);
        return search.Output.Length == 0 ? null : throw context.Fail(
            "the keyring is locked.",
            "unlock it, for example with Passwords and Keys (seahorse) or a new login to the desktop.");
    }

    private static CommandResult Run(ExpressionContext context, string command, string[] arguments)
    {
        try
        {
            return CommandRunner.RunWithExitCode(context, command, arguments);
        }
        catch (ExpressionException error) when (Errors.IsCommandNotFound(error))
        {
            throw context.Fail(
                $"the command '{Command}' is not found.",
                $"install the package libsecret-tools (Debian, Ubuntu) or libsecret (Fedora, Alpine), see {KeyringExtension.Page}.");
        }
    }

    private static Exception Failed(ExpressionContext context, CommandResult result, string? user)
    {
        var attributes = user is null ? "service <name>" : "service <service> username <user>";
        return context.Fail(
            $"the keyring did not give the entry (exit code {result.ExitCode}).",
            $"unlock the keyring, then run secret-tool lookup {attributes} in a terminal: "
            + "it prints the reason, or the value when it works.");
    }
}
