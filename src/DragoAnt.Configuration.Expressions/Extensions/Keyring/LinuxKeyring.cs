namespace DragoAnt.Configuration.Expressions;

internal static class LinuxKeyring
{
    public const string Command = "secret-tool";

    private const string ServiceAttribute = "attribute.service = ";
    private const string UserAttribute = "attribute.username = ";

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

    public static string ReadUser(ExpressionContext context, string command, string service)
    {
        // Without --all the tool gives only the first entry. The output has the passwords, so nothing else may get it.
        var search = Run(context, command, ["search", "--all", "--", "service", service]);
        if (search.ExitCode != 0)
            throw Failed(context, search, user: null);

        // In the error stream no line can be a part of a password.
        var inError = ValuesOf(ServiceAttribute, search.Error);
        var (text, services) = inError.Count > 0 ? (search.Error, inError) : (search.Output, ValuesOf(ServiceAttribute, search.Output));
        var logins = ValuesOf(UserAttribute, text).FindAll(login => login.Length > 0);
        if (logins.Count == 0)
            throw Errors.NoLogin(service, services.Count > 0, StoreFix(service, services.Count > 0));

        return logins.Count == services.Count && logins.TrueForAll(login => login == logins[0])
            ? logins[0]
            : throw Errors.SeveralLogins(service);
    }

    private static List<string> ValuesOf(string attribute, string text) =>
    [
        .. text.Split('\n')
            .Where(line => line.StartsWith(attribute, StringComparison.Ordinal))
            .Select(line => line[attribute.Length..]),
    ];

    // A new entry does not replace one without a login.
    private static string StoreFix(string service, bool exists) =>
        $"run {(exists ? $"secret-tool clear service '{service}', then " : "")}"
        + $"secret-tool store --label='{service}' service '{service}' username <login> in a terminal; it asks for the password.";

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
