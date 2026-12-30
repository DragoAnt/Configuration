using System.Diagnostics;
using System.Security.Cryptography;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Starts this test program again, as a git hook or a shell with git variables would do it.</summary>
public sealed class DeveloperRepositoryTests : IDisposable
{
    // The second class makes commits, branches and worktrees.
    private static readonly string[] Classes = ["*GitIsolationTests", "*GitPortTests"];

    private readonly TestRepository _git = new();

    public void Dispose() => _git.Dispose();

    [Fact]
    public async Task The_tests_do_not_touch_the_repository_of_the_developer()
    {
        var folder = Path.Combine(_git.InitWithCommit(), ".git");
        var before = Describe(folder);

        var exitCode = await RunTests(folder, _git.AddFolder("main", "temp"));

        Describe(folder).Should().Equal(before);
        exitCode.Should().Be(0);
    }

    private static async Task<int> RunTests(string gitFolder, string temp)
    {
        var program = Path.ChangeExtension(
            typeof(DeveloperRepositoryTests).Assembly.Location,
            OperatingSystem.IsWindows() ? ".exe" : null);
        var start = new ProcessStartInfo(program, ["--filter-class", .. Classes])
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            Environment =
            {
                ["GIT_DIR"] = gitFolder,
                ["GIT_COMMON_DIR"] = gitFolder,
                ["GIT_WORK_TREE"] = Path.GetDirectoryName(gitFolder),
                ["GIT_INDEX_FILE"] = Path.Combine(gitFolder, "index"),
                ["GIT_OBJECT_DIRECTORY"] = Path.Combine(gitFolder, "objects"),
                ["DA_EXPRESSIONS_GIT_BRANCH"] = "wrong",
                ["TMP"] = temp,
                ["TEMP"] = temp,
                ["TMPDIR"] = temp,
            },
        };

        using var process = Process.Start(start)!;
        try
        {
            await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            return process.ExitCode;
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }

    private static string[] Describe(string folder) =>
    [
        .. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => $"{Path.GetRelativePath(folder, file)} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}"),
    ];
}
