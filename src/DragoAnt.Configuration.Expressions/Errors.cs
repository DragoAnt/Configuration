using System.Globalization;
using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions;

internal sealed record ErrorDetail(string Problem, string Fix, string Code)
{
    public bool IsByAuthor { get; init; }
}

internal readonly record struct ErrorPlace(string Key, string Source, string Expression);

/// <summary>Every error text of the package, in one format: key, problem, source, fix, link.</summary>
internal static partial class Errors
{
    public const string FormatCode = "format-failed";
    public const string CodeInData = "Code";

    private const string CommandNotFoundCode = "command-not-found";
    private const string KeyNotSetCode = "key-not-set";
    private const string PresetsOffCode = "presets-off";

    private const string Page = "https://dragoant.github.io/Configuration/errors/#";

    private const string LiteralFix = "or double the '{' when the text is not an expression.";

    private const string SetVariables = "set DOTNET_ENVIRONMENT, and ASPNETCORE_ENVIRONMENT when it is set, to a local environment";

    public static ExpressionException UnusedVariable(string key, string source, string? near, IReadOnlyList<string> known) => InValue(
        key,
        source,
        $"no expression uses this variable.{DidYouMean(near)} Known: {ListOf(known)}.",
        "correct the name or remove the line. Declare every variable that code reads with o.AddVar, because this check sees such a read "
        + "only when the function runs. When the settings of another environment use it, declare it too or set o.AllowUnusedVars = true.",
        "unused-variable");

    public static ExpressionException UnknownSetting(string key, string source, string? near, IReadOnlyList<string> known) => InValue(
        key,
        source,
        $"the package has no setting with this name.{DidYouMean(near)} Known: {ListOf(known)}.",
        "correct the name or remove the line.",
        "unknown-setting");

    public static ExpressionException PresetsOff(string key, string source) => InValue(
        key,
        source,
        "the presets are off, so this key has no effect.",
        "call o.UsePresets() where the application adds the expressions, or remove the key.",
        PresetsOffCode);

    public static ExpressionException OtherPresetKey(string key, string source, string presetKey) => InValue(
        key,
        source,
        $"the key {presetKey} chooses the preset, so this key has no effect.",
        $"write the name of the preset into {presetKey} and remove this key, or call o.UsePresets() without a key.",
        PresetsOffCode);

    public static ExpressionException PresetReadsItself(string key, string source) => InValue(
        key,
        source,
        "this value chooses the preset, so it cannot read the preset, and the preset cannot change it.",
        "write the plain name of a preset, or an expression that reads only keys without a value in the preset.",
        "preset-key",
        isMistake: true);

    public static ExpressionException UnknownPreset(string key, string source, string? near, IReadOnlyList<string> names) => InValue(
        key,
        source,
        $"no preset has the name in this value.{DidYouMean(near)} Presets: {ListOf(names)}.",
        "use one of these names, or add the preset to a source before the expressions; an empty value chooses none.",
        "unknown-preset",
        isMistake: true);

    public static ExpressionException PresetChoiceWithComma(string key, string source) => InValue(
        key,
        source,
        "this value has a comma, but only one preset can be chosen.",
        "write the name of one preset, and put the values that both need into the settings outside of the presets.",
        "several-presets",
        isMistake: true);

    public static ExpressionException PresetChoiceWithKeys(string key, string source) => InValue(
        key,
        source,
        "this key has keys below it, such as a list, but only one preset can be chosen.",
        $"write the name of one preset as the value of {key}, and remove the keys below it.",
        "several-presets",
        isMistake: true);

    public static ExpressionException PresetNameWithComma(string key, string source) => InValue(
        key,
        source,
        "the name of this preset has a comma; a choice with a comma is an error, because only one preset can be chosen.",
        "give the preset a name without a comma.",
        "several-presets");

    public static ExpressionException PresetSectionWithText(string key, string source, string presetKey) => InValue(
        key,
        source,
        "only the keys below this one count, so its own text has no effect.",
        $"write the name of a preset into {presetKey} to choose it, and remove the text of this key; "
        + "a value of a preset needs its own key below the name of the preset.",
        "preset-section");

