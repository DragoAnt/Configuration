namespace DragoAnt.Configuration.Expressions;

internal static class Errors
{
    private const string Page = "https://dragoant.github.io/Configuration/errors/#";

    public static ExpressionException NameConflicts(IReadOnlyList<string> conflicts) => new(Text(
        $"These names are already used: {string.Join("; ", conflicts)}.",
        """put the second registration inside o.WithSchema("co", x => x.AddContoso()) to call its functions as co:name, """
        + """or inside o.Rename("name", "new-name", x => x.AddContoso()) to change one name; give a format another name.""",
        "name-conflict"));

    public static ExpressionException ReservedName(string name) => new(Text(
        $"The function name '{name}' is reserved for the package.",
        "use another name.",
        "reserved-name"));

    public static ArgumentException BadName(string name) => new(Text(
        $"'{name}' is not a valid name.",
        "use one or more ASCII letters, digits, '-' or '_'.",
        "bad-name"));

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

    public static ExpressionException ContentRootNotSet(string key) => new(
        Text(
            $"{key}: the content root is not set.",
            "set o.ContentRoot to the folder of the project, or add the expressions on the host builder.",
            "content-root"),
        key);

    private static string Text(string problem, string fix, string anchor) => $"{problem} Fix: {fix} Docs: {Page}{anchor}";
}
