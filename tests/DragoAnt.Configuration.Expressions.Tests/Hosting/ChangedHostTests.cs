using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A program changes the sources of its host before the call: then nothing is replaced that the host would not allow.</summary>
[Collection(HostVariables.Name)]
public sealed class ChangedHostTests : IDisposable
{
    private readonly HostVariables _variables = new();
    private readonly TempFolder _temp = new();

    public void Dispose()
    {
        _variables.Dispose();
        _temp.Dispose();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_file_at_the_start_does_not_choose_the_environment_of_a_builder(int index)
    {
        var builder = CreateBuilder();
        builder.Configuration.Sources.Insert(index, File("Development"));

        CallResult.Of(builder.Configuration).Should().NotBe(CallResult.Replaced);
    }

    [Fact]
    public void A_source_before_the_host_does_not_count()
    {
        var builder = CreateBuilder("--environment=Development");
        builder.Configuration.Sources.Insert(0, File("Staging"));

        CallResult.Of(builder.Configuration).Should().Be(CallResult.Replaced);
    }

    [Fact]
    public void A_file_at_the_start_does_not_choose_the_environment_of_an_older_builder() =>
        ResultOfOlder([], configuration => configuration.Sources.Insert(0, File("Development"))).Should().Be("not-local: Production");

    [Theory]
    [InlineData("Development", null, CallResult.NotCertain)]
    [InlineData(null, "Development", CallResult.NotCertain)]
    [InlineData("Development", "Staging", "not-local: Staging")]
    [InlineData("Production", null, "not-local: Production")]
    [InlineData(null, null, "not-local: Production")]
    public void After_the_sources_are_removed_only_the_variables_are_left(string? dotnet, string? aspNetCore, string expected)
    {
        _variables.Set(dotnet, aspNetCore);
        var builder = CreateBuilder("--environment=Staging");
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddEnvironmentVariables();

        CallResult.Of(builder.Configuration).Should().Be(expected);
        ResultOfOlder(["--environment=Staging"], configuration =>
        {
            configuration.Sources.Clear();
            configuration.AddEnvironmentVariables();
        }).Should().Be(expected);
    }

    [Theory]
    [InlineData("Development", null, "Production", CallResult.Replaced, "not-local: Production")]
    [InlineData("Production", null, "Development", "not-local: Production", CallResult.Replaced)]
    [InlineData("Development", "Production", null, CallResult.Replaced, "not-local: Production")]
    public void A_given_configuration_with_variables_does_not_hide_the_later_choice(
        string variable, string? argument, string? setting, string withoutChoice, string expected)
    {
        _variables.Set(variable, null);

        ResultOfGiven([], null).Should().Be(withoutChoice);
        ResultOfGiven(argument is null ? [] : [$"--environment={argument}"], setting).Should().Be(expected);
    }

    [Theory]
    [InlineData("DOTNET_")]
    [InlineData("CONTOSO_")]
    [InlineData("memory")]
    [InlineData("nothing")]
    public void An_empty_host_does_not_read_a_later_source(string kind)
    {
        _variables.Set("Development", null);
        using var variable = new ProcessVariable("CONTOSO_ENVIRONMENT", "Development");
        var builder = Host.CreateEmptyApplicationBuilder(null);
        _ = kind switch
        {
            "memory" => builder.Configuration.AddInMemoryCollection([new("Environment", "Development")]),
            "nothing" => builder.Configuration,
            _ => builder.Configuration.AddEnvironmentVariables(kind),
        };

        CallResult.Of(builder.Configuration).Should().Be(CallResult.NotCertain);
        _variables.Set("Staging", null);
        CallResult.Of(builder.Configuration).Should().Be("not-local: Staging");
    }

    [Fact]
    public void An_empty_host_with_the_usual_files_is_not_taken_for_a_host_with_defaults()
    {
        _variables.Set("Development", null);
        var builder = Host.CreateEmptyApplicationBuilder(null);
        builder.Configuration.AddEnvironmentVariables("DOTNET_")
            .AddJsonFile("appsettings.json", true).AddJsonFile("appsettings.Development.json", true);

        CallResult.Of(builder.Configuration).Should().Be(CallResult.NotCertain);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_value_that_the_code_has_set_does_not_choose_the_environment(bool addsFiles)
    {
        var builder = CreateBuilder();
        builder.Configuration["Environment"] = "Development";
        if (addsFiles)
            AddFiles(builder.Configuration);

        CallResult.Of(builder.Configuration).Should().Be(CallResult.NotCertain);
    }

    [Fact]
    public void The_files_a_second_time_do_not_prove_the_environment_of_a_source_between_the_ones_of_the_host()
    {
        var builder = CreateBuilder();
        var file = builder.Configuration.Sources.OfType<JsonConfigurationSource>().First();
        builder.Configuration.Sources.Insert(
            builder.Configuration.Sources.IndexOf(file),
            new MemoryConfigurationSource { InitialData = [new("Environment", "Development")] });
        AddFiles(builder.Configuration);

        CallResult.Of(builder.Configuration).Should().Be(CallResult.NotCertain);
    }

    [Fact]
    public void A_later_source_does_not_choose_the_environment_when_the_files_and_the_variables_are_removed()
    {
        var builder = CreateBuilder();
        foreach (var source in builder.Configuration.Sources.Where(IsOfApplication).ToList())
            builder.Configuration.Sources.Remove(source);
        builder.Configuration.AddInMemoryCollection([new("Environment", "Development")]).AddJsonFile("appsettings.json", true);

        CallResult.Of(builder.Configuration).Should().Be(CallResult.NotCertain);
    }

    [Theory]
    [InlineData("Production", "not-local: Production")]
    [InlineData("Development", CallResult.Replaced)]
    public void Files_without_a_folder_do_not_hide_the_host(string environment, string expected)
    {
        var builder = CreateBuilder($"--environment={environment}");
        ((IConfigurationBuilder)builder.Configuration).SetFileProvider(new NullFileProvider());
        builder.Configuration.AddInMemoryCollection([new("Environment", "Development")]);

        CallResult.Of(builder.Configuration).Should().Be(expected);
    }

    [Theory]
    [InlineData("Production", "not-local: Production")]
    [InlineData("Development", CallResult.Replaced)]
    public void The_same_files_a_second_time_change_nothing(string environment, string expected)
    {
        _variables.Set(null, null, plain: "Development");
        var builder = CreateBuilder($"--environment={environment}");
        builder.Configuration.AddJsonFile("appsettings.json", true)
            .AddJsonFile($"appsettings.{environment}.json", true)
            .AddEnvironmentVariables();

        CallResult.Of(builder.Configuration).Should().Be(expected);
    }

    private static void AddFiles(IConfigurationBuilder configuration) =>
        configuration.AddJsonFile("appsettings.json", true).AddJsonFile("appsettings.Development.json", true);

    private static bool IsOfApplication(IConfigurationSource source) =>
        source is JsonConfigurationSource or EnvironmentVariablesConfigurationSource { Prefix: null or "" };

    private HostApplicationBuilder CreateBuilder(params string[] args) =>
        Host.CreateApplicationBuilder([$"--contentRoot={_temp.Path}", .. args]);

    private string ResultOfOlder(string[] args, Action<IConfigurationBuilder> change)
    {
        var result = "";
        using var host = Host.CreateDefaultBuilder([$"--contentRoot={_temp.Path}", .. args])
            .ConfigureAppConfiguration(configuration =>
            {
                change(configuration);
                result = CallResult.Of(configuration);
            })
            .Build();
        return result;
    }

    private string ResultOfGiven(string[] args, string? environment)
    {
        var given = new ConfigurationManager();
        given.AddEnvironmentVariables("DOTNET_").Sources.Add(File(null));
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Configuration = given,
            Args = args,
            EnvironmentName = environment,
            ContentRootPath = _temp.Path,
        });
        return CallResult.Of(builder.Configuration);
    }

    private JsonConfigurationSource File(string? environment)
    {
        var path = Path.Combine(_temp.Path, $"contoso-{environment}.json");
        System.IO.File.WriteAllText(path, environment is null ? "{}" : $$"""{"environment":"{{environment}}"}""");
        var source = new JsonConfigurationSource { Path = path };
        source.ResolveFileProvider();
        return source;
    }
}
