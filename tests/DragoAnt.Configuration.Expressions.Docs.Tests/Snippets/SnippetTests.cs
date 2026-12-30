namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class SnippetTests(SnippetRunner runner)
{
    [Fact]
    public async Task A_program_that_prints_its_comments_is_correct()
    {
        const string code = """
            using Microsoft.Extensions.Configuration;
            using DragoAnt.Configuration.Expressions;

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection([new("Db", "retail-~{stand}")])
                .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("stand", _ => "abc-50"))
                .Build();

            Console.WriteLine(configuration["Db"]);
            // retail-abc-50

            // This line is no output.
            foreach (var line in new[] { "a", "", "b" })
                Console.WriteLine(
                    line);
                // a
                //
                // b
            """;

        (await FindProblems(code)).Should().BeEmpty();
    }

    [Fact]
    public async Task Another_output_is_a_problem_with_the_file_and_the_line() =>
        (await FindProblems("Console.WriteLine(\"abc-51\");\n// abc-50")).Should().ContainSingle().Which.Should()
            .StartWith("docs/a.md:7: the csharp block prints another text.").And.Contain("abc-50").And.Contain("abc-51");

    [Fact]
    public async Task An_output_without_a_comment_is_a_problem() =>
        (await FindProblems("Console.WriteLine(1); // 1")).Should().ContainSingle().Which.Should().Contain("prints another text");

    [Theory]
    [InlineData(null)]
    [InlineData("needs an account")]
    public async Task An_error_of_the_compiler_is_a_problem_at_its_line(string? noRun) =>
        (await FindProblems("var a = 1;\nConsole.WriteLine(b);", noRun)).Should().ContainSingle().Which.Should()
            .StartWith("docs/a.md:8: the csharp block at line 7 does not compile: CS0103");

    [Fact]
    public async Task A_program_that_throws_is_a_problem() =>
        (await FindProblems("throw new InvalidOperationException(\"abc-50\");")).Should().ContainSingle().Which.Should()
            .Contain("ended with the exit code").And.Contain("abc-50");

    [Fact]
    public async Task A_program_that_prints_nothing_is_a_problem() =>
        (await FindProblems("var a = 1;")).Should().ContainSingle().Which.Should().Contain("prints nothing");

    [Fact]
    public async Task A_program_that_does_not_end_is_stopped() =>
        (await FindProblems("Thread.Sleep(Timeout.Infinite);", limit: TimeSpan.FromSeconds(1))).Should().ContainSingle().Which.Should()
            .Contain("did not end after 1 s");

    [Fact]
    public async Task A_block_with_a_reason_is_compiled_but_not_run()
    {
        (await FindProblems("throw new InvalidOperationException();", "needs an account")).Should().BeEmpty();
        (await FindProblems("public sealed class Contoso;", "a part of a library")).Should().BeEmpty();
        (await FindProblems("Console.WriteLine(1);", "")).Should().ContainSingle().Which.Should().Contain("without a reason");
    }

    [Fact]
    public async Task A_web_program_gets_the_usings_of_the_web_sdk() =>
        (await FindProblems("var app = WebApplication.CreateBuilder(args).Build();\napp.MapGet(\"/\", () => \"\");\napp.Run();", "a web host"))
            .Should().BeEmpty();

    [Fact]
    public async Task A_program_cannot_start_a_command_and_has_no_environment_of_the_developer()
    {
        const string code = """
            Console.WriteLine($"[{Environment.GetEnvironmentVariable("PATH")}]");
            // []
            Console.WriteLine($"[{Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")}]");
            // []
            Console.WriteLine(Directory.EnumerateFileSystemEntries(".").Count());
            // 0
            """;

        (await FindProblems(code)).Should().BeEmpty();
    }

    private async Task<IReadOnlyList<string>> FindProblems(string code, string? noRun = null, TimeSpan? limit = null) =>
        await runner.FindProblems(
            [new("docs/a.md", 7, "csharp", code.ReplaceLineEndings("\n"), noRun)],
            limit ?? SnippetRunner.Limit,
            TestContext.Current.CancellationToken);
}
