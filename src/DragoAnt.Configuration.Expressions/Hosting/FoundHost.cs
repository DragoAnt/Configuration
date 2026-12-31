using DragoAnt.Configuration.Expressions.Evaluation;
using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>What the sources of a configuration builder tell about the host before the expressions are added.</summary>
/// <remarks>
/// Only the sources of a host with defaults that nobody has changed give its environment for certain, and so does a builder that no host
/// has made. In every other case all signs count, and the host can still have another environment.
/// </remarks>
internal sealed class FoundHost
{
    // SetBasePath and every host write it into the properties of the builder.
    private const string FileProviderKey = "FileProvider";

    private static readonly string[] Variables = ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT"];

    private FoundHost(EnvironmentNames environments, string? contentRoot) =>
        (EnvironmentNames, ContentRoot) = (environments, contentRoot);

    public EnvironmentNames EnvironmentNames { get; }

    /// <summary>Null when there is no host, no base path and no current folder.</summary>
    public string? ContentRoot { get; }

    public static FoundHost In(IConfigurationBuilder builder, Func<string> readCurrentFolder)
    {
        IConfigurationProvider[] all = [.. Flatten(ProvidersOf(builder))];
        IConfigurationProvider[] own = [.. all.Where(IsOwn)];
        var host = HostSourcesOf(builder);
        var environments = host is null
            ? SignsIn(all, own, canHaveHost: builder.Properties.ContainsKey(FileProviderKey))
            : new() { Found = [EnvironmentOf(host)] };

        // The host completes a relative path in the same way.
        var root = Read(host ?? own, HostDefaults.ContentRootKey) is { Length: > 0 } path
            ? Path.Combine(AppContext.BaseDirectory, path)
            : BasePathOf(builder) ?? CurrentFolder(readCurrentFolder);
        return new(environments, root);
    }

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

    /// <summary>The sources from which a host with defaults has read its environment, or null when this is not certain.</summary>
    private static IConfigurationProvider[]? HostSourcesOf(IConfigurationBuilder builder)
    {
        if (builder is not IConfigurationRoot root)
        {
            return builder.Sources.OfType<ChainedConfigurationSource>().Where(source => source.ShouldDisposeConfiguration)
                .Select(source => new IConfigurationProvider[] { new ChainedConfigurationProvider(source) })
                .FirstOrDefault(HasDefaults);
        }

        // ConfigurationManager begins with an empty source in memory, so a source before it was inserted later.
        var providers = root.Providers.Skip(builder.Sources.TakeWhile(source => source is not MemoryConfigurationSource { InitialData: null }).Count())
            .ToArray();

        // The host reads its environment, then adds appsettings.json and the file of this environment: so the name of the file proves it.
        var readings = Enumerable.Range(0, providers.Length)
            .Where(index => SourceKind.IsFile(providers[index], "appsettings.json"))
            .Select(index => providers.Take(index).ToArray())
            .Where(before => HasDefaults(before)
                && providers.ElementAtOrDefault(before.Length + 1) is { } next
                && SourceKind.IsFile(next, $"appsettings.{EnvironmentOf(before)}.json"))
            .ToList();
        return readings.Select(EnvironmentOf).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? readings[0] : null;
    }

    // A host with defaults always has a content root before it adds a file; a program that adds the same variables does not set it.
    private static bool HasDefaults(IConfigurationProvider[] sources) =>
        Read(sources, HostDefaults.ContentRootKey) is not null
        && Flatten(sources).Any(provider => SourceKind.PrefixOf(provider) is "DOTNET_" or "ASPNETCORE_" || SourceKind.HidesPrefix(provider));

    private static string EnvironmentOf(IConfigurationProvider[] host) => Read(host, HostDefaults.EnvironmentKey) ?? Environments.Production;

    private static IEnumerable<IConfigurationProvider> ProvidersOf(IConfigurationBuilder builder) =>
        builder is IConfigurationRoot root ? root.Providers : builder.Sources.Select(ReadAside).OfType<IConfigurationProvider>();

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
    private static string? BasePathOf(IConfigurationBuilder builder) =>
        builder.Properties.TryGetValue(FileProviderKey, out var value) && value is IFileProvider files
            ? Path.GetDirectoryName(files.GetFileInfo("appsettings.json").PhysicalPath)
            : null;
}
