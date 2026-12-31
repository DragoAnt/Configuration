#:property PublishAot=false

// Proves that a packed DragoAnt.Configuration.Expressions works in the samples.
// Exit code 0: every check passed. 1: a check failed. 2: the arguments are wrong.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

const string package = "DragoAnt.Configuration.Expressions";

var needsDocker = args.Contains("--docker");
if (args.Where(each => each != "--docker").ToArray() is not [var version, var folder])
{
    Console.Error.WriteLine("Usage: dotnet run samples/check.cs -- <version> <folder with packages> [--docker]");
    return 2;
}

var clock = Stopwatch.StartNew();
var temp = Directory.CreateTempSubdirectory("samples-check-");
try
{
    var packages = Path.GetFullPath(folder);
    var file = Path.Combine(packages, $"{package}.{version}.nupkg");
    if (!File.Exists(file))
        throw new CheckException($"The package does not exist: {file}");

    var tools = new Tools(SamplesFolder(), version, packages);
    var hasDocker = await Containers.IsDockerThere(tools);
    if (!hasDocker && needsDocker)
        throw new CheckException("Docker with Linux containers is not there, and --docker needs it.");

    await tools.DotNet("build", "Samples.slnx", "-c", "Release", "-m:2", "--nologo");
    CheckRestoredPackage(tools.Folder, version, file);
    Report($"the samples build with {version}");

    List<Task> checks = [CheckConsole(tools), CheckTests(tools)];
    if (hasDocker)
        checks.Add(Containers.Check(tools, Path.Combine(temp.FullName, "publish"), Report));
    await WaitForAll(checks, tools);

    Console.WriteLine(hasDocker ? "All checks passed." : "All checks passed. The container part was skipped: Docker is not there.");
    return 0;
}
catch (CheckException error)
{
    Console.Error.WriteLine($"FAILED: {error.Message}");
    return 1;
}
finally
{
    temp.Delete(recursive: true);
}

void Report(string text) => Console.WriteLine($"ok after {clock.Elapsed.TotalSeconds:0} s: {text}");

static string SamplesFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(Path.GetFullPath(path))!;

// NuGet does not read the folder when its cache already has this version.
static void CheckRestoredPackage(string samples, string version, string file)
{
    using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(samples, "Console", "obj", "project.assets.json")));
    var restored = assets.RootElement.GetProperty("libraries").GetProperty($"{package}/{version}").GetProperty("sha512").GetString();
    if (restored != Convert.ToBase64String(SHA512.HashData(File.ReadAllBytes(file))))
        throw new CheckException($"The NuGet cache has another package with the version {version}. Pack with a new version.");
}

