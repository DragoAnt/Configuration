using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The behaviour that is the same with every host builder of the framework.</summary>
public abstract class HostTests : IAsyncDisposable
{
    protected const string Result = "hunter2";

    private const string LaterSource = "MemoryConfigurationProvider";

    private readonly TempFolder _temp = new();
    private readonly List<string?> _contentRoots = [];
    private IHost? _host;
    private bool _isStarted;

    protected static string[] Arguments => ["--hostBuilder:reloadConfigOnChange=false"];

    protected int Runs => _contentRoots.Count;

    public async ValueTask DisposeAsync()
    {
        // .NET 10 cannot stop a host that failed while it created its services.
        if (_isStarted)
            await _host!.StopAsync(CancellationToken.None);
        _host?.Dispose();

        _temp.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task In_development_values_are_replaced_and_functions_know_the_content_root()
    {
        Create("Development", """{"Db":"r-~{stand}","E":"~{{x}"}""");
        AddStand();

        var configuration = await Start();

        configuration["Db"].Should().Be($"r-{Result}");
        configuration["E"].Should().Be("~{x}");
        _contentRoots.Select(root => Path.TrimEndingDirectorySeparator(root!)).Should().Equal(_temp.Path);
    }

    [Fact]
    public async Task The_log_of_the_host_gets_the_entries_and_a_summary()
    {
        var log = new RecordingLoggerProvider();
        Create("Development", """{"Db":"~{stand}"}""");
        AddStand();
        AddServices(services => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(log)));

        await Start();

        // The environment of a CI can have expressions in a commit message; they have the entry 8.
        log.Entries.Select(entry => entry.Id).Where(id => id != 8).Should().Equal(1, 2);
        log.Entries[0].Text.Should().StartWith("Db: replaced ~{stand} in ").And.Contain("appsettings.json").And.NotContain(Result);
    }

    [Fact]
    public async Task The_content_root_of_the_user_wins()
    {
        Create("Development", """{"Db":"~{stand}"}""");
        AddStand(o => o.ContentRoot = "contoso");
        AddExpressions(_ => { });

        await Start();

        _contentRoots.Should().Equal("contoso");
    }

    [Fact]
    public async Task In_production_all_expressions_are_in_one_error()
    {
        Create("Production", """{"P":"x","B":"~{stand}","A":{"Z":"~{stand}","E":"~{{x"}}""");
        AddStand();

        var error = await FailStart();

        error.Keys.Should().Equal("A:Z", "B");
        var lines = error.Message.Split(Environment.NewLine);
        lines.Should().HaveCount(2).And.AllSatisfy(line => line.Should()
            .Contain("is not allowed in the environment 'Production'").And
            .Contain("appsettings.json").And
            .Contain("Fix: ").And
            .Contain("set DOTNET_ENVIRONMENT, and ASPNETCORE_ENVIRONMENT when it is set, to a local environment").And
            .NotContain("ExpandEverywhere").And.NotContain("LocalEnvironments.Add").And
            .EndWith("Docs: https://dragoant.github.io/Configuration/errors/#not-local"));
        lines[0].Should().StartWith("A:Z: ~{stand} ");
        lines[1].Should().StartWith("B: ~{stand} ");
        Runs.Should().Be(0);
    }

