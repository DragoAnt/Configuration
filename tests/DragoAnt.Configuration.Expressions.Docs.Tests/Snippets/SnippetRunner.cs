using System.Diagnostics;

[assembly: AssemblyFixture(typeof(DragoAnt.Configuration.Expressions.Docs.Tests.SnippetRunner))]

namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>Compiles the C# blocks of a page and runs each in its own process and its own empty folder.</summary>
public sealed class SnippetRunner : IDisposable
{
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    // The other test projects run at the same time, and their containers have time limits.
    private static readonly int ProgramsAtOnce = Math.Clamp(Environment.ProcessorCount / 4, 1, 4);

    private static readonly string[] Variables =
        ["DOTNET_ENVIRONMENT", "ASPNETCORE_ENVIRONMENT", "ConfigurationExpressions__GitBranch", "ConfigurationExpressions__Preset"];

    private static readonly string RuntimeConfig =
        Path.ChangeExtension(typeof(SnippetRunner).Assembly.Location, ".runtimeconfig.json");

    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("docs-snippets-");
    private readonly string _programs;
    private int _count;

    public SnippetRunner()
    {
        _programs = _temp.CreateSubdirectory("programs").FullName;
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "*.dll"))
            File.Copy(file, Path.Combine(_programs, Path.GetFileName(file)));
    }

    public void Dispose() => _temp.Delete(recursive: true);

    internal async Task<IReadOnlyList<string>> FindProblems(
        IEnumerable<CodeBlock> blocks,
        TimeSpan limit,
        CancellationToken cancellationToken)
    {
        var all = blocks.ToList();
        var problems = new IReadOnlyList<string>[all.Count];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = ProgramsAtOnce,CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(
            Enumerable.Range(0, all.Count),
            parallel,
            async (index, token) => problems[index] = await Check(all[index], limit, token));
        return [.. problems.SelectMany(each => each)];
    }

    private async Task<IReadOnlyList<string>> Check(CodeBlock block, TimeSpan limit, CancellationToken cancellationToken)
    {
        var name = $"block-{Interlocked.Increment(ref _count)}";
        var file = Path.Combine(_programs, $"{name}.dll");
        var snippet = new Snippet(block, name);
        IReadOnlyList<string> errors;
        await using (var program = File.Create(file))
            errors = snippet.Compile(program);

        if (errors.Count > 0)
            return errors;
        if (block.NoRunReason is not null)
            return block.NoRunReason.Length > 0 ? [] : [Problem(block, "has a no-run comment without a reason.")];

        var result = await Run(file, name, limit, cancellationToken);
        return FindProblem(result, snippet.ExpectedOutput, limit) is { } problem ? [Problem(block, problem)] : [];
    }

    private static string Problem(CodeBlock block, string text) => $"{block.Page}:{block.Line}: the csharp block {text}";

    private static string? FindProblem(ProcessResult result, string expected, TimeSpan limit)
    {
        var output = result.Output.ReplaceLineEndings("\n").TrimEnd('\n');
        if (result.ExitCode is not { } exitCode)
            return $"did not end after {limit.TotalSeconds} s. Output:\n{output}";
        if (exitCode != 0)
            return $"ended with the exit code {exitCode}:\n{result.Error}";
        if (output.Length == 0)
            return "prints nothing: print a value, or write <!-- no-run: reason --> above it.";
        return output == expected ? null : $"prints another text.\nIn the page:\n{expected}\nPrinted:\n{output}";
    }

    private Task<ProcessResult> Run(string file, string name, TimeSpan limit, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(ProcessRunner.DotNet, ["exec", "--runtimeconfig", RuntimeConfig, file])
        {
            WorkingDirectory = _temp.CreateSubdirectory(name).FullName,
        };
        foreach (var variable in Variables)
            start.Environment.Remove(variable);

        // Without PATH no block can start op, git or docker, so none can ask the store of a developer.
        start.Environment["PATH"] = "";
        start.Environment["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1";
        return ProcessRunner.Run(start, limit, cancellationToken);
    }
}
