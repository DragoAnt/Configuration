using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Hosting;
using DragoAnt.Configuration.Expressions.Registration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Primitives;

namespace DragoAnt.Configuration.Expressions.Provider;

/// <summary>Tells for each read if a value is foreign; the keys are looked for again only after a source has changed.</summary>
internal sealed class ForeignValues(ExpressionOptions options, Func<IEnumerable<IConfigurationProvider>> providers)
{
    private Found? _last;
    private int _version;

    public void Forget() => Interlocked.Increment(ref _version);

    public bool Has(string key, RawValue raw) => ForeignKeys.CanHave(key, raw.Provider) && Keys().Contains(key);

    private ForeignKeys Keys()
    {
        var version = Volatile.Read(ref _version);
        var section = options.Section;
        IConfigurationProvider[] sources = [.. providers()];
        if (Volatile.Read(ref _last) is { } last && last.IsFor(section, version, sources))
            return last.Keys;

        // The tokens come before the keys, so a change during the search is seen by the next read.
        IChangeToken[] tokens = [.. sources.Select(source => source.GetReloadToken())];
        var keys = new ForeignKeys(options, sources);
        Volatile.Write(ref _last, new(section, keys, version, sources, tokens));
        return keys;
    }

    private sealed record Found(
        PackageSection Section,
        ForeignKeys Keys,
        int Version,
        IConfigurationProvider[] Sources,
        IChangeToken[] Tokens)
    {
        // Each call that adds expressions makes a new section, so it also stands for the other options.
        public bool IsFor(PackageSection section, int version, IConfigurationProvider[] sources) =>
            Section == section
            && Version == version
            && Sources.SequenceEqual(sources)
            && !Tokens.Any(token => token.HasChanged);
    }
}
