using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Registration;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>The variables that expressions read, found in their text; nothing is replaced.</summary>
internal sealed class VariableUsage(PackageSection section)
{
    private readonly HashSet<string> _used = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _shown = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _wrongTexts = [];

    /// <summary>The names that an error can show; a quoted argument can be a secret.</summary>
    public IEnumerable<string> ShownNames => _shown;

    /// <summary>The first key whose expression gets the name of a variable from another expression.</summary>
    public string? KeyWithComputedName { get; private set; }

    // A wrong expression has its own error, so its variables must not get a second one.
    public bool Uses(string name) =>
        _used.Contains(name) || _wrongTexts.Exists(text => text.Contains(name, StringComparison.OrdinalIgnoreCase));

    public void AddKey(string key)
    {
        if (section.FindVariable(key) is { } name)
            _used.Add(name);
    }

    /// <summary>Adds a key that an expression computed; with another result it reads another variable.</summary>
    public void AddComputedKey(string key, string computedKey)
    {
        if (section.FindVariable(computedKey) is not null)
            KeyWithComputedName ??= key;
    }

    public void AddText(string key, string text)
    {
        if (!TemplateParser.NeedsParsing(text))
            return;

        if (TemplateParser.Parse(text).Template is { } template)
            Add(key, template);
        else
            _wrongTexts.Add(text);
    }

    private void Add(string key, Template template)
    {
        foreach (var part in template.Parts.OfType<ExpressionPart>())
        {
            if (Names.ReadsKey(part.Name) && part.Arguments is [var name])
                AddName(key, part.Name, name);
            foreach (var argument in part.Arguments)
                Add(key, argument.Value);
            if (part.Fallback is { } fallback)
                Add(key, fallback.Value);
        }
    }

    private void AddName(string key, string function, Argument argument)
    {
        var start = argument.Value.Parts[0] is LiteralPart literal ? literal.Text : "";
        if (argument.Value.HasExpressions)
        {
            if (function == Names.Var || CanBeVariable(start))
                KeyWithComputedName ??= key;
            return;
        }

        if ((function == Names.Var ? start : section.FindVariable(start)) is not { } name)
            return;

        _used.Add(name);
        if (!argument.IsQuoted)
            _shown.Add(name);
    }

    private bool CanBeVariable(string startOfKey)
    {
        var variables = $"{section.Vars}:";
        return variables.StartsWith(startOfKey, StringComparison.OrdinalIgnoreCase)
            || startOfKey.StartsWith(variables, StringComparison.OrdinalIgnoreCase);
    }
}