    public static ExpressionException PresetList(string key, string source, int length, int lengthBelow) => InValue(
        key,
        source,
        $"the list of the preset is shorter ({length}) than the list below it ({lengthBelow}), and .NET would keep the rest.",
        $"write a list with {lengthBelow} values, or keep the list only in presets.",
        "preset-list");

    public static ExpressionException PresetEmpty(string key, string source) => InValue(
        key,
        source,
        "the preset gives an empty value for a key that has other keys below it, and .NET would keep them.",
        "remove the key from the preset, or write the values that change.",
        "preset-list");

    public static ExpressionException PresetText(string key, string source) => InValue(
        key,
        source,
        "config() reads an expression inside of a preset, where it is only text.",
        "read the key without the section of the presets and the name; it has the value of the chosen preset.",
        "preset-text");

    public static ExpressionException ComputedKeyFailed(ErrorPlace place, bool isMistake) => InExpression(
        place,
        "reads a key that has a wrong value; the key is not shown, because a function computed it.",
        "read that key directly to see its error; the reason can be a cycle: the value of that key reads this one.",
        "computed-key",
        isMistake);

    public static ExpressionException FunctionStopped(string problem, string fix) =>
        InContext(new(problem, fix, "function-stopped") { IsByAuthor = true });

    public static ExpressionException StoreUnavailable(string problem, string fix) =>
        InContext(new(problem, fix, "store-unavailable") { IsByAuthor = true });

    // The name of the entry can be a secret: it is an argument that is quoted or that another function gave.
    public static ExpressionException NoLogin(string fix) => InContext(new("the entry of the keyring has no login.", fix, "no-login"));

    public static ExpressionException SeveralLogins() => InContext(new(
        "the keyring has entries with different logins for this service.",
        "remove the entries that you do not use, or write the user in the value and read its password with ~{keyring(service, user)}.",
        "several-logins"));

    public static ExpressionException ContentRootNotSet() => InContext(new(
        "the content root is not set.",
        "set o.ContentRoot to the folder of the project, or call AddExpressions without a mode, which finds it.",
        "content-root"));

    public static ExpressionException ContentRootMissing(string folder) => InContext(new(
        $"the content root '{folder}' is not an existing folder.",
        "correct o.ContentRoot, or the content root of the host, to the folder of the project.",
        "content-root"));

    public static ExpressionException ContentRootNotAbsolute() => InContext(new(
        "the content root is not an absolute path.",
        "correct o.ContentRoot, or the content root of the host, to an absolute path.",
        "content-root"));

    public static ExpressionException CommandNotFound(string command) => InContext(new(
        $"the command '{command}' is not found.",
        "install it and add its folder to PATH, or use its absolute path; a .cmd or .bat file is not started.",
        CommandNotFoundCode));

    public static ExpressionException PermissionsUnknown(string command) => InContext(new(
        $"the command '{command}' was not started, because this version of .NET cannot read who may execute it.",
        "run the application on a supported version of .NET, or use the absolute path of the command.",
        "permissions-unknown"));

    public static bool IsCommandNotFound(ExpressionException error) => error.Detail?.Code == CommandNotFoundCode;

    public static ExpressionException Syntax(string key, string source, SyntaxError error) => InValue(
        key,
        source,
        $"the expression is wrong at position {error.Position}. {error.Reason}",
        $"correct it, {LiteralFix}",
        "syntax");

    public static ExpressionException UnknownFunction(string key, string source, int position) => InValue(
        key,
        source,
        $"the expression at position {position} calls an unknown function.",
        $"add the function with o.AddFunc or its extension, correct the name, {LiteralFix}",
        "unknown-function");

    public static ExpressionException PresetFunctionOff(string key, string source, int position) => InValue(
        key,
        source,
        $"the expression at position {position} reads the name of the preset, but the presets are off.",
        "call o.UsePresets() where the application adds the expressions, or remove the expression.",
        PresetsOffCode);

    public static ExpressionException UnknownFormat(
        string key,
        string source,
        int position,
        IReadOnlyList<string> known) => InValue(
        key,
        source,
        $"the format at position {position} is unknown.",
        $"{(known.Count == 0 ? "" : $"use {string.Join(", ", known)}, or ")}add the format with o.AddFormat.",
        "unknown-format");

