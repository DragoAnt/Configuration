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
    public void A_key_that_is_not_local_counts_although_the_variables_are_local(string kind)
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

    [Theory]
    [InlineData("memory")]
    [InlineData("prefix")]
    public void A_key_that_is_local_does_not_hide_a_variable_that_is_not(string kind)
    {
        _variables.Set("Development", "Staging");
        foreach (var builder in Builders())
        {
            _ = kind == "memory"
                ? builder.AddInMemoryCollection([new("environment", "Development")])
                : builder.AddEnvironmentVariables("DOTNET_");

            CallResult.Of(builder).Should().Be("not-local: Staging");
        }
    }

    [Fact]
    public void A_key_that_is_local_is_enough_without_a_variable()
    {
        foreach (var builder in Builders())
            CallResult.Of(builder.AddInMemoryCollection([new("environment", "Development")])).Should().Be(CallResult.Replaced);
    }

    [Theory]
    [InlineData("Production", "Dev", "not-local: Production")]
    [InlineData("Development", "Test", CallResult.Replaced)]
    public void A_section_of_a_file_does_not_choose_the_environment(string variable, string section, string expected)
    {
        using var temp = new TempFolder();
        var file = Path.Combine(temp.Path, "contoso.json");
        File.WriteAllText(file, """{"Dev":{"environment":"Development"},"Test":{"environment":"Test"}}""");
        _variables.Set(variable, null);
        foreach (var builder in Builders())
        {
            builder.AddConfiguration(new ConfigurationBuilder().AddJsonFile(file).Build().GetSection(section));

            CallResult.Of(builder).Should().Be(expected);
        }
    }

    [Theory]
    [InlineData("Development", null, CallResult.NotCertain)]
    [InlineData("Development", "Staging", "not-local: Staging")]
    [InlineData(null, null, "not-local: Production")]
    public void With_a_base_path_the_builder_can_belong_to_a_host(string? dotnet, string? aspNetCore, string expected)
    {
        _variables.Set(dotnet, aspNetCore);
        foreach (var builder in Builders())
            CallResult.Of(builder.SetBasePath(AppContext.BaseDirectory)).Should().Be(expected);
    }

    [Theory]
    [InlineData("Development", "Production", "not-local: Production")]
    [InlineData("Development", "Development", CallResult.Replaced)]
    [InlineData(null, "Development", "not-local: Production")]
    public void Variables_with_an_unknown_prefix_only_make_it_stricter(string? variable, string value, string expected)
    {
        _variables.Set(variable, null);
        IConfigurationBuilder builder = new ConfigurationManager();

        CallResult.Of(builder.Add(new OldVariables(value))).Should().Be(expected);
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

    // Windows does not delete the current folder of a program, and Linux throws this error then.
    [Fact]
    public void Without_a_current_folder_only_a_value_that_needs_it_fails()
    {
        _variables.Set("Development", null);
        foreach (var builder in Builders())
        {
            builder.AddInMemoryCollection([new("Db", "~{file(db.txt)}"), new("Plain", "~{stand}")]);

            ExpressionConfigurationExtensions.AddExpressions(
                builder,
                o => o.AddExtension<EnvironmentExtension>().AddFunc("stand", _ => "abc-50"),
                () => throw new FileNotFoundException());

            var root = builder.Build();
            root["Plain"].Should().Be("abc-50");
            Fail(root).Code.Should().Be("content-root");
        }
    }

    [Fact]
    public void A_content_root_of_the_user_needs_no_current_folder()
    {
        using var temp = new TempFolder();
        foreach (var builder in Builders())
        {
            ExpressionConfigurationExtensions.AddExpressions(builder, o => o.ContentRoot = temp.Path, () => throw new FileNotFoundException());

            SourceOf(builder).Options.ContentRoot.Should().Be(temp.Path);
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