    [Fact]
    public async Task A_typo_stops_the_start_and_is_one_critical_entry_in_the_log_of_the_host()
    {
        var log = new RecordingLoggerProvider();
        Create("Development", """{"Db":"~{var(Server)}","ConfigurationExpressions":{"Vars":{"Server":"db1","Srver":"db2"}}}""");
        AddStand();
        AddServices(services => services.AddLogging(logging => logging.AddProvider(log)));

        var error = await FailStart();

        error.Keys.Should().Equal("ConfigurationExpressions:Vars:Srver");
        error.Message.Should().Contain("Did you mean Server?").And.Contain("appsettings.json").And.NotContain("db2");
        log.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Critical).Which.Text.Should().Be(error.Message);
    }

    [Fact]
    public async Task In_production_an_environment_variable_can_replace_an_expression()
    {
        var key = $"Contoso{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(key, "plain");
        try
        {
            Create("Production", $$$"""{"{{{key}}}":"~{stand}","E":"~{{x"}""");
            AddStand();

            var configuration = await Start();

            configuration[key].Should().Be("plain");
            configuration["E"].Should().Be("~{x", "the package is active");
            Runs.Should().Be(0);
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task A_foreign_environment_variable_does_not_stop_the_start(string environment)
    {
        var log = new RecordingLoggerProvider();
        var key = $"CONTOSO_{Guid.NewGuid():N}";
        using var variable = new ProcessVariable(key, "~{stand}");
        Create(environment, """{"E":"~{{x}"}""");
        AddStand();
        AddServices(services => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(log)));

        var configuration = await Start();

        Runs.Should().Be(0);
        log.Entries.Should().ContainSingle(entry => entry.Id == 8 && entry.Text.Contains(key)).Which.Text.Should().NotContain("stand");
        configuration["E"].Should().Be("~{x}", "the package is active");
        configuration[key].Should().Be("~{stand}");
        configuration.AsEnumerable().Should().Contain(new KeyValuePair<string, string?>(key, "~{stand}"));
        Runs.Should().Be(0);
    }

    [Fact]
    public async Task In_another_environment_the_error_says_how_to_make_it_local()
    {
        Create("Test", """{"Db":"~{stand}"}""");
        AddStand();

        (await FailStart()).Message.Should().Contain("""o.LocalEnvironments.Add("Test")""").And.Contain("o.ExpandEverywhere()");
    }

    [Fact]
    public async Task An_environment_can_be_added_to_the_local_ones()
    {
        Create("local", """{"Db":"~{stand}"}""");
        AddStand(o => o.LocalEnvironments.Add("Local"));

        (await Start())["Db"].Should().Be(Result);
    }

    [Fact]
    public async Task Expressions_can_be_replaced_in_every_environment()
    {
        Create("Production", """{"Db":"~{stand}"}""");
        AddStand(o => o.ExpandEverywhere());

        (await Start())["Db"].Should().Be(Result);
    }

    [Fact]
    public async Task A_second_call_finds_the_mode_again_and_reads_the_sources_added_before_it()
    {
        Create("Production", """{"Db":"~{stand}"}""");
        AddStand();
        AddLater("Late", "~{stand}");
        AddExpressions(o => o.ExpandEverywhere());

        var configuration = await Start();

        configuration["Db"].Should().Be(Result);
        configuration["Late"].Should().Be(Result);
        _host!.Services.GetServices<IHostedService>()
            .Should().ContainSingle(service => service.GetType().Name == "ExpressionStartupCheck");
    }

    [Fact]
    public async Task The_host_itself_adds_no_source_after_the_expressions()
    {
        Create("Development", """{"Db":"~{stand}"}""");
        AddStand(o => o.MustBeLast = true);

        (await Start())["Db"].Should().Be(Result);
    }

    [Fact]
    public async Task A_later_source_with_plain_values_stops_the_start_when_the_expressions_must_be_last()
    {
        Create("Production", """{"P":"x"}""");
        AddStand(o => o.MustBeLast = true);
        AddLater("Plain", "x");

        var error = await FailStart();

        error.Message.Should().Contain($"after the expressions: {LaterSource}.").And.EndWith("#must-be-last");
    }

    [Fact]
    public async Task A_hosted_service_registered_before_is_not_started_when_the_check_fails()
    {
        var service = new RecordingService();
        Create("Production", """{"Db":"~{stand}"}""");
        AddServices(services => services.AddSingleton<IHostedService>(service));
        AddStand();

        await FailStart();

        service.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task No_lifecycle_service_is_starting_when_the_check_fails()
    {
        var before = new RecordingLifecycleService();
        var after = new RecordingLifecycleService();
        Create("Production", """{"Db":"~{stand}"}""");
        AddServices(services => services.AddSingleton<IHostedService>(before));
        AddStand();
        AddServices(services => services.AddSingleton<IHostedService>(after));

        await FailStart();

        before.Calls.Should().BeEmpty();
        after.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_second_call_moves_the_check_to_the_first_place_again()
    {
        Create("Production", """{"Contoso":{"Db":"~{stand}"},"Other":"~{stand}"}""");
        AddStand();
        AddServices(services => services.Insert(0, ServiceDescriptor.Singleton<IHostedService, ReadingService>()));
        AddExpressions(_ => { });

        (await FailStart()).Keys.Should().Equal("Contoso:Db", "Other");
    }

    [Fact]
    public async Task Options_that_are_validated_at_the_start_do_not_hide_other_wrong_keys()
    {
        Create("Production", """{"Contoso":{"Db":"~{stand}"},"Other":"~{stand}"}""");
        AddServices(services => services.AddValidatedSettings());
        AddStand();

        (await FailStart()).Keys.Should().Equal("Contoso:Db", "Other");
    }

#if !NET11_0_OR_GREATER
    // Version 11 of the host validates first, also in an application for an older .NET.
    [Fact]
    public void Options_that_are_validated_before_the_hosted_services_do_not_hide_other_wrong_keys()
    {
        Create("Production", """{"Contoso":{"Db":"~{stand}"},"Other":"~{stand}"}""");
        AddServices(services => services.AddValidatedSettings());
        AddStand();
        _host = Build();

        var validate = () => _host.Services.GetRequiredService<IStartupValidator>().Validate();

        validate.Should().Throw<ExpressionException>().Which.Keys.Should().Equal("Contoso:Db", "Other");
    }
#endif

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Options_are_still_validated_at_the_start(bool isAddedFirst)
    {
        var addOptions = () => AddServices(services => services
            .AddOptions<ValidatedSettings>()
            .Validate(settings => settings.Db is not null, "Db is missing")
            .ValidateOnStart());
        Create("Production", "{}");
        if (isAddedFirst)
            addOptions();
        AddStand();
        if (!isAddedFirst)
            addOptions();

        await FluentActions.Awaiting(Start).Should().ThrowAsync<OptionsValidationException>();
    }

    [Fact]
    public async Task A_constructor_of_a_hosted_service_does_not_hide_other_wrong_keys()
    {
        Create("Production", """{"Contoso":{"Db":"~{stand}"},"Other":"~{stand}"}""");
        AddServices(services => services.AddSingleton<IHostedService, ReadingService>());
        AddStand();

        (await FailStart()).Keys.Should().Equal("Contoso:Db", "Other");
    }

    [Theory]
    [InlineData("Development", "~{stand}")]
    [InlineData("Development", "a ~{{x")]
    [InlineData("Development", "~{prefix($)}x")]
    [InlineData("Production", "~{stand}")]
    [InlineData("Production", "~{{x")]
    public async Task An_expression_in_a_later_source_is_an_error(string environment, string text)
    {
        Create(environment, """{"Db":"x"}""");
        AddStand();
        AddLater("Db", text);

        var error = await FailStart();

        error.Keys.Should().Equal("Db");
        error.Message.Should().StartWith("Db: ").And.Contain($"Source: {LaterSource}").And
            .Contain("Fix: ").And.EndWith("#later-source").And.NotContain(text);
        Runs.Should().Be(0);
    }

    [Fact]
    public async Task A_later_plain_value_is_no_error()
    {
        Create("Production", """{"Db":"~{stand}","E":"~{{x"}""");
        AddStand();
        AddLater("Db", "plain");

        var configuration = await Start();

        configuration["Db"].Should().Be("plain");
        configuration["E"].Should().Be("~{x", "the package is active");
        Runs.Should().Be(0);
    }

    [Theory]
    [InlineData("ConfigurationExpressions:Presets")]
    [InlineData("configurationexpressions:presets")]
    public async Task The_section_of_the_presets_is_not_checked(string section)
    {
        Create("Development", $$"""{"{{section}}:Contoso:Db":"~{var(X)}","Db":"~{stand}"}""");
        AddStand(o => o.UsePresets());
        AddLater($"{section}:Contoso:Late", "~{var(X)}");

        await Start();

        Runs.Should().Be(1, "the other values are checked");
    }

    [Fact]
    public async Task A_plain_preset_works_in_production()
    {
        Create("Production", """{"Preset":"stage","Db":"x","ConfigurationExpressions:Presets":{"stage":{"Db":"s"},"other":{"Db":"~{stand}"}}}""");
        AddStand(o => o.UsePresets("Preset"));

        (await Start())["Db"].Should().Be("s");
        Runs.Should().Be(0);
    }

    [Fact]
    public async Task An_environment_variable_chooses_the_preset()
    {
        var key = $"Contoso{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable(key, "stage");
        try
        {
            Create("Development", """{"Db":"x","ConfigurationExpressions:Presets":{"stage":{"Db":"s-~{stand}"}}}""");
            AddStand(o => o.UsePresets(key));

            (await Start())["Db"].Should().Be($"s-{Result}");
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    [Fact]
    public async Task An_unknown_preset_stops_the_start()
    {
        Create("Development", """{"Preset":"stgae","Db":"~{stand}","ConfigurationExpressions:Presets":{"stage":{},"other":{}}}""");
        AddStand(o => o.UsePresets("Preset"));

        var error = await FailStart();

        error.Keys.Should().Equal("Preset");
        error.Message.Should().Contain("other, stage").And.EndWith("#unknown-preset");
        Runs.Should().Be(0);
    }

    [Fact]
    public async Task An_error_does_not_show_the_results_of_other_expressions()
    {
        Create("Development", """{"A":"~{stand}~{none}","B":"~{look(~{stand})}","C":"~{stand}","D":"~{config(~{stand})}","F":"~{fail}"}""");
        AddStand(o => o
            .AddFunc("none", _ => null)
            .AddFunc("look", (_, text) => text == Result ? null : throw new InvalidOperationException())
            .AddFunc("fail", _ => throw new InvalidDataException(Result)));
        AddLater("E", "~{stand}");

        var error = await FailStart();

        error.Keys.Should().Equal("A", "B", "D", "E", "F");
        error.Message.Should().Contain("B: ~{look(~{stand})} has no value");
    }

    [Fact]
    public async Task A_later_source_can_change_a_key_that_config_reads()
    {
        Create("Development", """{"Db":"r-~{config(Domain)}","Domain":"a"}""");
        AddStand();
        AddLater("Domain", "b");

        await CheckOverrideOfReferencedKey();
    }

    [Fact]
    public void The_arguments_are_checked()
    {
        Create("Development", "{}");

        var add = () => AddExpressions(null!);

        add.Should().Throw<ArgumentNullException>().WithParameterName("configure");
        AddToNull().Should().Throw<ArgumentNullException>().WithParameterName("builder");
    }

    protected abstract void CreateBuilder(string environment, string contentRoot);

    protected abstract void AddServices(Action<IServiceCollection> add);

    protected abstract void AddExpressions(Action<ExpressionOptions> configure);

    protected abstract void AddLater(string key, string value);

    protected abstract IHost Build();

    protected abstract Action AddToNull();

    protected abstract Task CheckOverrideOfReferencedKey();

    private void Create(string environment, string json)
    {
        File.WriteAllText(Path.Combine(_temp.Path, "appsettings.json"), json);
        CreateBuilder(environment, _temp.Path);
    }

    private void AddStand(Action<ExpressionOptions>? more = null) => AddExpressions(o =>
    {
        o.AddFunc("stand", ctx =>
        {
            _contentRoots.Add(ctx.ContentRoot);
            return Result;
        });
        more?.Invoke(o);
    });

    protected async Task<IConfiguration> Start()
    {
        _host = Build();
        await _host.StartAsync(TestContext.Current.CancellationToken);
        _isStarted = true;
        return _host.Services.GetRequiredService<IConfiguration>();
    }

    protected async Task<ExpressionException> FailStart()
    {
        var error = (await FluentActions.Awaiting(Start).Should().ThrowAsync<ExpressionException>()).Which;
        error.ToString().Should().NotContain(Result);
        return error;
    }
}
