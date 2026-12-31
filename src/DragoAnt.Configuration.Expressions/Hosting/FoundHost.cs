using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>What the sources of a configuration builder tell about the host when the expressions are added.</summary>
/// <remarks>
/// Only the sources from which a host has read its environment give it for certain, and so does a builder that has no sign of a host.
/// In every other case all signs count, and the host can still have another environment.
/// </remarks>
internal sealed class FoundHost
{
    // SetBasePath and every host write it into the properties of the builder.
    private const string FileProviderKey = "FileProvider";

    private static readonly string[] Variables = ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT"];

    private readonly IConfigurationBuilder _builder;
    private readonly IConfigurationSource[] _sources;
    private readonly bool _isInSystemFolder;

    private FoundHost(IConfigurationBuilder builder, Func<string> readCurrentFolder)
    {
        var folder = CurrentFolder(readCurrentFolder);
        _builder = builder;
        _sources = [.. builder.Sources.Select(source => source is RememberingSource remembering ? remembering.Source : source)];
        _isInSystemFolder = string.Equals(folder, Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase);

        IConfigurationProvider[] all = [.. Flatten(Providers())];
        IConfigurationProvider[] own = [.. all.Where(IsOwn)];
        var host = HostSources();
        EnvironmentNames = host is null ? SignsIn(all, own, CanHaveHost(own)) : new() { Found = [EnvironmentOf(host)] };

        // The host completes a relative path in the same way.
        ContentRoot = Read(host ?? own, HostDefaults.ContentRootKey) is { Length: > 0 } path
            ? Path.Combine(AppContext.BaseDirectory, path)
            : BasePath() ?? folder;
    }

    public EnvironmentNames EnvironmentNames { get; }

    /// <summary>Null when there is no host, no base path and no current folder.</summary>
    public string? ContentRoot { get; }

    public static FoundHost In(IConfigurationBuilder builder, Func<string> readCurrentFolder) => new(builder, readCurrentFolder);

    private static EnvironmentNames SignsIn(IConfigurationProvider[] all, IConfigurationProvider[] own, bool canHaveHost)
    {
        // Without a host the last source wins, as in every read; with one nobody knows which of them it has read.
        IEnumerable<string?> inSources = canHaveHost ? own.Select(EnvironmentIn) : [Read(own, HostDefaults.EnvironmentKey)];
        string[] signs = [.. inSources.OfType<string>(), .. EnvironmentsOfProcess()];
        return new()
        {
            Found =
            [
                .. (signs.Length > 0 ? signs : [Environments.Production])
                    .Concat(all.Where(SourceKind.HidesPrefix).Select(EnvironmentIn).OfType<string>())
                    .Distinct(StringComparer.OrdinalIgnoreCase),
            ],
            IsCertain = !canHaveHost,
        };
    }

    // In ConfigureHostConfiguration there is no base path yet, and the host reads files and later sources that are not known here.
    private bool CanHaveHost(IConfigurationProvider[] own) =>
        _builder.Properties.ContainsKey(FileProviderKey)
        || (_builder is not IConfigurationRoot && _sources.FirstOrDefault() is MemoryConfigurationSource { InitialData: null })
        || Read(own, HostDefaults.ContentRootKey) is not null
        || own.Any(HasPrefixOfHost);

