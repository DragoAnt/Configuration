using System.Diagnostics;
using System.Security.Cryptography;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Starts this test program again, as a git hook or a shell with git variables would do it.</summary>
public sealed class DeveloperRepositoryTests : IDisposable
{
    // GitPortTests makes commits, branches and worktrees; the last three read a folder without a repository.
    private static readonly string[] Classes =
        ["*GitIsolationTests", "*GitPortTests", "*GitBranchTests", "*GitTicketTests", "*GitVariableTests"];

    // The started tests have their temp folder in this repository, and they make named pipes there.
    private readonly TestRepository _git = new(hasShortPath: true);

    public void Dispose() => _git.Dispose();

    [Fact]
    public async Task The_tests_do_not_touch_the_repository_of_the_developer()
    {
        var folder = Path.Combine(_git.InitWithCommit(), ".git");
        var before = Describe(folder);

        var (exitCode, lastLines) = await RunTests(folder, _git.AddFolder("main", "temp"));

        Describe(folder).Should().Equal(before);
        exitCode.Should().Be(0, "the output of the started tests ends with:\n{0}\n", lastLines);
    }

    private static async Task<(int ExitCode, string LastLines)> RunTests(string gitFolder, string temp)
    {
        var program = Path.ChangeExtension(
            typeof(DeveloperRepositoryTests).Assembly.Location,
            OperatingSystem.IsWindows() ? ".exe" : null);
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["GIT_DIR"] = gitFolder,
                ["GIT_COMMON_DIR"] = gitFolder,
                ["GIT_WORK_TREE"] = Path.GetDirectoryName(gitFolder),
                ["GIT_INDEX_FILE"] = Path.Combine(gitFolder, "index"),
                ["GIT_OBJECT_DIRECTORY"] = Path.Combine(gitFolder, "objects"),
                ["ConfigurationExpressions__GitBranch"] = "wrong",
                ["TMP"] = temp,
                ["TEMP"] = temp,
                ["TMPDIR"] = temp,
            },
        };
        foreach (var argument in (string[])["--filter-class", .. Classes])
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        try
        {
            var cancellation = TestContext.Current.CancellationToken;
            var texts = await Task.WhenAll(
                process.StandardOutput.ReadToEndAsync(cancellation),
                process.StandardError.ReadToEndAsync(cancellation));
            await process.WaitForExitAsync(cancellation);
            return (process.ExitCode, string.Join('\n', texts.SelectMany(LastLinesOf)));
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private static IEnumerable<string> LastLinesOf(string text) => text.TrimEnd().Split('\n').TakeLast(30);

    private static string[] Describe(string folder) =>
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(folder, file)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}"),
    ];
}
