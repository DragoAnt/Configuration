using System.Globalization;
using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions;

internal sealed record ErrorDetail(string Problem, string Fix, string Anchor)
{
    public bool IsByAuthor { get; init; }
}

internal readonly record struct ErrorPlace(string Key, string Source, string Expression);

internal static class Errors
{
    private const string Page = "https://dragoant.github.io/Configuration/errors/#";

    private const string LiteralFix = "or double the '{' when the text is not an expression.";

    public static ExpressionException NameConflicts(IReadOnlyList<string> conflicts) => new(Text(
        $"These names are already used: {string.Join("; ", conflicts)}.",
        """put the second registration inside o.WithSchema("co", x => x.AddContoso()) to call its functions as co:name, """
        + """or inside o.Rename("name", "new-name", x => x.AddContoso()) to change one name; give a format another name; """
        + "keep one fallback for each function.",
        "name-conflict"));

    public static ExpressionException FallbackUnknown(string name, string owner) => new(Text(
        $"The fallback '{name}' of {owner} has no function with this name.",
        "correct the name, and add the fallback inside the same WithSchema or AddExtension as its function.",
        "fallback-unknown"));

    public static ExpressionException FallbackOwner(string name, string functionOwner, string fallbackOwner) => new(Text(
        $"The function '{name}' comes from {functionOwner}, but its fallback comes from {fallbackOwner}.",
        "add the fallback for a function of an extension in the callback of AddExtension, and for any other function on the options.",
        "fallback-owner"));

    public static ExpressionException FallbackArguments(string name, int? expected, int actual) => new(Text(
        $"The fallback '{name}' takes {actual} arguments, but its function takes {expected?.ToString(CultureInfo.InvariantCulture) ?? "any number"}.",
        "give both the same number of arguments, or use AddFallbackAny.",
        "fallback-arguments"));

    public static ExpressionException ReservedName(string name) => new(Text(
        $"The function name '{name}' is reserved for the package.",
        "use another name.",
        "reserved-name"));

    public static ArgumentException BadName(string name) => new(Text(
        $"'{name}' is not a valid name.",
        "use one or more ASCII letters, digits, '-' or '_'.",
        "bad-name"));

    public static ArgumentOutOfRangeException BadTimeout() => new(null, Text(
        "CommandTimeout must be more than zero and at most 24 days.",
        "set a time like TimeSpan.FromSeconds(30).",
        "command-timeout"));

    public static ExpressionException SchemaInSchema(string outer, string inner) => new(Text(
        $"The schema '{inner}' is inside the schema '{outer}'.",
        "call WithSchema outside of the other one.",
        "schema-in-schema"));

    public static ExpressionException RenameUnknown(string name, IReadOnlyList<string> inside) => new(Text(
        $"Rename cannot find '{name}'. Names added inside: {(inside.Count == 0 ? "none" : string.Join(", ", inside))}.",
        "use one of these names; an extension adds its built-in functions only the first time it is added.",
        "rename"));

    public static ExpressionException ExtensionNotAdded(string type) => new(Text(
        $"{type} is not added to the options yet.",
        "add functions in AddBuiltInFunctions or in the callback of AddExtension.",
        "extension-not-added"));

    public static ExpressionException SourceAddedLater(string type) => new(Text(
        $"A source of the type {type} was put before the expressions after the call of AddExpressions.",
        "add the source before this call, or call AddExpressions again after it.",
        "source-added-later"));

    public static ExpressionException ExpressionsMissing() => new(Text(
        "This configuration cannot replace expressions: AddExpressions is missing.",
        "call AddConfigurationExpressions on the host builder or AddExpressions on the configuration builder.",
        "expressions-missing"));

    public static ExpressionException NotTheRoot() => new(Text(
        "VerifyExpressions got a part of a configuration.",
        "call it on the root.",
        "not-the-root"));

    public static ExpressionException ExpressionInLaterSource(string key, string source) => InValue(
        key,
        source,
        "the value has an expression, but its source is added after the expressions, so it is not replaced.",
        "add the source before the call of AddConfigurationExpressions, or call it again after the source.",
        "later-source");

