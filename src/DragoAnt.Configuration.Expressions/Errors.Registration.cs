using System.Globalization;
using DragoAnt.Configuration.Expressions.Parsing;

namespace DragoAnt.Configuration.Expressions;

/// <content>The mistakes in the calls: the registration, the order of the sources and the settings of the options.</content>
internal static partial class Errors
{
    private const string LaterFix =
        "add the source before the call that adds the expressions, "
        + "or call AddExpressions(_ => { }) on the configuration builder after the source";

    private const string TellEnvironment = "o.EnvironmentName = builder.Environment.EnvironmentName;";

    public static ExpressionException EnvironmentNotCertain(string found) => InCall(
        $"AddExpressions found the environment '{found}', but a host can have another one: its sources were removed or changed, "
        + "or it has no defaults, or the builder only has a base path, a content root or variables like the one of a host.",
        $"add the line {TellEnvironment} to the call. In ConfigureHostConfiguration, move the call to ConfigureAppConfiguration. "
        + """Without a host, write o.EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production"; there.""",
        "environment-not-certain");

    public static ExpressionException NameConflicts(
        IReadOnlyList<string> functions,
        IReadOnlyList<string> fallbacks,
        IReadOnlyList<string> formats,
        IReadOnlyList<string> variables,
        IReadOnlyList<string> switches)
    {
        List<string> fixes = [];
        if (functions.Count > 0)
        {
            fixes.Add("""give a function another name, also with o.Rename("name", "new-name", x => x.AddContoso()), """
                + """or put one registration inside o.WithSchema("co", x => x.AddContoso()) to call its functions as co:name""");
        }

        if (fallbacks.Count > 0)
            fixes.Add("keep one fallback for each function");
        if (formats.Count > 0)
        {
            fixes.Add("""give a format another name, also with o.Rename("name", "new-name", x => x.AddContoso())"""
                + string.Concat(switches.Select(name => $", or remove the standard formats of its group with {SwitchOff(name)}")));
        }

        if (variables.Count > 0)
            fixes.Add("keep one o.AddVar for each variable");

        return InCall(
            $"These names are already used: {string.Join("; ", functions.Concat(fallbacks).Concat(formats).Concat(variables))}.",
            $"{string.Join("; ", fixes)}.",
            "name-conflict");
    }

    public static ExpressionException FallbackUnknown(string name, string owner) => InCall(
        $"The fallback '{name}' of {owner} has no function with this name.",
        "correct the name, and add the fallback inside the same WithSchema or AddExtension as its function.",
        "fallback-unknown");

    public static ExpressionException FallbackOwner(string name, string functionOwner, string fallbackOwner) => InCall(
        $"The function '{name}' comes from {functionOwner}, but its fallback comes from {fallbackOwner}.",
        "add the fallback for a function of an extension in the callback of AddExtension, and for any other function on the options.",
        "fallback-owner");

    public static ExpressionException FallbackArguments(string name, int? expected, int actual) => InCall(
        $"The fallback '{name}' takes {actual} arguments, but its function takes {expected?.ToString(CultureInfo.InvariantCulture) ?? "any number"}.",
        "give both the same number of arguments, or use AddFallbackAny.",
        "fallback-arguments");

    public static ExpressionException ReservedName(string name) => InCall(
        $"The function name '{name}' is reserved for the package.",
        $"use another name, such as 'my-{name}'.",
        "reserved-name");

    public static ArgumentException BadName(string name) => WithCode("bad-name", code => new ArgumentException(Text(
        $"'{name}' is not a valid name. {Names.Rule}",
        Names.Correct(name) is { } correct ? $"use '{correct}'." : "use a name such as 'short-name'.",
        code)));

    public static ArgumentException BadVariableName(string name) => WithCode("bad-name", code => new ArgumentException(Text(
        $"'{name}' cannot be the name of a variable, because it is empty or has an empty part.",
        "use a name such as 'Domain', or 'Db:Host' for a key inside of another one.",
        code)));

    public static ArgumentOutOfRangeException BadTimeout() => WithCode(
        "bad-timeout",
        code => new ArgumentOutOfRangeException(null, Text(
            "FunctionTimeout must be more than zero and at most 24 days and 20 hours, or Timeout.InfiniteTimeSpan.",
            "set a time in this range, such as FunctionTimeout = TimeSpan.FromSeconds(30), or Timeout.InfiniteTimeSpan for a function "
            + "that waits for a person.",
            code)));

    public static ExpressionException BadTicketPattern(string pattern) => InCall(
        $"The TicketPattern '{pattern}' is not a regular expression with a group named ticket.",
        "correct it, and put the id into the group, like task_(?<ticket>[0-9]+).",
        "ticket-settings");

    public static ExpressionException BadTicketProject(string project) => InCall(
        $"'{project}' in TicketProjects is not the name of a project.",
        "write only the part before the '-', like ABC: a letter, then letters or digits.",
        "ticket-settings");

