using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>The keys that only the whole environment of the process has; people outside of the application can write their values.</summary>
internal sealed class ForeignKeys
{
    private const string EnvironmentProvider =
        "Microsoft.Extensions.Configuration.EnvironmentVariables.EnvironmentVariablesConfigurationProvider";

    private readonly PresetSection _presets;
    private readonly Dictionary<string, List<string>> _foreign = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _knownTexts = new();

    public ForeignKeys(ExpressionOptions options, IEnumerable<IConfigurationProvider> providers)
    {
        _presets = options.Section.Presets;
        AddOptions(options);
        foreach (var provider in SourcesOf(providers))
            Read(provider);

        foreach (var key in _known)
            MakeKnown(key);
        while (_knownTexts.Count > 0)
        {
            foreach (var key in KeysIn(_knownTexts.Dequeue()))
                MakeKnown(key);
        }
    }

    public bool Contains(string key) => _foreign.ContainsKey(key);

    /// <summary>The foreign keys whose text has an expression, in order.</summary>
    public IEnumerable<string> WithExpressions => _foreign
        .Where(found => found.Value.Exists(TemplateParser.NeedsParsing))
        .Select(found => found.Key)
        .Order(ConfigurationKeyComparer.Instance);

    /// <summary>A quick answer without a look at all keys: only these values can be foreign.</summary>
    public static bool CanHave(string key, object? provider) =>
        !key.Contains(':', StringComparison.Ordinal)
        && (provider is ChainedConfigurationProvider || (provider is IConfigurationProvider source && IsWholeEnvironment(source)));

    private static bool IsWholeEnvironment(IConfigurationProvider provider)
    {
        for (var type = provider.GetType(); type is not null; type = type.BaseType)
        {
            if (type.FullName == EnvironmentProvider)
                return TellsItsPrefix(type) && !HasPrefix($"{provider}");
        }

        return false;
    }

    // Before version 6 the text never has the prefix. Then no key is foreign, because a key with a prefix must be replaced.
    private static bool TellsItsPrefix(Type type) => type.Assembly.GetName().Version is { Major: >= 6 };

    // Only the text tells the prefix without a private member or a package reference, and it can also have an empty one.
    private static bool HasPrefix(string text) =>
        text.Contains(" Prefix: '", StringComparison.Ordinal) && !text.EndsWith(" Prefix: ''", StringComparison.Ordinal);

    private IEnumerable<IConfigurationProvider> SourcesOf(IEnumerable<IConfigurationProvider> providers)
    {
        foreach (var provider in providers)
        {
            if (provider is ExpressionConfigurationProvider expressions)
            {
                AddOptions(expressions.Options);
            }
            else if (provider is ChainedConfigurationProvider { Configuration: IConfigurationRoot inner })
            {
                foreach (var source in SourcesOf(inner.Providers))
                    yield return source;
            }
            else
            {
                yield return provider;
            }
        }
    }

    private void AddOptions(ExpressionOptions options)
    {
        if (options.PresetKey is { } presetKey)
            _known.Add(presetKey);
        Read(options.Defaults);
    }

    private void Read(IConfigurationProvider provider)
    {
        var isEnvironment = IsWholeEnvironment(provider);
        foreach (var key in SourceKeys.Of(provider))
        {
            if (NameCheck.TryGet(provider, key, out var text))
                Add(key, text ?? "", isEnvironment && !key.Contains(':', StringComparison.Ordinal));
        }
    }

    private void Add(string key, string text, bool canBeForeign)
    {
        if (canBeForeign)
        {
            if (!_foreign.TryGetValue(key, out var texts))
                _foreign.Add(key, texts = []);
            texts.Add(text);
            return;
        }

        _known.Add(_presets.Contains(key) && _presets.FindKeyInPreset(key) is { } changed ? changed : key);
        _knownTexts.Enqueue(text);
    }

    private void MakeKnown(string key)
    {
        if (!_foreign.TryGetValue(key, out var texts))
            return;

        _foreign.Remove(key);
        foreach (var text in texts)
            _knownTexts.Enqueue(text);
    }

    private static IEnumerable<string> KeysIn(string text) =>
        TemplateParser.NeedsParsing(text) && TemplateParser.Parse(text).Template is { } template ? KeysIn(template) : [];

    // A key of var() always has a section, so it is never foreign.
    private static IEnumerable<string> KeysIn(Template template)
    {
        foreach (var part in template.Parts.OfType<ExpressionPart>())
        {
            if (part is { Name: Names.Config, Arguments: [{ Value: { HasExpressions: false, Parts: [LiteralPart key] } }] })
                yield return key.Text;

            foreach (var inner in part.Arguments.Append(part.Fallback).OfType<Argument>().SelectMany(argument => KeysIn(argument.Value)))
                yield return inner;
        }
    }
}