    public static ExpressionException LaterOverride(string key, string source) => InValue(
        key,
        source,
        "an expression reads this key with config(), but a source added after the expressions also has a value for it.",
        "add the source before the call of AddConfigurationExpressions, or call it again after the source.",
        "later-override");

    public static ExpressionException ComputedLaterOverride(ErrorPlace place) => InExpression(
        place,
        "reads a key, but a source added after the expressions also has a value for that key.",
        "add the source before the call of AddConfigurationExpressions, or call it again after the source.",
        "later-override");

    public static ExpressionException LaterPresetChoice(string key, string source) => InValue(
        key,
        source,
        "this value chooses the preset, but a source added after the expressions also has a value for it.",
        "add the source before the call of AddConfigurationExpressions, or call it again after the source.",
        "later-override");

    public static ExpressionException LaterPreset(string key, string source) => InValue(
        key,
        source,
        "the chosen preset has values in a source that is added after the expressions, so they are not used.",
        "add the source before the call of AddConfigurationExpressions, or call it again after the source; "
        + "a later source can have the same keys outside of Presets.",
        "later-source");

    public static ArgumentException BadPresetKey(string key) => new(Text(
        $"'{key}' cannot be the key that chooses the preset.",
        """use a key outside of the section Presets, such as o.UsePresets("Preset").""",
        "preset-key"));

    public static ExpressionException PresetReadsItself(string key, string source) => InValue(
        key,
        source,
        "this value chooses the preset, so it cannot read the preset, and the preset cannot change it.",
        "write the plain name of a preset, or an expression that reads only keys without a value in the preset.",
        "preset-key",
        isMistake: true);

    public static ExpressionException UnknownPreset(string key, string source, string? name, IReadOnlyCollection<string> names) => InValue(
        key,
        source,
        $"{(name is null ? "the expression gives a name that no preset has" : $"there is no preset '{name}'")}. "
        + $"Presets: {(names.Count == 0 ? "none" : string.Join(", ", names))}.",
        "use one of these names, or add the preset to a source before the expressions; an empty value chooses none.",
        "unknown-preset",
        isMistake: true);

    public static ExpressionException PresetList(string key, string source, int length, int lengthBelow) => InValue(
        key,
        source,
        $"the list of the preset is shorter ({length}) than the list below it ({lengthBelow}), and .NET would keep the rest.",
        "write a list that is as long, or keep the list only in presets.",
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
        "config() reads an expression inside of Presets, where it is only text.",
        "read the key without the section Presets and the name; it has the value of the chosen preset.",
        "preset-text");

    public static ExpressionException ComputedKeyFailed(ErrorPlace place, bool isMistake) => InExpression(
        place,
        "reads a key that has a wrong value; the key is not shown, because a function computed it.",
        "read that key directly to see its error; the reason can be a cycle: the value of that key reads this one.",
        "computed-key",
        isMistake);

    public static ExpressionException FailedByAuthor(string problem, string fix) =>
        InContext(new(problem, fix, "failed-by-author") { IsByAuthor = true });

    public static ExpressionException ContentRootNotSet() => InContext(new(
        "the content root is not set.",
        "set o.ContentRoot to the folder of the project, or add the expressions on the host builder.",
        "content-root"));

    public static ExpressionException ContentRootMissing(string folder) => InContext(new(
        $"the content root '{folder}' is not an existing folder.",
        "correct o.ContentRoot, or the content root of the host, to the folder of the project.",
        "content-root"));

    public static ExpressionException CommandNotFound(string command) => InContext(new(
        $"the command '{command}' is not found.",
        "install it and add its folder to PATH, or use its absolute path; a .cmd or .bat file is not started.",
        "command-not-found"));

    public static ExpressionException PermissionsUnknown(string command) => InContext(new(
        $"the command '{command}' was not started, because this version of .NET cannot read who may execute it.",
        "run the application on a supported version of .NET, or use the absolute path of the command.",
        "permissions-unknown"));

    public static bool IsCommandNotFound(ExpressionException error) => error.Detail?.Anchor == "command-not-found";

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

    public static ExpressionException UnknownFormat(string key, string source, int position) => InValue(
        key,
        source,
        $"the expression at position {position} has an unknown format.",
        "use conn, json or url, or add the format with o.AddFormat.",
        "unknown-format");