    /// <summary>The sources from which the host has read its environment, or null when this is not certain.</summary>
    private IConfigurationProvider[]? HostSources()
    {
        if (_builder is not IConfigurationRoot root)
        {
            if (_sources.FirstOrDefault() is ChainedConfigurationSource first && IsOfOlderHost(first))
                return [new ChainedConfigurationProvider(first)];

            return _sources.OfType<ChainedConfigurationSource>().Where(source => source.ShouldDisposeConfiguration)
                .Select(source => new IConfigurationProvider[] { new ChainedConfigurationProvider(source) })
                .FirstOrDefault(HasDefaults);
        }

        // ConfigurationManager begins with an empty source in memory, so a source before it was inserted later.
        var providers = root.Providers.Skip(_sources.TakeWhile(source => source is not MemoryConfigurationSource { InitialData: null }).Count())
            .ToArray();

        // The host reads its environment, then adds appsettings.json and the file of this environment: so the name of the file proves it.
        var readings = Enumerable.Range(0, providers.Length)
            .Where(index => SourceKind.IsFile(providers[index], "appsettings.json"))
            .Select(index => providers.Take(index).ToArray())
            .ToList();
        return readings.Count > 0
            && Proves(readings[0])
            && readings.Where(Proves).Select(EnvironmentOf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1
                ? readings[0]
                : null;

        bool Proves(IConfigurationProvider[] before) =>
            HasDefaults(before)
            && providers.ElementAtOrDefault(before.Length + 1) is { } next
            && SourceKind.IsFile(next, $"appsettings.{EnvironmentOf(before)}.json");
    }

    // HostBuilder and WebHostBuilder give their own configuration first; it begins with an empty source, or with the variables of ASP.NET Core.
    private bool IsOfOlderHost(ChainedConfigurationSource first) =>
        _builder.Properties.ContainsKey(FileProviderKey)
        && first is { ShouldDisposeConfiguration: true, Configuration: IConfigurationRoot inner }
        && inner.Providers.FirstOrDefault() is { } start
        && (start is MemoryConfigurationProvider memory ? !memory.Any() : SourceKind.PrefixOf(start) == "ASPNETCORE_");

    // Only the content root tells such a host from an empty one with the same variables; in the system folder of Windows .NET writes none.
    private bool HasDefaults(IConfigurationProvider[] sources) =>
        (_isInSystemFolder || Read(sources, HostDefaults.ContentRootKey) is not null)
        && Flatten(sources).Any(provider => HasPrefixOfHost(provider) || SourceKind.HidesPrefix(provider));

    private static bool HasPrefixOfHost(IConfigurationProvider provider) => SourceKind.PrefixOf(provider) is "DOTNET_" or "ASPNETCORE_";

    private static string EnvironmentOf(IConfigurationProvider[] host) => Read(host, HostDefaults.EnvironmentKey) ?? Environments.Production;

    private IEnumerable<IConfigurationProvider> Providers() =>
        _builder is IConfigurationRoot root ? root.Providers : _sources.Select(ReadAside).OfType<IConfigurationProvider>();

    // ConfigurationBuilder has no values before Build, and a source of the application can be slow, throw or watch a file.
    private static IConfigurationProvider? ReadAside(IConfigurationSource source)
    {
        if (source is ChainedConfigurationSource chained)
            return new ChainedConfigurationProvider(chained);
        if (!SourceKind.IsHarmless(source))
            return null;

        var provider = source.Build(new ConfigurationBuilder());
        provider.Load();
        return provider;
    }

    private static IEnumerable<IConfigurationProvider> Flatten(IEnumerable<IConfigurationProvider> providers) =>
        providers.SelectMany(provider => provider is ChainedConfigurationProvider { Configuration: IConfigurationRoot inner }
            ? Flatten(inner.Providers)
            : [provider]);

    // Not a file, and not a chained section, because it can come from a file.
    private static bool IsOwn(IConfigurationProvider provider) =>
        provider is MemoryConfigurationProvider || SourceKind.IsCommandLine(provider) || SourceKind.PrefixOf(provider) is not null;

    private static string? EnvironmentIn(IConfigurationProvider provider) => Read([provider], HostDefaults.EnvironmentKey);

    private static string? Read(IConfigurationProvider[] sources, string key)
    {
        for (var index = sources.Length - 1; index >= 0; index--)
        {
            if (sources[index].TryGet(key, out var value))
                return value;
        }

        return null;
    }

    private static IEnumerable<string> EnvironmentsOfProcess() => Variables
        .Select(Environment.GetEnvironmentVariable)
        .OfType<string>()
        .Where(name => name.Length > 0);

    // Linux can delete the current folder of a running program; only a value that needs the folder may fail then.
    private static string? CurrentFolder(Func<string> read)
    {
        try
        {
            return read();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The type of the provider is in a package that is not referenced; it names the path of a file also when the file does not exist.
    private string? BasePath() =>
        _builder.Properties.TryGetValue(FileProviderKey, out var value) && value is IFileProvider files
            ? Path.GetDirectoryName(files.GetFileInfo("appsettings.json").PhysicalPath)
            : null;
}
