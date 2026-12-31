using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Parsing;
using DragoAnt.Configuration.Expressions.Presets;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Hosting;

internal sealed class ExpressionVerifier
{
    private readonly IConfigurationRoot _root;
    private readonly ExpressionConfigurationProvider _expressions;
    private readonly IConfigurationProvider[] _laterFromLast;
    private readonly ForeignKeys _foreign;
    private readonly string? _section;
    private readonly List<ExpressionException> _errors = [];

    private ExpressionVerifier(IConfiguration configuration, string? section = null)
    {
        _section = section;
        if (configuration is not IConfigurationRoot root)
            throw Errors.NotTheRoot();

        var providers = root.Providers.ToList();
        var index = providers.FindLastIndex(provider => provider is ExpressionConfigurationProvider);
        if (index < 0)
            throw Errors.ExpressionsMissing();

        _root = root;
        _expressions = (ExpressionConfigurationProvider)providers[index];
        _laterFromLast = [.. providers.Skip(index + 1).Reverse()];
        _foreign = new(_expressions.Options, providers);
    }

    public static void Verify(IConfiguration configuration) => new ExpressionVerifier(configuration).Check();

    /// <summary>The same check with its mistakes as a result; with a section only for the values in it.</summary>
    public static IReadOnlyList<ExpressionMistake> Find(IConfigurationRoot root, string? section)
    {
        try
        {
            new ExpressionVerifier(root, section).Check();
            return [];
        }
        catch (ExpressionException error)
        {
            return error.Mistakes;
        }
    }

    public static void VerifyAtStart(IConfiguration configuration, Func<ILoggerFactory> loggerFactory)
    {
        // A configuration without expressions has no log, and its error must be in one too.
        var log = new ResolutionLog(new());
        try
        {
            var verifier = new ExpressionVerifier(configuration);
            log = verifier._expressions.Log;
            verifier.Check();
            log.AddSummary();
        }
        catch (Exception error)
        {
            if (error is ExpressionException failure)
                log.AddFailure(failure);
            UseHost(log, loggerFactory);
            throw;
        }

        UseHost(log, loggerFactory);
    }

    private static void UseHost(ResolutionLog log, Func<ILoggerFactory> loggerFactory)
    {
        try
        {
            log.UseHost(loggerFactory());
        }
        catch (Exception)
        {
            // A logger can read a wrong expression; its error must not replace the complete one.
        }
    }

    private void Check()
    {
        _expressions.CheckIsLast();
        var names = new NameCheck(_expressions.Options, _root.Providers, _foreign);
        _errors.AddRange(names.FindUnknownSettings()
            .Concat(names.FindKeysWithoutPresets())
            .Concat(names.FindPresetNamesWithComma())
            .Concat(names.FindPresetTexts())
            .Where(error => error.Keys.Any(IsChecked)));
        var place = _errors.Count;
        CheckPreset();
        CheckValues();
        CheckReferencedKeys();
        // Both need the reads of all values.
        if (_section is null)
        {
            CheckVariables(names, place);
            TellForeignKeys();
        }

        ThrowErrors();
    }

    private bool IsChecked(string key) => _section is null || SourceKeys.IsIn(_section, key);

    // Every value needs the preset, so what the choice reads counts for each section.
    private Func<string, bool>? Readers => _section is null
        ? null
        : reader => IsChecked(reader) || string.Equals(reader, _expressions.PresetKey, StringComparison.OrdinalIgnoreCase);

    // Only the reads of this check tell which keys an expression computes.
    private void TellForeignKeys()
    {
        var computed = _expressions.Evaluator.ComputedReadsOf(null).Select(read => read.ComputedKey);
        foreach (var key in _foreign.WithExpressions.Except(computed, StringComparer.OrdinalIgnoreCase))
            _expressions.TellForeignKey(key);
    }

    // The settings of another environment can have the expressions, so only a mode that replaces them tells which variables are unused.
    private void CheckVariables(NameCheck names, int place)
    {
        if (!_expressions.ReplacesValues || _expressions.Options.AllowUnusedVars)
            return;

        // A function can read a variable, and only its call tells which one.
        names.AddReads(_expressions.Evaluator.ReferencedKeysOf(null), _expressions.Evaluator.ComputedReadsOf(null));
        if (names.KeyWithComputedName is { } key)
            _expressions.TellUncheckedVariables(key);
        else
            _errors.InsertRange(place, names.FindUnusedVariables());
    }

