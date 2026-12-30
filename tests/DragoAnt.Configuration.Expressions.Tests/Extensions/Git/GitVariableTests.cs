namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>The variable belongs to the whole process, so these tests run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GitVariableGroup
{
    public const string Name = "git variable";
}

[Collection(GitVariableGroup.Name)]
public sealed class GitVariableTests : IDisposable
{
    private const string Variable = "DA_EXPRESSIONS_GIT_BRANCH";

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public void The_variable_wins_over_the_head()
    {
        using var variable = new ProcessVariable(Variable, "feature/abc-50");
        using var values = new LocalValues<GitExtension>(_git.Init());

        values.Read("~{branch}").Should().Be("feature/abc-50");
    }

    [Fact]
    public void The_variable_needs_no_repository_and_no_content_root()
    {
        using var variable = new ProcessVariable(Variable, "feature/abc-50");
        using var values = new LocalValues<GitExtension>(null);

        values.Read("~{branch}").Should().Be("feature/abc-50");
    }

    [Fact]
    public void The_variable_gives_the_ticket_too()
    {
        using var variable = new ProcessVariable(Variable, "feature/ABC-50");
        using var values = new LocalValues<GitExtension>(null);

        values.Read("~{ticket}").Should().Be("ABC-50");
    }

    [Fact]
    public void The_last_commit_needs_a_content_root()
    {
        using var variable = new ProcessVariable(Variable, "main");
        using var values = new LocalValues<GitExtension>(null, git => git.TicketFromCommit = true);

        values.Fail("~{ticket ?? dev}").Should().Contain("the content root is not set");
    }

    [Fact]
    public void An_empty_variable_is_ignored()
    {
        using var variable = new ProcessVariable(Variable, "");
        using var values = new LocalValues<GitExtension>(_git.Init());

        values.Read("~{branch}").Should().Be("main");
    }
}