    public static ExpressionException TicketProjectsMissing() => InCall(
        "TicketProjects of the git extension is empty, so a branch such as release/beta-1 would have the ticket beta-1.",
        """add the line git.TicketProjects = ["ABC"] with the projects of your team in the callback of AddExtension<GitExtension>, """
        + "or set TicketStyles without TicketStyle.Key when your tickets have no project.",
        "ticket-settings",
        isMistake: true);

    public static ExpressionException SchemaInSchema(string outer, string inner) => InCall(
        $"The schema '{inner}' is inside the schema '{outer}'.",
        "call WithSchema outside of the other one.",
        "schema-in-schema");

    public static ExpressionException RenameUnknown(string name, IReadOnlyList<string> inside) => InCall(
        $"Rename cannot find '{name}'. Names added inside: {ListOf(inside)}.",
        "use one of these names; an extension adds its built-in functions only the first time it is added.",
        "rename");

    public static ExpressionException ExtensionNotAdded(string type) => InCall(
        $"{type} is not added to the options yet.",
        "add functions in AddBuiltIns or in the callback of AddExtension.",
        "extension-not-added");

    public static ExpressionException SourceInserted(string type) => InCall(
        $"A source of the type {type} was put before the expressions after the call of AddExpressions.",
        "add the source before this call, or call AddExpressions(_ => { }) on the configuration builder after it.",
        "source-inserted",
        type);

    public static ExpressionException NotLast(IReadOnlyList<string> sources) => InCall(
        $"These sources were added after the expressions: {string.Join("; ", sources)}. With MustBeLast this is an error.",
        "move the call to the end, after the last source, or call AddExpressions(_ => { }) on the configuration builder there.",
        "must-be-last",
        string.Join("; ", sources),
        isMistake: true);

    public static ExpressionException ExpressionsMissing() => InCall(
        "This configuration cannot replace expressions: AddExpressions is missing.",
        "call AddConfigurationExpressions on the host builder or AddExpressions on the configuration builder.",
        "expressions-missing");

    public static ExpressionException NotTheRoot() => InCall(
        "VerifyExpressions got a part of a configuration.",
        "call it on the root, which is the result of Build(), and not on a section.",
        "not-the-root");

    public static ExpressionException ExpressionInLaterSource(string key, string source) => InValue(
        key,
        source,
        "the value has an expression, but its source is added after the expressions, so it is not replaced.",
        $"{LaterFix}.",
        "later-source");

    public static ExpressionException LaterOverride(string key, string source) => InValue(
        key,
        source,
        "an expression reads this key, for example with config() or var(), "
        + "but a source added after the expressions also has a value for it.",
        $"{LaterFix}.",
        "later-override");

    public static ExpressionException ComputedLaterOverride(ErrorPlace place) => InExpression(
        place,
        "reads a key, but a source added after the expressions also has a value for that key.",
        $"{LaterFix}.",
        "later-override");

    public static ExpressionException LaterPresetChoice(string key, string source) => InValue(
        key,
        source,
        "this value chooses the preset, but a source added after the expressions also has a value for it.",
        $"{LaterFix}.",
        "later-override");

    public static ExpressionException LaterPreset(string key, string source) => InValue(
        key,
        source,
        "the chosen preset has values in a source that is added after the expressions, so they are not used.",
        $"{LaterFix}; a later source can have the same keys outside of the presets.",
        "later-source");

    public static ArgumentException BadPresetKey(string key, string presets) => WithCode("preset-key", code => new ArgumentException(Text(
        $"'{key}' cannot be the key that chooses the preset.",
        $"use a key outside of the section {presets}, or call o.UsePresets() without a key.",
        code)));

    public static ArgumentException BadSectionName(string name) => WithCode("section-name", code => new ArgumentException(Text(
        $"'{name}' cannot be the section of the package, because it is empty or has an empty part.",
        "use a name such as ContosoExpressions, or Contoso:Expressions for a section inside of another one.",
        code)));

    public static ExpressionException SectionConflict(IReadOnlyList<string> names) => InCall(
        $"The extensions choose different sections for the package: {string.Join(", ", names)}.",
        """set the name that your settings files have in the application, such as o.SectionName = "ContosoExpressions"; it wins over the extensions.""",
        "section-name");

    private static ExpressionException InCall(
        string problem,
        string fix,
        string code,
        string? source = null,
        bool isMistake = false) => new(new Mistake(code, null, source, Text(problem, fix, code))) { IsMistake = isMistake };

    // These exceptions belong to .NET, so the code is only in their data.
    private static T WithCode<T>(string code, Func<string, T> create)
        where T : Exception
    {
        var error = create(code);
        error.Data[CodeInData] = code;
        return error;
    }

    private static string SwitchOff(string switchName) => $"o.{switchName} = false";
}
