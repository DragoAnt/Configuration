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

    [Theory]
    [InlineData("GIT_DIR")]
    [InlineData("GIT_WORK_TREE")]
    [InlineData("GIT_COMMON_DIR")]
    [InlineData("GIT_INDEX_FILE")]
    [InlineData("DA_EXPRESSIONS_GIT_BRANCH")]
    public void Variables_of_the_developer_are_removed(string name) =>
        Environment.GetEnvironmentVariable(name).Should().BeNull();
}