    public static ExpressionException Cycle(string key, string source, IEnumerable<string> path) => InValue(
        key,
        source,
        $"cycle: {string.Join(" -> ", path)}.",
        "give one of these keys a value that does not read the others.",
        "cycle",
        isMistake: true);

    public static ExpressionException ChainTooLong(string key, string source, string firstKey, int limit) => InValue(
        key,
        source,
        $"the chain of config() that starts at '{firstKey}' has more than {limit} keys.",
        "write the value into a key that is nearer to the start of the chain.",
        "config-chain",
        isMistake: true);

    public static ExpressionException NotLocal(ErrorPlace place, string? environment, IEnumerable<string> local) =>
        environment is null
            ? InExpression(
                place,
                "is not allowed: the mode is Verify, which replaces nothing.",
                "use a plain value here, or pass ExpressionMode.Expand.",
                "not-local")
            : InExpression(
                place,
                $"is not allowed in the environment '{environment}'. Local environments: {string.Join(", ", local)}.",
                "use a plain value here, set DOTNET_ENVIRONMENT to a local environment, "
                + $"""call o.LocalEnvironments.Add("{environment}"), or call o.ExpandEverywhere().""",
                "not-local");

    public static ExpressionException ArgumentCount(ErrorPlace place, int expected, int actual) => InExpression(
        place,
        $"has the wrong number of arguments: {actual}. The function takes {expected}.",
        "change the arguments; quote one that has a comma.",
        "argument-count");

    public static ExpressionException NoValue(ErrorPlace place) => InExpression(
        place,
        "has no value.",
        "set the value where the function reads it, or add a fallback with ??.",
        "no-value");

    public static ExpressionException FunctionFailed(ErrorPlace place, string part, string exceptionType) => InExpression(
        place,
        $"failed{part} with {exceptionType}.",
        "debug the function; the message of the exception is not shown, because it can contain a secret.",
        "function-failed");

    public static ExpressionException FormatFailed(ErrorPlace place, string exceptionType) => InExpression(
        place,
        $"failed in its format with {exceptionType}.",
        "debug the format; the message of the exception is not shown, because it can contain a secret.",
        "format-failed");

    public static ExpressionException FailedInContext(ErrorPlace place, string part, ErrorDetail detail) =>
        InExpression(place, $"failed{part}: {detail.Problem}", detail.Fix, detail.Anchor);

    public static ExpressionException TookTooLong(ErrorPlace place, string part, TimeSpan limit) => InExpression(
        place,
        $"took longer than {Seconds(limit)} s{part}.",
        "check what the function waits for, or set a longer CommandTimeout on its extension or on the options.",
        "timeout");

    public static ExpressionException SkippedAfterTimeout(ErrorPlace place, TimeSpan limit) => InExpression(
        place,
        $"was not called: a function of the same extension took longer than {Seconds(limit)} s.",
        "check what that function waits for, or set a longer CommandTimeout on the extension or on the options.",
        "timeout");

    public static ExpressionException ReadsItself(ErrorPlace place, TimeSpan limit) => InExpression(
        place,
        "reads itself, because its function reads a key that needs the same call, "
        + $"or a parallel call of the same function takes longer than {Seconds(limit)} s.",
        "do not read this key inside the function; if the function does not read it, check what it waits for, "
        + "or set a longer CommandTimeout on its extension or on the options.",
        "reads-itself",
        isMistake: true);

    public static string LinkTo(string anchor) => Page + anchor;

    private static ExpressionException InContext(ErrorDetail detail) =>
        new(Text($"The function failed: {detail.Problem}", detail.Fix, detail.Anchor)) { Detail = detail };

    private static ExpressionException InExpression(
        ErrorPlace place,
        string problem,
        string fix,
        string anchor,
        bool isMistake = false) =>
        InValue(place.Key, place.Source, $"{place.Expression} {problem}", fix, anchor, isMistake);

    private static ExpressionException InValue(
        string key,
        string source,
        string problem,
        string fix,
        string anchor,
        bool isMistake = false) =>
        new(Text($"{key}: {problem} Source: {source}.", fix, anchor), key) { IsMistake = isMistake };

    public static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);

    private static string Text(string problem, string fix, string anchor) => $"{problem} Fix: {fix} Docs: {LinkTo(anchor)}";
}
