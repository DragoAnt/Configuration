using System.Diagnostics;
using System.Globalization;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class CommandRunnerTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_command_is_found_in_path() =>
        Context().RunCommand("dotnet", "--version").Should().MatchRegex(@"^\d+\.\d+\.\d+\S*\z");

    [Fact]
    public void Only_the_last_line_break_is_removed() =>
        Context().RunCommand(Probe.File, "print", "one", "").Should().Be("one\n");

    [Fact]
    public void Arguments_reach_the_command_unchanged() =>
        Context().RunCommand(Probe.File, "print", "a \"b\" c\\", "%PATH% $HOME & |").Should().Be("a \"b\" c\\\n%PATH% $HOME & |");

    [Fact]
    public void An_exit_code_that_is_not_zero_gives_no_value()
    {
        Context().RunCommand(Probe.File, "exit", "3").Should().BeNull();
        Context().RunCommand(Probe.File, "exit", "0").Should().Be("output");
    }

    [Fact]
    public void A_large_output_does_not_block()
    {
        const int length = 1024 * 1024;

        var output = Context().RunCommand(Probe.File, "large", length.ToString(CultureInfo.InvariantCulture));

        output!.Length.Should().Be(length);
    }

    [Fact]
    public void The_command_runs_in_the_content_root() =>
        Context(_temp.Path).RunCommand(Probe.File, "folder").Should().EndWith(Path.GetFileName(_temp.Path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_content_root_the_command_runs_in_its_own_folder(string? root) =>
        Context(root).RunCommand(Probe.File, "folder").Should().Be(Probe.Folder);

    [Theory]
    [InlineData("contoso-missing")]
    [InlineData("./contoso-missing")]
    public void A_missing_command_is_an_error_with_its_name(string name)
    {
        var run = () => Context().RunCommand(name);

        var error = run.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().Equal("A:B");
        error.Message.Should().StartWith("A:B: ").And.Contain($"'{name}'").And.Contain("Fix: ").And.Contain("Docs: ");
    }

    [Fact]
    public void The_application_folder_is_not_searched()
    {
        var name = Path.GetFileNameWithoutExtension(typeof(CommandRunnerTests).Assembly.Location);
        File.Exists(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? $"{name}.exe" : name)).Should().BeTrue();

        var run = () => Context().RunCommand(name, "--help");

        run.Should().Throw<ExpressionException>().Which.Message.Should().Contain(name);
    }

    [Theory]
    [InlineData("sleep")]
    [InlineData("child")]
    public async Task A_cancelled_command_is_stopped_with_its_children(string mode)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var file = Path.Combine(_temp.Path, "id.txt");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var context = new ExpressionContext("A:B", null, source.Token);

        var run = Task.Run(() => context.RunCommand(Probe.File, mode, file), cancellation);
        var id = await ReadProcessId(file, cancellation);
        IsRunning(id).Should().BeTrue();
        await source.CancelAsync();

        var wait = () => run.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
        await wait.Should().ThrowAsync<OperationCanceledException>();
        for (var i = 0; i < 100 && IsRunning(id); i++)
            await Task.Delay(50, cancellation);
        IsRunning(id).Should().BeFalse();
    }

    [Fact]
    public void A_cancelled_token_starts_nothing()
    {
        var file = Path.Combine(_temp.Path, "id.txt");
        var context = new ExpressionContext("A:B", null, new CancellationToken(canceled: true));

        var run = () => context.RunCommand(Probe.File, "sleep", file);

        run.Should().Throw<OperationCanceledException>();
        File.Exists(file).Should().BeFalse();
    }

    private static ExpressionContext Context(string? root = null) => new("A:B", root, TestContext.Current.CancellationToken);

    private static async Task<int> ReadProcessId(string file, CancellationToken cancellation)
    {
        for (var i = 0; i < 600; i++)
        {
            try
            {
                if (int.TryParse(await File.ReadAllTextAsync(file, cancellation), CultureInfo.InvariantCulture, out var id))
                    return id;
            }
            catch (IOException)
            {
                // The command has not written the file yet.
            }

            await Task.Delay(50, cancellation);
        }

        throw new TimeoutException("The command did not start.");
    }

    private static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
