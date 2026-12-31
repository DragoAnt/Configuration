using DragoAnt.Configuration.Expressions.Provider;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>AddExpressions without a mode as the first call, in a program without a host.</summary>
[Collection(HostVariables.Name)]
public sealed class FirstCallTests : IDisposable
{
    private readonly HostVariables _variables = new();

    public void Dispose() => _variables.Dispose();

    [Theory]
    [InlineData(null, null, "Production")]
    [InlineData("Development", null, "Development")]
    [InlineData(null, "Development", "Development")]
    [InlineData("Development", "development", "Development")]
    [InlineData("Development", "Staging", "Staging")]
    [InlineData("Staging", "Development", "Staging")]
    [InlineData("Test", "Staging", "Test")]
    public void The_variables_choose_the_environment_and_the_stricter_one_wins(string? dotnet, string? aspNetCore, string expected)
    {
        foreach (var builder in Builders())
        {
            _variables.Set(dotnet, aspNetCore, plain: "Development");
            builder.AddEnvironmentVariables().AddInMemoryCollection([new("Db", "~{stand}")]);

            Add(builder);

            SourceOf(builder).Settings.EnvironmentName.Should().Be(expected);
            var root = builder.Build();
            if (expected == "Development")
                root["Db"].Should().Be("abc-50");
            else
                Fail(root).Message.Should().Contain($"in the environment '{expected}'");
        }
    }

    [Fact]
    public void Both_variables_must_be_local_also_after_a_later_call()
    {
        _variables.Set("Test", "Staging");
        foreach (var builder in Builders())
        {
            builder.AddInMemoryCollection([new("Db", "~{stand}")]);
            Add(builder);

            builder.AddExpressions(o => o.LocalEnvironments.Add("Test"));
            Fail(builder.Build()).Message.Should().Contain("in the environment 'Staging'");

            builder.AddExpressions(o => o.LocalEnvironments.Add("Staging"));
            builder.Build()["Db"].Should().Be("abc-50");
        }
    }

    [Theory]
    [InlineData("memory")]
    [InlineData("command line")]
    [InlineData("prefix")]
    [InlineData("chain")]
    [InlineData("chain of a host")]
    public void The_key_of_the_configuration_wins_over_the_variables(string kind)
    {
        foreach (var builder in Builders())
        {
            _variables.Set("Development", "Development", plain: "Development");
            using var variable = new ProcessVariable("CONTOSO_ENVIRONMENT", "Staging");
            KeyValuePair<string, string?>[] values = [new("environment", "Staging")];
            _ = kind switch
            {
                "memory" => builder.AddInMemoryCollection(values),
                "command line" => builder.AddCommandLine(["--environment", "Staging"]),
                "prefix" => builder.AddEnvironmentVariables("CONTOSO_"),
                "chain" => builder.AddConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).AddEnvironmentVariables().Build()),
                _ => builder.AddConfiguration(Host.CreateApplicationBuilder(["--environment=Staging"]).Configuration),
            };
            builder.AddEnvironmentVariables();

            Add(builder);

