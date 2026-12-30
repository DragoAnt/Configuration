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
    private readonly List<ExpressionException> _errors = [];

    private ExpressionVerifier(IConfiguration configuration)
    {
        if (configuration is not IConfigurationRoot root)
            throw Errors.NotTheRoot();

        var providers = root.Providers.ToList();
        var index = providers.FindLastIndex(provider => provider is ExpressionConfigurationProvider);
        if (index < 0)
            throw Errors.ExpressionsMissing();

        _root = root;
        _expressions = (ExpressionConfigurationProvider)providers[index];
        _laterFromLast = [.. providers.Skip(index + 1).Reverse()];
    }

    public static void Verify(IConfiguration configuration) => new ExpressionVerifier(configuration).Check();

    public static void VerifyAtStart(IConfiguration configuration, Func<ILoggerFactory> loggerFactory)
    {
        var verifier = new ExpressionVerifier(configuration);
        var log = verifier._expressions.Log;
        try
        {
            verifier.Check();
            log.AddSummary();
        }
        finally
        {
            UseHost(log, loggerFactory);
        }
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
        CheckPreset();
        CheckValues();
        CheckReferencedKeys();
        ThrowErrors();
    }

    // Without a preset no value can be read, so a wrong choice ends the check.
    private void CheckPreset()
    {
        if (_expressions.PresetKey is not { } presetKey)
            return;

        if (_root is not IConfigurationBuilder && TryGetLater(presetKey, out var later))
            _errors.Add(Errors.LaterPresetChoice(presetKey, later.Source));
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

        var key = PresetSection.KeyOf(preset.Name, null);
        foreach (var provider in _laterFromLast.Where(provider => PresetSection.Children(provider, key).Count > 0))
            _errors.Add(Errors.LaterPreset(key, new RawValue(null, provider).Source));
    }

    private void CheckValues()
    {
        foreach (var key in _root.GetChildren().Where(section => !PresetSection.Contains(section.Key)).SelectMany(KeysOf))
        {
            try
            {
                CheckValue(key);
            }
            catch (ExpressionException error)
            {
                _errors.Add(error.Keys.Count > 0 ? error : new(error.Message, key));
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

        foreach (var key in _expressions.ReferencedKeys.Order(ConfigurationKeyComparer.Instance))
        {
            if (TryGetLater(key, out var later))
                _errors.Add(Errors.LaterOverride(key, later.Source));
        }

        // A computed key can compute another one; the key that computed the first has the same read.
        var reads = _expressions.ComputedReads;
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
            string.Join(Environment.NewLine, _errors.Select(error => error.Message).Distinct(StringComparer.Ordinal)),
            [.. _errors.SelectMany(error => error.Keys).Distinct(StringComparer.OrdinalIgnoreCase)]);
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
    private static IEnumerable<string> KeysOf(IConfigurationSection section) =>
        section.GetChildren().SelectMany(KeysOf).Prepend(section.Path);
}