    // Without a preset no value can be read, so a wrong choice ends the check.
    private void CheckPreset()
    {
        if (_expressions.PresetKey is not { } presetKey)
            return;

        if (_root is not IConfigurationBuilder && TryGetLater(presetKey, out var later))
            _errors.Add(Errors.LaterPresetChoice(presetKey, later.Source));
        // With ConfigurationBuilder the choice cannot see the later sources.
        if (_root is not IConfigurationBuilder)
        {
            _errors.AddRange(_laterFromLast
                .Where(provider => PresetSection.Children(provider, presetKey).Count > 0)
                .Select(provider => Errors.PresetChoiceWithKeys(presetKey, new RawValue(null, provider).Source)));
        }

        try
        {
            CheckLaterPreset(_expressions.ChoosePreset());
        }
        catch (ExpressionException error)
        {
            _errors.Add(error);
            ThrowErrors();
        }
    }

    private void CheckLaterPreset(ChosenPreset? preset)
    {
        if (preset is null)
            return;

        var key = _expressions.Presets.KeyOf(preset.Name, null);
        var checkedKey = _expressions.Presets.KeyOf(preset.Name, _section);
        foreach (var provider in _laterFromLast.Where(HasValues))
            _errors.Add(Errors.LaterPreset(key, new RawValue(null, provider).Source));

        bool HasValues(IConfigurationProvider provider) =>
            PresetSection.Children(provider, checkedKey).Count > 0 || (_section is not null && provider.TryGet(checkedKey, out _));
    }

    private void CheckValues()
    {
        foreach (var key in Keys().Where(key => !_foreign.Contains(key)))
        {
            try
            {
                CheckValue(key);
            }
            catch (ExpressionException error)
            {
                _errors.Add(new([.. error.Details.Select(mistake => mistake.For(key))]));
            }
        }
    }

    private void CheckValue(string key)
    {
        if (!TryGetLater(key, out var later))
            _ = _root[key];
        else if (later.Text is { } text && TemplateParser.NeedsParsing(text))
            throw Errors.ExpressionInLaterSource(key, later.Source);
    }

    // ConfigurationManager reads the later value; with ConfigurationBuilder config() cannot see it.
    private void CheckReferencedKeys()
    {
        if (_root is IConfigurationBuilder)
            return;

        foreach (var key in _expressions.Evaluator.ReferencedKeysOf(Readers).Order(ConfigurationKeyComparer.Instance))
        {
            if (TryGetLater(key, out var later))
                _errors.Add(Errors.LaterOverride(key, later.Source));
        }

        // A computed key can compute another one; the key that computed the first has the same read.
        var reads = _expressions.Evaluator.ComputedReadsOf(Readers);
        var computed = new HashSet<string>(reads.Select(read => read.ComputedKey), StringComparer.OrdinalIgnoreCase);
        foreach (var read in reads.Where(read => !computed.Contains(read.Key)).OrderBy(read => read.Key, ConfigurationKeyComparer.Instance))
        {
            if (TryGetLater(read.ComputedKey, out var later))
                _errors.Add(Errors.ComputedLaterOverride(new(read.Key, later.Source, read.Expression)));
        }
    }

    private void ThrowErrors()
    {
        if (_errors.Count == 0)
            return;

        throw new ExpressionException(
        [
            .. _errors.SelectMany(error => error.Details)
                .GroupBy(mistake => mistake.Message, StringComparer.Ordinal)
                .Select(same => same.First()),
        ]);
    }

    private bool TryGetLater(string key, out RawValue value)
    {
        foreach (var provider in _laterFromLast)
        {
            if (provider.TryGet(key, out var text))
            {
                value = new(text, provider);
                return true;
            }
        }

        value = default;
        return false;
    }

    // AsEnumerable reads each value on its way, so it would stop at the first error.
    private IEnumerable<string> Keys() =>
        SourceKeys.Walk(_section is null ? OutsideOfPresets(_root) : SectionOutsideOfPresets(_section), OutsideOfPresets)
            .Select(section => section.Path);

    private IEnumerable<IConfigurationSection> SectionOutsideOfPresets(string section) =>
        _expressions.Presets.Contains(section) ? [] : [_root.GetSection(section)];

    private IEnumerable<IConfigurationSection> OutsideOfPresets(IConfiguration parent) =>
        parent.GetChildren().Where(section => !_expressions.Presets.Contains(section.Path));
}