    public static ExpressionException SwitchedOffFormat(
        string key,
        string source,
        int position,
        string format,
        string switchName) => InValue(
        key,
        source,
        $"the format '{format}' at position {position} is switched off.",
        $"remove the line {SwitchOff(switchName)}, add an own format with o.AddFormat, or use another format.",
        "unknown-format");

    public static ExpressionException Cycle(string key, string source, IEnumerable<string> path) => InValue(
        key,
        source,
        $"cycle: {string.Join(" -> ", path)}.",
        "give one of these keys a value that does not read the others.",
        "cycle",
        isMistake: true);

    public static ExpressionException ChainTooDeep(string key, string source, string firstKey, int limit) => InValue(
        key,
        source,
        $"the chain of keys that starts at '{firstKey}' has more than {limit} expressions inside of each other.",
        "write the value into a key that is nearer to the start of the chain, or use fewer expressions inside of others.",
        "config-chain",
        isMistake: true);

    public static ExpressionException NotLocal(ErrorPlace place, string? environment, bool isFound, IEnumerable<string> local) =>
        environment is null
            ? InExpression(
                place,
                "is not allowed: the mode is Reject, which replaces nothing.",
                "use a plain value here, or pass ExpressionMode.Expand.",
                "not-local")
            : InExpression(
                place,
                $"is not allowed in the environment '{environment}'. Local environments: {string.Join(", ", local)}.",
                (IsProduction(environment)
                    ? $"use a plain value here, or {SetVariables} on a computer of a developer."
                    : $"use a plain value here, {SetVariables}, "
                    + $"""call o.LocalEnvironments.Add("{environment}"), or call o.ExpandEverywhere().""")
                + (isFound ? $" When the host has another environment, add the line {TellEnvironment} to the call." : ""),
                "not-local");

    public static ExpressionException ArgumentCount(ErrorPlace place, int expected, int actual) => InExpression(
        place,
        $"has the wrong number of arguments: {actual}. The function takes {expected}.",
        $"write {expected}; quote an argument that has a comma, like 'a, b'.",
        "argument-count");

    public static ExpressionException NoValue(ErrorPlace place) => InExpression(
        place,
        "has no value.",
        "set the value where the function reads it, or add a fallback with ??.",
        "no-value");

    public static ExpressionException NoPreset(ErrorPlace place, string presetKey) => InExpression(
        place,
        "has no value: no preset is chosen.",
        $"set {presetKey} to the name of a preset, or add a fallback with ??.",
        "no-value");

    public static ExpressionException NoBranch(ErrorPlace place, string branchKey) => InExpression(
        place,
        "has no value: the project is not in a git repository, or HEAD is detached, as in many builds.",
        $"set {branchKey} (as an environment variable: {branchKey.Replace(":", "__")}), or add a fallback with ??.",
        "no-value");

    // The branch can come from an expression with a secret, so it is not shown.
    public static ExpressionException NoTicket(ErrorPlace place, string branchKey) => InExpression(
        place,
        "has no value: the branch has no ticket.",
        $"set TicketStyles or TicketProjects of the git extension to the names of your branches, set {branchKey}, or add a fallback with ??.",
        "no-value");

    public static ExpressionException KeyNotSet(ErrorPlace place, string key, string? description, string? near) => InExpression(
        place,
        $"has no value: the key {key} is not set.{(description is null ? "" : $" It is: {description.TrimEnd().TrimEnd('.')}.")}"
        + DidYouMean(near),
        $"add {key} to a configuration source, or add a fallback with ??.",
        KeyNotSetCode);

    public static ExpressionException HiddenKeyNotSet(ErrorPlace place) => InExpression(
        place,
        "has no value: the key is not set. The key is not shown, because it can be a secret.",
        "correct the name or add the key to a configuration source, or add a fallback with ??.",
        KeyNotSetCode);

    public static ExpressionException NoKeyringEntry(ErrorPlace place, string fix) => InExpression(
        place,
        "has no value: the entry of the keyring does not exist.",
        $"{fix} Or add a fallback with ??.",
        "no-value");

    public static ExpressionException EmptyVariableName(ErrorPlace place, string section) => InExpression(
        place,
        "has an empty name.",
        $"write the name of a key in the section {section}: ~{{var(Domain)}} reads {section}:Domain.",
        "empty-variable-name");

