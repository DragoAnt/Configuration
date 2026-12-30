namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class GitIsolationTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Git_uses_no_settings_of_the_developer()
    {
        var context = new ExpressionContext(_temp.Path, TestContext.Current.CancellationToken);

        // The settings can have a token, so a failed test must not print them.
        var hasNone = context.RunCommand("git", "config", "--list") is "";

        hasNone.Should().BeTrue();
        Environment.GetEnvironmentVariable("GIT_CONFIG_NOSYSTEM").Should().Be("1");
    }

    [Fact]
    public void Git_finds_no_repository_above_the_temp_folder()
    {
        var context = new ExpressionContext(_temp.Path, TestContext.Current.CancellationToken);

        context.RunCommand("git", "rev-parse", "--git-dir").Should().BeNull();
    }

    [Fact]
    public void Variables_of_the_developer_are_removed()
    {
        Environment.GetEnvironmentVariables().Keys.Cast<string>()
            .Where(name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase))
            .Should().BeEquivalentTo("GIT_CONFIG_GLOBAL", "GIT_CONFIG_NOSYSTEM", "GIT_CEILING_DIRECTORIES");
        Environment.GetEnvironmentVariable("DA_EXPRESSIONS_GIT_BRANCH").Should().BeNull();
    }
}
