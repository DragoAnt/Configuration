using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace Web.Tests;

public sealed class SettingsTests
{
    private const string Branch = "ConfigurationExpressions:GitBranch";
    private const string Preset = "ConfigurationExpressions:Preset";

    [Fact]
    public async Task Development_gives_the_resolved_values() =>
        (await ReadSettings("Development", (Branch, "feature/abc-50"))).Should().Be(
            """{"database":"retail-feature-abc-50","orders":"https://orders.dev.contoso.example","login":"app"}""");

    [Fact]
    public async Task Another_preset_gives_the_other_values() =>
        (await ReadSettings("Development", (Branch, "feature/abc-50"), (Preset, "stage"))).Should().Be(
            """{"database":"retail-stage","orders":"https://orders.stage.contoso.example","login":"app"}""");

    [Fact]
    public async Task Production_starts_with_plain_values() =>
        (await ReadSettings("Production")).Should().Be(
            """{"database":"retail","orders":"https://orders.contoso.example","login":"retail-app"}""");

    [Fact]
    public async Task Production_does_not_start_with_an_expression()
    {
        using var log = new StartErrorLog();
        await using var factory = Create("Production", ("Database", "retail-~{branch}"))
            .WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(log)));

        // The exception of CreateClient can be an ObjectDisposedException, so the test reads the error from the log.
        Record.Exception(factory.CreateClient).Should().NotBeNull();

        var error = await log.Error.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        error.Code.Should().Be("not-local");
        error.Keys.Should().Equal("Database");
    }

    private static async Task<string> ReadSettings(string environment, params (string Key, string Value)[] settings)
    {
        await using var factory = Create(environment, settings);
        using var client = factory.CreateClient();
        return await client.GetStringAsync("/settings", TestContext.Current.CancellationToken);
    }

    // UseSetting reaches the application as an argument of its command line, so the value is there before the expressions are added.
    private static WebApplicationFactory<Program> Create(string environment, params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });
}
