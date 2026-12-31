using DotNet.Testcontainers.Builders;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A container can run with a user id that no file gives a name, as on OpenShift.</summary>
public sealed class NamelessUserTests
{
    private const string Text = "retail-~{user}";

    [Fact]
    public void A_user_without_a_name_has_no_value()
    {
        using var values = new LocalValues<EnvironmentExtension>(null, env => env.ReadUser = () => "");

        values.Fail(Text).Should().Contain("~{user} has no value");
        values.Read("retail-~{user ?? dev}").Should().Be("retail-dev");
    }

    [ContainerFact]
    public async Task Dotnet_gives_an_empty_name_for_a_user_id_without_a_name()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var container = new ContainerBuilder("mcr.microsoft.com/dotnet/runtime:10.0-alpine")
            .WithCreateParameterModifier(parameters => parameters.User = "12345")
            .WithEntrypoint("sleep", "600")
            .Build();
        await container.StartAsync(cancellation);
        foreach (var file in new[] { $"{Probe.Name}.dll", $"{Probe.Name}.runtimeconfig.json" })
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(Probe.Folder, file), cancellation);
            await container.CopyAsync(bytes, $"/probe/{file}", ct: cancellation);
        }

        var result = await container.ExecAsync(["dotnet", $"/probe/{Probe.Name}.dll", "user"], cancellation);

        result.Stderr.Should().BeEmpty();
        result.Stdout.Should().Be("[]\n", "the library reads the same property");
    }
}
