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
    Func<ExpressionContext, IReadOnlyList<string>, string?> Invoke);

internal sealed class FunctionRegistry
{
    private const string BuiltInOwner = "the package";

    private readonly Dictionary<string, FunctionEntry> _functions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Func<string, string> Format, string Owner)> _formats = new(StringComparer.Ordinal)
    {
        ["conn"] = (ForConnectionString, BuiltInOwner),
        ["json"] = (value => JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString(), BuiltInOwner),
        ["url"] = (Uri.EscapeDataString, BuiltInOwner),
    };
    private readonly Dictionary<(Type, string?), ExpressionExtension> _extensions = [];

    private readonly List<FunctionEntry> _stagedFunctions = [];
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
    public void Scope(Action<int> register)
    {
        var functions = _stagedFunctions.Count;
        var formats = _stagedFormats.Count;
        var extensions = _stagedExtensions.Count;
        _depth++;
        try
        {
            register(functions);
            if (_depth == 1)
                Commit();
        }
        catch
        {
            foreach (var key in _stagedExtensions.Skip(extensions))
                _extensions.Remove(key);
            Truncate(_stagedExtensions, extensions);
            Truncate(_stagedFunctions, functions);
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

    public void AddFormat(string name, Func<string, string> format, string owner) =>
        _stagedFormats.Add((name, format, owner));

    public IReadOnlyList<string> StagedNames(int start) => [.. _stagedFunctions.Skip(start).Select(entry => entry.Name)];

    public void Change(int start, Func<FunctionEntry, FunctionEntry> change)
    {
        for (var index = start; index < _stagedFunctions.Count; index++)
            _stagedFunctions[index] = change(_stagedFunctions[index]);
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
        List<string> conflicts = [.. FunctionConflicts(), .. FormatConflicts()];
        if (conflicts.Count > 0)
            throw Errors.NameConflicts(conflicts);

        foreach (var entry in _stagedFunctions)
            _functions.Add(entry.Name, entry);
        foreach (var (name, format, owner) in _stagedFormats)
            _formats.Add(name, (format, owner));
        _stagedFunctions.Clear();
        _stagedFormats.Clear();
    }

    private IEnumerable<string> FunctionConflicts() =>
        from staged in _stagedFunctions.GroupBy(entry => entry.Name, StringComparer.Ordinal)
        let all = _functions.TryGetValue(staged.Key, out var added) ? staged.Prepend(added) : staged
        where all.Skip(1).Any()
        select $"'{staged.Key}' is used by {string.Join(" and ", all.Select(entry => entry.Owner))}";

    private IEnumerable<string> FormatConflicts() =>
        from staged in _stagedFormats.GroupBy(format => format.Name, StringComparer.Ordinal)
        let owners = staged.Select(format => format.Owner)
        let all = _formats.TryGetValue(staged.Key, out var added) ? owners.Prepend(added.Owner) : owners
        where all.Skip(1).Any()
        select $"format '{staged.Key}' is used by {string.Join(" and ", all)}";
}
