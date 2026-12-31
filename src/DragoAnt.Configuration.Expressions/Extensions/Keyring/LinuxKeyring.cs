namespace DragoAnt.Configuration.Expressions;

internal static class LinuxKeyring
{
    public const string Command = "secret-tool";

    private const string ServiceAttribute = "attribute.service = ";
    private const string UserAttribute = "attribute.username = ";

    // In a session without a language GLib would write '*' for a letter that is not ASCII, and refuse a name that has one.
    private static readonly (string, string?)[] WithAllLetters = [("CHARSET", "UTF-8")];

    // This locale has only ASCII, so such a call cannot have a name of the user.
    private static readonly (string, string?)[] InEnglish = [("LC_ALL", "C")];

    /// <summary>What GLib and D-Bus say when there is no session, or no Secret Service in it.</summary>
    private static readonly string[] NoServiceTexts =
    [
        "Cannot autolaunch D-Bus",
        "Cannot spawn a message bus",
        "dbus-launch",
        "Could not connect: ",
        "org.freedesktop.secrets was not provided",
    ];

    public static string? Read(ExpressionContext context, string command, string service, string? user)
    {
        string[] account = user is null ? [] : ["username", user];
        // Without "--" a user like -h is an option, and the help text would be the value.
        string[] attributes = ["--", "service", service, .. account];
        var result = Run(context, command, ["lookup", .. attributes]);
        if (result.ExitCode == 0)
            return result.Output;
        if (result.ExitCode != 1 || result.Error.Length > 0)
            throw Failed(context, command, result, user);

        // A locked keyring gives the same answer as a missing entry, but a search still finds the entry.
        var search = Run(context, command, ["search", .. attributes]);
        if (search.ExitCode != 0)
            throw Failed(context, command, search, user);
        return search.Output.Length == 0 ? null : throw context.Fail(
            "the keyring is locked.",
            "unlock it, for example with Passwords and Keys (seahorse) or a new login to the desktop.");
    }

    public static string ReadUser(ExpressionContext context, string command, string service)
    {
        // Without --all the tool gives only the first entry. The output has the passwords, so nothing else may get it.
        var search = Run(context, command, ["search", "--all", "--", "service", service]);
        if (search.ExitCode != 0)
            throw Failed(context, command, search, user: null);

        // In the error stream no line can be a part of a password.
        var inError = ValuesOf(ServiceAttribute, search.Error);
        var (text, services) = inError.Count > 0 ? (search.Error, inError) : (search.Output, ValuesOf(ServiceAttribute, search.Output));
        var logins = ValuesOf(UserAttribute, text).FindAll(login => login.Length > 0);
        if (services.Count == 0 && search.Output.Length == 0)
            throw KeyringExtension.NoEntry(StoreFix(exists: false));
        if (logins.Count == 0)
            throw Errors.NoLogin(StoreFix(exists: true));

        return logins.Count == services.Count && logins.TrueForAll(login => login == logins[0])
            ? logins[0]
            : throw Errors.SeveralLogins();
    }

    private static List<string> ValuesOf(string attribute, string text) =>
    [
        .. text.Split('\n')
            .Where(line => line.StartsWith(attribute, StringComparison.Ordinal))
            .Select(line => line[attribute.Length..]),
    ];

    // A new entry does not replace one without a login.
    private static string StoreFix(bool exists) =>
        $"run {(exists ? "secret-tool clear service NAME, then " : "")}"
        + $"secret-tool store --label=NAME service NAME username LOGIN in a terminal; {KeyringExtension.StoreHint}";

    private static CommandResult Run(ExpressionContext context, string command, string[] arguments, bool inEnglish = false) =>
        context.WithTool(
            Command,
            $"install the package libsecret-tools (Debian, Ubuntu) or libsecret (Fedora, Alpine), see {KeyringExtension.Page}.",
            () => CommandRunner.RunWithExitCode(context, command, arguments, inEnglish ? InEnglish : WithAllLetters));

    // The text can be translated. The locale for English refuses other letters than ASCII, so the question has a fixed name.
    private static bool HasNoService(ExpressionContext context, string command, CommandResult result) =>
        SaysNoService(result) || SaysNoService(Run(context, command, ["lookup", "--", "service", "none"], inEnglish: true));

    private static bool SaysNoService(CommandResult result) =>
        result.ExitCode == 1 && NoServiceTexts.Any(text => result.Error.Contains(text, StringComparison.Ordinal));

    private static Exception Failed(ExpressionContext context, string command, CommandResult result, string? user)
    {
        if (HasNoService(context, command, result))
        {
            return context.Unavailable(
                "no keyring service runs in this session.",
                $"run the application in a desktop session with a keyring, or use another function here, see {KeyringExtension.Page}.");
        }

        var attributes = user is null ? "service NAME" : "service NAME username LOGIN";
        return context.Fail(
            $"the keyring did not give the entry (exit code {result.ExitCode}).",
            $"unlock the keyring, then run secret-tool lookup {attributes} in a terminal: "
            + "it prints the reason, or the value when it works.");
    }
}
