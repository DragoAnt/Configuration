using System.Diagnostics.CodeAnalysis;

namespace DragoAnt.Configuration.Expressions.Registration;

internal sealed record FunctionEntry(
    string Name,
    string Owner,
    int? ArgumentCount,
    object ExtensionKey,
    Func<ExpressionContext, IReadOnlyList<string>, string?> Invoke)
{
    public FallbackEntry? Fallback { get; init; }

    public ExpressionExtension? Extension => ExtensionKey as ExpressionExtension;
}

internal sealed record FallbackEntry(
    string Name,
    string Owner,
    int? ArgumentCount,
    ExpressionExtension? Extension,
    Func<ExpressionContext, IReadOnlyList<string>, string?> Invoke);

internal sealed record FormatEntry(string Name, string Owner, ExpressionExtension? Extension, Func<string, string> Format)
{
    /// <summary>The switch that removed the format, or null.</summary>
    public string? SwitchedOffBy => Extension is BuiltInFormats { IsOn: false } group ? group.Switch : null;
}

internal readonly record struct StagedStart(int Functions, int Fallbacks, int Formats, int Variables);

internal sealed class FunctionRegistry
{
    private readonly Dictionary<string, FunctionEntry> _functions = new(StringComparer.Ordinal);
    private readonly List<FormatEntry> _formats = [];
    private readonly Dictionary<string, VariableEntry> _variables = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(Type, string?), ExpressionExtension> _extensions = [];

    private readonly List<FunctionEntry> _stagedFunctions = [];
    private readonly List<FallbackEntry> _stagedFallbacks = [];
    private readonly List<FormatEntry> _stagedFormats = [];
    private readonly List<VariableEntry> _stagedVariables = [];
    private readonly List<(Type, string?)> _stagedExtensions = [];
    private int _depth;

    public IReadOnlyCollection<ExpressionExtension> Extensions => _extensions.Values;

    public IReadOnlyCollection<VariableEntry> Variables => _variables.Values;

    public VariableEntry? FindVariable(string name) => _variables.GetValueOrDefault(name);

    public bool TryGet(string name, [MaybeNullWhen(false)] out FunctionEntry entry) =>
        _functions.TryGetValue(name, out entry);

    public IReadOnlyList<string> FormatNames => [.. ActiveFormats.Select(format => format.Name)];

    private IEnumerable<FormatEntry> ActiveFormats => _formats.Where(format => format.SwitchedOffBy is null);

    public bool TryGetFormat(string name, [MaybeNullWhen(false)] out Func<string, string> format)
    {
        format = ActiveFormats.FirstOrDefault(entry => entry.Name == name)?.Format;
        return format is not null;
    }

    public string? FindSwitchOf(string format) => _formats.Find(entry => entry.Name == format)?.SwitchedOffBy;

    // Names are added only when the outermost scope ends, so one error has all conflicts and nothing is half done.
    public void Scope(Action<StagedStart> register)
    {
        var start = new StagedStart(_stagedFunctions.Count, _stagedFallbacks.Count, _stagedFormats.Count, _stagedVariables.Count);
        var extensions = _stagedExtensions.Count;
        _depth++;
        try
        {
            register(start);
            if (_depth == 1)
                Commit();
        }
        catch
        {
            foreach (var key in _stagedExtensions.Skip(extensions))
                _extensions.Remove(key);
            Truncate(_stagedExtensions, extensions);
            Truncate(_stagedFunctions, start.Functions);
            Truncate(_stagedFallbacks, start.Fallbacks);
            Truncate(_stagedFormats, start.Formats);
            Truncate(_stagedVariables, start.Variables);
            throw;
        }
        finally
        {
            if (--_depth == 0)
                _stagedExtensions.Clear();
        }
    }

    public void Add(FunctionEntry entry) => _stagedFunctions.Add(entry);

    public void AddFallback(FallbackEntry entry) => _stagedFallbacks.Add(entry);

    public void AddFormat(FormatEntry entry) => _stagedFormats.Add(entry);

    public void AddVariable(VariableEntry entry) => _stagedVariables.Add(entry);

    public void AddSchema(StagedStart start, string schema) => ChangeFunctionNames(start, name => $"{schema}:{name}");

    // A format has no schema, so its name is changed only here.
    public void Rename(StagedStart start, string name, string newName)
    {
        List<string> inside =
        [
            .. _stagedFunctions.Skip(start.Functions).Select(entry => entry.Name)
                .Concat(_stagedFormats.Skip(start.Formats).Select(entry => entry.Name))
                .Distinct(),
        ];
        if (!inside.Contains(name))
            throw Errors.RenameUnknown(name, inside);

        ChangeFunctionNames(start, added => added == name ? newName : added);
        for (var index = start.Formats; index < _stagedFormats.Count; index++)
        {
            if (_stagedFormats[index].Name == name)
                _stagedFormats[index] = _stagedFormats[index] with { Name = newName };
        }
    }

