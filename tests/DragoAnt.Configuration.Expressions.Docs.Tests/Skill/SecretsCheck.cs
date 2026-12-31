using System.Diagnostics;
using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Runs check-secrets.cs of the skill as an agent does, on files in a temp folder.</summary>
public sealed class SecretsCheck : IAsyncLifetime
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("check-secrets-");

    // The first run builds the program, with the real folders of this machine. Two builds at the same time would disturb each other.
    private static readonly Lazy<Task<ProcessResult>> FirstRun = new(() => Run([]));

    public async ValueTask InitializeAsync()
    {
        var result = await FirstRun.Value;
        result.ExitCode.Should().Be(2, result.Output);
    }

    public ValueTask DisposeAsync()
    {
        _temp.Delete(recursive: true);
        return ValueTask.CompletedTask;
    }

    internal string Write(string text, params string[] path)
    {
        var file = Path.Combine([_temp.CreateSubdirectory(Path.GetRandomFileName()).FullName, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    internal Task<ProcessResult> RunOnText(string json) => Run([Write(json, "secrets.json")]);

    internal Task<ProcessResult> RunOnValues(IReadOnlyDictionary<string, string> values) =>
        RunOnText(JsonSerializer.Serialize(values));

    /// <summary>Runs it in the folder of the skill, or with --file in another folder.</summary>
    internal static Task<ProcessResult> Run(
        string[] arguments,
        IReadOnlyDictionary<string, string?>? variables = null,
        string? folder = null)
    {
        var skill = Path.GetFullPath(Path.Combine(Repository.Root, Repository.SkillFolder));
        string[] program = folder is null ? ["check-secrets.cs"] : ["--file", Path.Combine(skill, "check-secrets.cs")];
        var start = new ProcessStartInfo(ProcessRunner.DotNet, ["run", .. program, "--", .. arguments])
        {
            WorkingDirectory = folder ?? skill,
        };
        foreach (var (name, value) in variables ?? new Dictionary<string, string?>())
        {
            start.Environment.Remove(name);
            if (value is not null)
                start.Environment[name] = value;
        }

        return ProcessRunner.Run(start, Limit, TestContext.Current.CancellationToken);
    }
}
