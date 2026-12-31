using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The call on the configuration builder finds the same environment and the same content root as the host.</summary>
[Collection(HostVariables.Name)]
public abstract class FoundHostTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly HostVariables _variables = new();

    /// <summary>DOTNET_ENVIRONMENT, ASPNETCORE_ENVIRONMENT, ENVIRONMENT, --environment, and the environment set in code.</summary>
    public static TheoryData<string?, string?, string?, string?, string?> Cases => new()
    {
        { null, null, null, null, null },
        { "Development", null, null, null, null },
        { null, "Development", null, null, null },
        { "Staging", "Development", null, null, null },
        { "Development", "Staging", null, null, null },
        { null, null, "Development", null, null },
        { "Development", null, "Production", null, null },
        { null, null, null, "Development", null },
        { "Development", "Development", null, "Production", null },
        { "Production", "Production", "Production", "Development", null },
        { "Production", "Staging", null, null, "Development" },
        { "Development", "Development", "Development", null, "Staging" },
        { null, null, null, null, "Development" },
        { "Development", null, null, "Development", "Production" },
        { null, null, "Production", "Production", "Development" },
    };

    public void Dispose()
    {
        _variables.Dispose();
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void It_agrees_with_the_host(string? dotnet, string? aspNetCore, string? plain, string? argument, string? setting)
    {
        _variables.Set(dotnet, aspNetCore, plain);
        File.WriteAllText(Path.Combine(_temp.Path, "appsettings.json"), """{"environment":"Development","contentRoot":"x","Db":"~{root}"}""");
        ExpressionConfigurationSource? source = null;

        using var host = Build(Arguments(argument), setting, _temp.Path, configuration =>
        {
            AddRoot(configuration);
            source = SourceOf(configuration);
        });

        var environment = host.Services.GetRequiredService<IHostEnvironment>();
        source!.Settings.EnvironmentName.Should().Be(environment.EnvironmentName);
        FullPath(source.Options.ContentRoot).Should().Be(FullPath(environment.ContentRootPath)).And.Be(FullPath(_temp.Path));
        var read = () => ConfigurationOf(host)["Db"];
        if (environment.IsDevelopment())
            FullPath(read()).Should().Be(FullPath(_temp.Path));
        else
            read.Should().Throw<ExpressionException>().Which.Message.Should().Contain($"in the environment '{environment.EnvironmentName}'");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("--contentRoot=.")]
    public void It_finds_a_content_root_that_nobody_set_as_an_absolute_path(string? argument)
    {
        Directory.SetCurrentDirectory(_temp.Path);
        ExpressionConfigurationSource? source = null;

        using var host = Build(argument is null ? [] : [argument], null, null, configuration =>
        {
            AddRoot(configuration);
            source = SourceOf(configuration);
        });

        var expected = host.Services.GetRequiredService<IHostEnvironment>().ContentRootPath;
        FullPath(source!.Options.ContentRoot).Should().Be(FullPath(expected));
        Path.IsPathFullyQualified(source.Options.ContentRoot!).Should().BeTrue();
    }

    // A Windows service starts there, and .NET then writes no content root into the configuration.
    [Theory]
    [InlineData("Development", CallResult.Replaced)]
    [InlineData("Production", "not-local: Production")]
    public void It_works_in_the_system_folder(string environment, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has this folder.");
        Directory.SetCurrentDirectory(Environment.SystemDirectory);
        var result = "";

        using var host = Build(Arguments(environment), null, null, configuration => result = CallResult.Of(configuration));

        result.Should().Be(expected);
    }

    [Fact]
    public void The_branch_is_read_without_a_content_root()
    {
        using var git = new TestRepository();
        Directory.SetCurrentDirectory(git.InitWithCommit());

        using var host = Build(Arguments("Development"), null, null, configuration => configuration
            .AddInMemoryCollection([new("Db", "retail-~{branch}")])
            .AddExpressions(o => o.AddExtension<GitExtension>()));

        ConfigurationOf(host)["Db"].Should().Be("retail-main");
        Directory.SetCurrentDirectory(_temp.Path);
    }

    [Fact]
    public void The_check_after_Build_finds_all_mistakes_also_with_a_later_source()
    {
        using var host = Build(Arguments("Production"), null, _temp.Path, configuration =>
        {
            configuration.AddInMemoryCollection([new("A", "~{root}"), new("B", "~{root}"), new("C", "~{root}")]);
            AddRoot(configuration);
            configuration.AddInMemoryCollection([new("A", "plain"), new("D", "~{root}")]);
        });

        var verify = ConfigurationOf(host).VerifyExpressions;

        var error = verify.Should().Throw<ExpressionException>().Which;
        error.Mistakes.Select(mistake => (mistake.Key, mistake.Code)).Should()
            .BeEquivalentTo([("B", "not-local"), ("C", "not-local"), ("D", "later-source")]);
    }

    [Fact]
    public void The_check_after_Build_accepts_a_later_plain_value()
    {
        using var host = Build(Arguments("Development"), null, _temp.Path, configuration =>
        {
            configuration.AddInMemoryCollection([new("A", "~{root}"), new("B", "~{root}")]);
            AddRoot(configuration);
            configuration.AddInMemoryCollection([new("A", "plain")]);
        });

        ConfigurationOf(host).VerifyExpressions();

        ConfigurationOf(host)["A"].Should().Be("plain");
    }

    protected abstract IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure);

    private static string[] Arguments(string? environment) =>
        ["--hostBuilder:reloadConfigOnChange=false", .. environment is null ? Array.Empty<string>() : [$"--environment={environment}"]];

    private static void AddRoot(IConfigurationBuilder configuration) =>
        configuration.AddExpressions(o => o.AddFunc("root", ctx => ctx.ContentRoot));

    private static ExpressionConfigurationSource SourceOf(IConfigurationBuilder configuration) =>
        configuration.Sources.OfType<ExpressionConfigurationSource>().Single();

    private static IConfiguration ConfigurationOf(IHost host) => host.Services.GetRequiredService<IConfiguration>();

    private static string FullPath(string? path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path!));
}

public sealed class FoundApplicationHostTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
        });
        configure(builder.Configuration);
        return builder.Build();
    }
}

/// <summary>A program can give the host a configuration that already has the variables of a host and files.</summary>
public sealed class FoundConfiguredHostTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        using var temp = new TempFolder();
        var file = Path.Combine(temp.Path, "hostsettings.json");
        File.WriteAllText(file, """{"environment":"Staging"}""");
        var configuration = new ConfigurationManager();
        configuration.AddEnvironmentVariables("DOTNET_").AddJsonFile(file);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            EnvironmentName = environment,
            ContentRootPath = contentRoot,
            Configuration = configuration,
        });
        configure(builder.Configuration);
        return builder.Build();
    }
}

public sealed class FoundDefaultHostTests : FoundHostTests
{
    protected override IHost Build(string[] args, string? environment, string? contentRoot, Action<IConfigurationBuilder> configure)
    {
        var builder = Host.CreateDefaultBuilder(args);
        if (environment is not null)
            builder.UseEnvironment(environment);
        if (contentRoot is not null)
            builder.UseContentRoot(contentRoot);
        return builder.ConfigureAppConfiguration(configure).Build();
    }
}
