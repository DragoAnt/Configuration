using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>What the sources of a configuration builder tell about the host before the expressions are added.</summary>
/// <remarks>
/// The sources of the application can have the key <c>environment</c> too, for example from a variable ENVIRONMENT, and the host does not
/// read them. So only the part that the host has added counts, and without a host only what the program gives by itself.
/// </remarks>
internal sealed class FoundHost
{
    // Every host with defaults reads the variables with this prefix, and does it before the sources of the application.
    private const string HostPrefix = "DOTNET_";

    private static readonly string[] Variables = ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT"];

    // SetBasePath and every host write it into the properties of the builder.
    private const string FileProviderKey = "FileProvider";

    private FoundHost(IReadOnlyList<string> environments, string contentRoot) =>
        (EnvironmentNames, ContentRoot) = (environments, contentRoot);

    /// <summary>One name, or two different ones when both variables are set and nothing else decides.</summary>
    public IReadOnlyList<string> EnvironmentNames { get; }

    public string ContentRoot { get; }

    public static FoundHost In(IConfigurationBuilder builder)
    {
        var basePath = BasePathOf(builder);
        var host = basePath is null ? null : HostSourcesOf(builder);
        IConfigurationProvider[] sources = [.. host ?? OwnSourcesOf(ProvidersOf(builder))];

        var environment = Read(sources, HostDefaults.EnvironmentKey);
        string[] fromProcess = environment is null && host is null ? [.. EnvironmentsOfProcess()] : [];
        string[] environments = fromProcess.Length > 0 ? fromProcess : [environment ?? Environments.Production];

        // The host completes a relative path in the same way.
        var root = Read(sources, HostDefaults.ContentRootKey) is { Length: > 0 } path
            ? Path.Combine(AppContext.BaseDirectory, path)
            : basePath ?? Directory.GetCurrentDirectory();
        return new(environments, root);
    }

    /// <summary>The sources that a host of .NET has read, or null when no host made this builder or its sources were removed.</summary>
    private static IEnumerable<IConfigurationProvider>? HostSourcesOf(IConfigurationBuilder builder)
    {
        if (builder is not IConfigurationRoot root)
        {
            return builder.Sources is [ChainedConfigurationSource { ShouldDisposeConfiguration: true } host, ..]
                ? [new ChainedConfigurationProvider(host)]
                : null;
        }

        var providers = root.Providers.ToList();
        var variables = providers.FindIndex(provider => SourceKind.PrefixOf(provider) == HostPrefix);
        if (variables >= 0)
            return providers.TakeWhile((provider, index) => index <= variables || !IsOfApplication(provider));

        // A host without defaults has only the first source of ConfigurationManager and what the program gave it.
        return builder.Sources is [MemoryConfigurationSource { InitialData: null }, ..] ? OwnSourcesOf(providers) : null;
    }

    // The files and all variables are the first sources that a host adds for the application.
    private static bool IsOfApplication(IConfigurationProvider provider) =>
        SourceKind.IsFile(provider) || SourceKind.IsWholeEnvironment(provider);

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

    private static IEnumerable<IConfigurationProvider> OwnSourcesOf(IEnumerable<IConfigurationProvider> providers) =>
        providers.SelectMany(provider => provider switch
        {
            ChainedConfigurationProvider { Configuration: IConfigurationRoot inner } => OwnSourcesOf(inner.Providers),
            ChainedConfigurationProvider or MemoryConfigurationProvider => [provider],
            _ when SourceKind.IsCommandLine(provider) || SourceKind.PrefixOf(provider) is not null => [provider],
            _ => Array.Empty<IConfigurationProvider>(),
        });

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
        .Where(name => name.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase);

    // The type of the provider is in a package that is not referenced; it names the path of a file also when the file does not exist.
    private static string? BasePathOf(IConfigurationBuilder builder) =>
        builder.Properties.TryGetValue(FileProviderKey, out var value) && value is IFileProvider files
            ? Path.GetDirectoryName(files.GetFileInfo("appsettings.json").PhysicalPath)
            : null;
}
