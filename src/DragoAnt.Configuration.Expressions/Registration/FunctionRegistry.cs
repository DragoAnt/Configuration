using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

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

internal readonly record struct StagedStart(int Functions, int Fallbacks);

internal sealed class FunctionRegistry
{
    private const string BuiltInOwner = "the package";

    private readonly Dictionary<string, FunctionEntry> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Func<string, string> Format, string Owner)> _formats = new(StringComparer.Ordinal)
    {
        ["conn"] = (ForConnectionString, BuiltInOwner),
        ["json"] = (value => JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), BuiltInOwner),
        ["url"] = (Uri.EscapeDataString, BuiltInOwner),
        ["lower"] = (value => value.ToLowerInvariant(), BuiltInOwner),
        ["upper"] = (value => value.ToUpperInvariant(), BuiltInOwner),
    };
    private readonly Dictionary<(Type, string?), ExpressionExtension> _extensions = [];

    private readonly List<FunctionEntry> _stagedFunctions = [];
    private readonly List<FallbackEntry> _stagedFallbacks = [];
    private readonly List<(string Name, Func<string, string> Format, string Owner)> _stagedFormats = [];
    private readonly List<(Type, string?)> _stagedExtensions = [];
    private int _depth;

    public IReadOnlyCollection<ExpressionExtension> Extensions => _extensions.Values;

    public bool TryGet(string name, [MaybeNullWhen(false)] out FunctionEntry entry) =>
        _functions.TryGetValue(name, out entry);

    public bool TryGetFormat(string name, [MaybeNullWhen(false)] out Func<string, string> format)
    {
        format = _formats.GetValueOrDefault(name).Format;
        return format is not null;
    }

    // Names are added only when the outermost scope ends, so one error has all conflicts and nothing is half done.
    public void Scope(Action<StagedStart> register)
    {
        var start = new StagedStart(_stagedFunctions.Count, _stagedFallbacks.Count);
        var formats = _stagedFormats.Count;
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
            Truncate(_stagedFormats, formats);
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

    public void AddFormat(string name, Func<string, string> format, string owner) =>
        _stagedFormats.Add((name, format, owner));

    public IReadOnlyList<string> StagedNames(StagedStart start) =>
        [.. _stagedFunctions.Skip(start.Functions).Select(entry => entry.Name)];

    public void ChangeNames(StagedStart start, Func<string, string> change)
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

    private static string ForConnectionString(string value)
    {
        const string keyword = "k";
        var pair = new StringBuilder();
        DbConnectionStringBuilder.AppendKeyValuePair(pair, keyword, value);
        return pair.ToString(keyword.Length + 1, pair.Length - keyword.Length - 1);
    }

    private void Commit()
    {
        List<string> conflicts = [.. FunctionConflicts(), .. FallbackConflicts(), .. FormatConflicts()];
        if (conflicts.Count > 0)
            throw Errors.NameConflicts(conflicts);
        foreach (var fallback in _stagedFallbacks)
            CheckFallback(fallback);

        foreach (var entry in _stagedFunctions)
            _functions.Add(entry.Name, entry);
        foreach (var fallback in _stagedFallbacks)
            _functions[fallback.Name] = _functions[fallback.Name] with { Fallback = fallback };
        foreach (var (name, format, owner) in _stagedFormats)
            _formats.Add(name, (format, owner));
        _stagedFunctions.Clear();
        _stagedFallbacks.Clear();
        _stagedFormats.Clear();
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

    private IEnumerable<string> FormatConflicts() =>
        from staged in _stagedFormats.GroupBy(format => format.Name, StringComparer.Ordinal)
        let owners = staged.Select(format => format.Owner)
        let all = _formats.TryGetValue(staged.Key, out var added) ? owners.Prepend(added.Owner) : owners
        where all.Skip(1).Any()
        select $"format '{staged.Key}' is used by {string.Join(" and ", all)}";
}