    public static ExpressionException FunctionFailed(ErrorPlace place, string part, string exceptionType) => InExpression(
        place,
        $"failed{part} with {exceptionType}.",
        "debug the function; the message of the exception is not shown, because it can contain a secret.",
        "function-failed");

    public static ExpressionException FormatFailed(ErrorPlace place, string format, string exceptionType) => InExpression(
        place,
        $"failed in its format '{format}' with {exceptionType}.",
        "debug the format; the message of the exception is not shown, because it can contain a secret.",
        FormatCode);

    public static ExpressionException EmptySlug() => InFormat(
        "the value has no ASCII letter or digit.",
        "use a value with a letter from a to z or a digit, or remove the format.");

    public static ExpressionException NotUnicode() => InFormat(
        "the value has half of a character, which UTF-8 cannot write.",
        "correct the value where the function reads it.");

    public static ExpressionException NotBase64() => InFormat(
        "the value is not the base64 of a UTF-8 text.",
        "correct the value where the function reads it, or remove the format when the value is plain text.");

    public static ExpressionException FailedInContext(ErrorPlace place, string part, ErrorDetail detail) =>
        InExpression(place, $"failed{part}: {detail.Problem}", detail.Fix, detail.Code);

    public static ExpressionException TookTooLong(ErrorPlace place, string part, TimeSpan limit) => InExpression(
        place,
        $"took longer than {Seconds(limit)} s{part}.",
        "check what the function waits for, or set a longer FunctionTimeout on its extension or on the options.",
        "timeout");

    public static ExpressionException SkippedAfterTimeout(ErrorPlace place, TimeSpan limit) => InExpression(
        place,
        $"was not called: a function of the same extension took longer than {Seconds(limit)} s.",
        "check what that function waits for, or set a longer FunctionTimeout on the extension or on the options.",
        "timeout");

    // Without a limit a second thread waits, so only the function itself can be the reason.
    public static ExpressionException ReadsItself(ErrorPlace place, TimeSpan limit)
    {
        var (otherReason, otherFix) = limit == Timeout.InfiniteTimeSpan
            ? ("", "")
            : ($", or a parallel call of the same function takes longer than {Seconds(limit)} s",
                "; if the function does not read it, check what it waits for, "
                + "or set a longer FunctionTimeout on its extension or on the options");
        return InExpression(
            place,
            $"reads itself, because its function reads a key that needs the same call{otherReason}.",
            $"do not read this key inside the function{otherFix}.",
            "reads-itself",
            isMistake: true);
    }

    public static string LinkTo(string code) => Page + code;

    public static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static ExpressionException InContext(ErrorDetail detail) =>
        new(new Mistake(detail.Code, null, null, Text($"The function failed: {detail.Problem}", detail.Fix, detail.Code))) { Detail = detail };

    private static ExpressionException InFormat(string problem, string fix) =>
        new(new Mistake(FormatCode, null, null, Text($"The format failed: {problem}", fix, FormatCode)))
        {
            Detail = new(problem, fix, FormatCode),
        };

    private static ExpressionException InExpression(
        ErrorPlace place,
        string problem,
        string fix,
        string code,
        bool isMistake = false) =>
        InValue(place.Key, place.Source, $"{place.Expression} {problem}", fix, code, isMistake);

    private static ExpressionException InValue(
        string key,
        string source,
        string problem,
        string fix,
        string code,
        bool isMistake = false) =>
        new(new Mistake(code, key, source, Text($"{key}: {problem} Source: {source}.", fix, code))) { IsMistake = isMistake };

    // Functions in production need a decision and not the next line of an error.
    private static bool IsProduction(string environment) => string.Equals(environment, "Production", StringComparison.OrdinalIgnoreCase);

    private static string DidYouMean(string? near) => near is null ? "" : $" Did you mean {near}?";

    private static string ListOf(IReadOnlyList<string> names) => names.Count == 0 ? "none" : string.Join(", ", names);

    // One mistake is one line, also when an author or an argument has a line break.
    private static string Text(string problem, string fix, string code) =>
        string.Join(" ", $"{problem} Fix: {fix} Docs: {LinkTo(code)}".Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
}