            SourceOf(builder).Settings.EnvironmentName.Should().Be("Staging");
        }
    }

    [Fact]
    public void A_file_does_not_choose_the_environment()
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(temp.Path, "contoso.json"), """{"environment":"Development"}""");
        foreach (var builder in Builders())
        {
            builder.AddJsonFile(Path.Combine(temp.Path, "contoso.json"));

            Add(builder);

            SourceOf(builder).Settings.EnvironmentName.Should().Be("Production");
        }
    }

    [Fact]
    public void An_empty_host_reads_no_variable_and_so_does_the_call()
    {
        _variables.Set("Development", "Development");
        var builder = Host.CreateEmptyApplicationBuilder(null);

        Add(builder.Configuration);

        SourceOf(builder.Configuration).Settings.EnvironmentName.Should().Be(builder.Environment.EnvironmentName).And.Be("Production");
    }

    [Fact]
    public void An_older_host_without_defaults_reads_no_variable_and_so_does_the_call()
    {
        _variables.Set("Development", "Development");
        string? expected = null;
        string? actual = null;

        using var host = new HostBuilder()
            .ConfigureAppConfiguration((context, configuration) =>
            {
                Add(configuration);
                (expected, actual) = (context.HostingEnvironment.EnvironmentName, SourceOf(configuration).Settings.EnvironmentName);
            })
            .Build();

        actual.Should().Be(expected).And.Be("Production");
    }

    [Fact]
    public void The_variables_count_when_an_application_has_removed_the_sources_of_its_host()
    {
        _variables.Set("Development", null);
        var builder = Host.CreateApplicationBuilder([]);
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddEnvironmentVariables();

        Add(builder.Configuration);

        SourceOf(builder.Configuration).Settings.EnvironmentName.Should().Be(builder.Environment.EnvironmentName).And.Be("Development");
        PathOf(builder.Configuration).Should().Be(Path.TrimEndingDirectorySeparator(builder.Environment.ContentRootPath));
    }

    [Fact]
    public void The_content_root_is_the_key_then_the_base_path_then_the_current_folder()
    {
        using var temp = new TempFolder();
        using var other = new TempFolder();
        foreach (var hasManager in new[] { true, false })
        {
            Directory.SetCurrentDirectory(temp.Path);
            var current = Directory.GetCurrentDirectory();
            var plain = Create(hasManager);
            var based = Create(hasManager).SetBasePath(other.Path);
            var keyed = Create(hasManager).SetBasePath(other.Path).AddInMemoryCollection([new("contentRoot", temp.Path)]);

            PathOf(Add(plain)).Should().Be(current);
            PathOf(Add(based)).Should().Be(other.Path);
            PathOf(Add(keyed)).Should().Be(temp.Path);
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        }
    }

    [Fact]
    public void The_branch_is_read_in_a_console_program()
    {
        using var git = new TestRepository();
        _variables.Set("Development", null);
        Directory.SetCurrentDirectory(git.InitWithCommit());
        try
        {
            foreach (var builder in Builders())
            {
                var root = builder.AddInMemoryCollection([new("Db", "~{branch}")]).AddExpressions(o => o.AddExtension<GitExtension>()).Build();

                root.VerifyExpressions();

                root["Db"].Should().Be("main");
            }
        }
        finally
        {
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        }
    }

    [Fact]
    public void The_content_root_of_the_user_wins()
    {
        foreach (var builder in Builders())
        {
            builder.AddExpressions(o => o.ContentRoot = "contoso");

            SourceOf(builder).Options.ContentRoot.Should().Be("contoso");
        }
    }

    [Fact]
    public void A_call_that_throws_changes_nothing()
    {
        foreach (var builder in Builders())
        {
            IConfigurationSource[] before = [.. builder.Sources];

            builder.Invoking(it => it.AddExpressions(_ => throw new TimeoutException())).Should().Throw<TimeoutException>();

            builder.Sources.Should().Equal(before);
        }
    }

    [Fact]
    public void A_source_of_the_application_is_not_built_or_read_to_find_the_environment()
    {
        var source = new TestSource("environment", "Development");
        var builder = new ConfigurationBuilder().Add(source).Add(new BrokenSource());

        builder.Invoking(Add).Should().NotThrow();
        source.Loads.Should().Be(0);
        builder.Sources.RemoveAt(1);
        builder.Build();
        source.Loads.Should().Be(1);

        var other = new TestSource("environment", "Development");
        var manager = new ConfigurationManager();
        ((IConfigurationBuilder)manager).Add(other);
        Add(manager);

        SourceOf(manager).Settings.EnvironmentName.Should().Be("Production");
        (other.Loads, other.Reads).Should().Be((1, 0));
    }

    [Fact]
    public void Warnings_wait_until_there_is_a_log()
    {
        _variables.Set("Development", null);
        var log = new RecordingLoggerProvider();
        var manager = new ConfigurationManager();
        manager.AddInMemoryCollection([new("Db", "~{fail}")]);
        manager.AddExpressions(o => o.AddFunc("fail", _ => throw new InvalidDataException()).AddFallback("fail", _ => "dev"));
        manager["Db"].Should().Be("dev");

        manager.AddExpressions(o => o.LoggerFactory = log.CreateFactory());
        manager["Db"].Should().Be("dev");

        log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Which.Text.Should().StartWith("Db: ");
    }

    private static IConfigurationBuilder[] Builders() => [Create(true), Create(false)];

    private static IConfigurationBuilder Create(bool hasManager) => hasManager ? new ConfigurationManager() : new ConfigurationBuilder();

    private static IConfigurationBuilder Add(IConfigurationBuilder builder) =>
        builder.AddExpressions(o => o.AddFunc("stand", _ => "abc-50"));

    private static ExpressionConfigurationSource SourceOf(IConfigurationBuilder builder) =>
        builder.Sources.OfType<ExpressionConfigurationSource>().Single();

    private static string PathOf(IConfigurationBuilder builder) =>
        Path.TrimEndingDirectorySeparator(SourceOf(builder).Options.ContentRoot!);

    private static ExpressionException Fail(IConfigurationRoot root) =>
        root.Invoking(it => it["Db"]).Should().Throw<ExpressionException>().Which;

    private sealed class BrokenSource : IConfigurationSource
    {
        public IConfigurationProvider Build(IConfigurationBuilder builder) => throw new InvalidDataException();
    }
}