    private void ChangeFunctionNames(StagedStart start, Func<string, string> change)
    {
        for (var index = start.Functions; index < _stagedFunctions.Count; index++)
            _stagedFunctions[index] = _stagedFunctions[index] with { Name = change(_stagedFunctions[index].Name) };
        for (var index = start.Fallbacks; index < _stagedFallbacks.Count; index++)
            _stagedFallbacks[index] = _stagedFallbacks[index] with { Name = change(_stagedFallbacks[index].Name) };
    }

    public ExpressionExtension? FindExtension(Type type, string? schema) => _extensions.GetValueOrDefault((type, schema));

    public void AddExtension(Type type, string? schema, ExpressionExtension extension)
    {
        _extensions.Add((type, schema), extension);
        _stagedExtensions.Add((type, schema));
    }

    private static void Truncate<T>(List<T> list, int count) => list.RemoveRange(count, list.Count - count);

    private void Commit()
    {
        ThrowConflicts();
        foreach (var fallback in _stagedFallbacks)
            CheckFallback(fallback);

        foreach (var entry in _stagedFunctions)
            _functions.Add(entry.Name, entry);
        foreach (var fallback in _stagedFallbacks)
            _functions[fallback.Name] = _functions[fallback.Name] with { Fallback = fallback };
        _formats.AddRange(_stagedFormats);
        foreach (var variable in _stagedVariables)
            _variables.Add(variable.Name, variable);
        _stagedFunctions.Clear();
        _stagedFallbacks.Clear();
        _stagedFormats.Clear();
        _stagedVariables.Clear();
    }

    private void ThrowConflicts()
    {
        var formats = FormatConflicts();
        List<string> functions = [.. FunctionConflicts()];
        List<string> fallbacks = [.. FallbackConflicts()];
        List<string> variables = [.. VariableConflicts()];
        if (formats.Count + functions.Count + fallbacks.Count + variables.Count == 0)
            return;

        throw Errors.NameConflicts(
            functions,
            fallbacks,
            [.. formats.Select(same => $"format '{same.Key}' is used by {string.Join(" and ", same.Select(format => format.Owner))}")],
            variables,
            SwitchesOf(formats));
    }

    private void CheckFallback(FallbackEntry fallback)
    {
        var function = _stagedFunctions.Find(entry => entry.Name == fallback.Name)
            ?? _functions.GetValueOrDefault(fallback.Name)
            ?? throw Errors.FallbackUnknown(fallback.Name, fallback.Owner);
        if (function.Extension != fallback.Extension)
            throw Errors.FallbackOwner(fallback.Name, function.Owner, fallback.Owner);
        if (fallback.ArgumentCount is { } count && count != function.ArgumentCount)
            throw Errors.FallbackArguments(fallback.Name, function.ArgumentCount, count);
    }

    private IEnumerable<string> FunctionConflicts() =>
        from staged in _stagedFunctions.GroupBy(entry => entry.Name, StringComparer.Ordinal)
        let all = _functions.TryGetValue(staged.Key, out var added) ? staged.Prepend(added) : staged
        where all.Skip(1).Any()
        select $"'{staged.Key}' is used by {string.Join(" and ", all.Select(entry => entry.Owner))}";

    private IEnumerable<string> FallbackConflicts() =>
        from staged in _stagedFallbacks.GroupBy(fallback => fallback.Name, StringComparer.Ordinal)
        let owners = staged.Select(fallback => fallback.Owner)
        let all = _functions.GetValueOrDefault(staged.Key)?.Fallback is { } added ? owners.Prepend(added.Owner) : owners
        where all.Skip(1).Any()
        select $"fallback '{staged.Key}' is used by {string.Join(" and ", all)}";

    private IEnumerable<string> VariableConflicts() =>
        from staged in _stagedVariables.GroupBy(variable => variable.Name, StringComparer.OrdinalIgnoreCase)
        let all = FindVariable(staged.Key) is { } added ? staged.Prepend(added) : staged
        where all.Skip(1).Any()
        select $"variable '{all.First().Name}' is declared by {string.Join(" and ", all.Select(variable => variable.Owner))}";

    // All formats and not only the new ones: a second call can switch a group on again.
    private List<IGrouping<string, FormatEntry>> FormatConflicts() =>
    [
        .. ActiveFormats.Concat(_stagedFormats.Where(format => format.SwitchedOffBy is null))
            .GroupBy(format => format.Name, StringComparer.Ordinal)
            .Where(same => same.Skip(1).Any()),
    ];

    private static IReadOnlyList<string> SwitchesOf(IEnumerable<IGrouping<string, FormatEntry>> formats) =>
    [
        .. formats.SelectMany(same => same).Select(format => format.Extension).OfType<BuiltInFormats>()
            .Select(group => group.Switch).Distinct(),
    ];
}