// The first problem stops the other checks, and they still clean up.
static async Task WaitForAll(List<Task> checks, Tools tools)
{
    await foreach (var check in Task.WhenEach(checks))
    {
        if (check.IsCompletedSuccessfully)
            continue;
        tools.Stop();
        await Task.WhenAll(checks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await check;
    }
}

async Task CheckConsole(Tools tools)
{
    var output = await tools.DotNet(Path.Combine("Console", "bin", "Release", "net10.0", "Console.dll"));
    Expect.Same("the output of the console", "retail-abc-50\nhttps://orders-abc-50.contoso.example", output);
    Report("the console prints the two values");
}

async Task CheckTests(Tools tools)
{
    await tools.DotNet("test", "--solution", "Samples.slnx", "-c", "Release", "--no-build");
    Report("the tests pass");
}

internal sealed class CheckException(string message) : Exception(message);

internal sealed record Result(int ExitCode, string Output);

internal static class Expect
{
    public static void Same(string what, string expected, string actual)
    {
        if (actual.ReplaceLineEndings("\n").Trim() != expected)
            throw new CheckException($"{what} is wrong.\nExpected:\n{expected}\nActual:\n{actual}");
    }
}

/// <summary>Runs the commands in the folder of the samples, with the package to check.</summary>
internal sealed class Tools(string folder, string version, string packages)
{
    // A build or an image can need a download.
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _stop = new();

    public string Folder => folder;

    public CancellationToken Stopped => _stop.Token;

    public void Stop() => _stop.Cancel();

    public Task<string> DotNet(params string[] arguments) =>
        MustRun(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet", arguments);

    public Task<string> Docker(params string[] arguments) => MustRun("docker", arguments);

    public async Task<Result> Run(string command, string[] arguments, TimeSpan limit, CancellationToken stopped)
    {
        var start = new ProcessStartInfo(command, arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };

        // They belong to the SDK that runs this file.
        foreach (var name in start.Environment.Keys.Where(name => name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(name);

        // MSBuild reads an environment variable as a property.
        start.Environment["ExpressionsVersion"] = version;
        start.Environment["RestoreAdditionalProjectSources"] = packages;
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stopped);
        end.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(end.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            stopped.ThrowIfCancellationRequested();
            throw new CheckException($"This command did not end in {limit.TotalSeconds} s: {command} {string.Join(' ', arguments)}");
        }

        return new(process.ExitCode, await output + await error);
    }

    private async Task<string> MustRun(string command, string[] arguments)
    {
        var result = await Run(command, arguments, Limit, Stopped);
        return result.ExitCode == 0
            ? result.Output
            : throw new CheckException($"{command} {string.Join(' ', arguments)}\nended with the exit code {result.ExitCode}:\n{result.Output}");
    }
}

/// <summary>Runs the published web application in its image.</summary>
internal static class Containers
{
    private const string Settings = """{"database":"retail","orders":"https://orders.contoso.example","login":"retail-app"}""";

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static async Task<bool> IsDockerThere(Tools tools)
    {
        try
        {
            var result = await tools.Run("docker", ["version", "--format", "{{.Server.Os}}"], Limit, tools.Stopped);
            return result.ExitCode == 0 && result.Output.Trim() == "linux";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public static async Task Check(Tools tools, string publish, Action<string> report)
    {
        var name = $"contoso-samples-{Guid.NewGuid():N}";
        string[] containers = [$"{name}-plain", $"{name}-expression"];
        try
        {
            await tools.DotNet("publish", "Web/Web.csproj", "-c", "Release", "--no-build", "-o", publish);
            await tools.Docker("build", "-t", name, "-f", Path.Combine("Web", "Dockerfile"), publish);
            report("the image is built");
            await Task.WhenAll(CheckPlain(tools, name, containers[0], report), CheckExpression(tools, name, containers[1], report));
        }
        finally
        {
            await Remove(tools, ["rm", "--force", .. containers]);
            await Remove(tools, ["image", "rm", "--force", name]);
        }
    }

    private static async Task Remove(Tools tools, string[] arguments)
    {
        var result = await tools.Run("docker", arguments, Limit, CancellationToken.None);
        if (result.ExitCode != 0)
            Console.Error.WriteLine($"The cleanup failed: docker {string.Join(' ', arguments)}\n{result.Output}");
    }

    private static async Task CheckPlain(Tools tools, string image, string container, Action<string> report)
    {
        await tools.Docker("run", "--detach", "--name", container, "--publish", "127.0.0.1::8080", image);
        var address = (await tools.Docker("port", container, "8080")).Trim();
        Expect.Same("the answer of the container", Settings, await Ask(tools, container, $"http://{address}/settings"));
        report("the container answers with plain values");
    }

    private static async Task<string> Ask(Tools tools, string container, string address)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < Limit; await Task.Delay(250, tools.Stopped))
        {
            try
            {
                return await client.GetStringAsync(address, tools.Stopped);
            }
            catch (Exception error) when (error is HttpRequestException or TaskCanceledException)
            {
                // The application is not ready yet.
            }
        }

        var log = await tools.Run("docker", ["logs", container], Limit, tools.Stopped);
        throw new CheckException($"The container does not answer:\n{log.Output}");
    }

    private static async Task CheckExpression(Tools tools, string image, string container, Action<string> report)
    {
        string[] arguments = ["run", "--name", container, "--env", "Database=retail-~{branch}", image];
        var result = await tools.Run("docker", arguments, Limit, tools.Stopped);
        if (result.ExitCode == 0)
            throw new CheckException($"The container with an expression must not end with the exit code 0:\n{result.Output}");
        if (!result.Output.Contains("Database: ~{branch} is not allowed") || !result.Output.Contains("/errors/#not-local"))
            throw new CheckException($"The log of the container with an expression does not have the error:\n{result.Output}");
        report($"the container with an expression ends with the exit code {result.ExitCode} and the error");
    }
}
