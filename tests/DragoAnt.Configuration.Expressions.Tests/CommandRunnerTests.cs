using System.Diagnostics;
using System.Globalization;
#if NETFRAMEWORK
using System.Reflection;
using System.Text;
#endif

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class CommandRunnerTests : IDisposable
{
    private const int OutputLimit = 16 * 1024 * 1024;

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

    // The argument after the hostile one shows that nothing leaks into it.
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a b")]
    [InlineData("\"")]
    [InlineData("a\"b")]
    [InlineData("\"a b\"")]
    [InlineData(@"a\")]
    [InlineData(@"a b\")]
    [InlineData(@"a b\\")]
    [InlineData("a\\\"b")]
    [InlineData("a\\\\\"b c")]
    [InlineData(@"\\contoso\a folder\")]
    [InlineData("--x=\"1 2\"")]
    [InlineData("a\tb")]
    [InlineData("a\nb")]
    [InlineData("a\r\nb")]
    [InlineData("a\vb")]
    [InlineData("%PATH%")]
    [InlineData("a&b|c>d<e^f")]
    [InlineData("$(x) `x` ${x} 'x'")]
    [InlineData("*.dll")]
    [InlineData("@file")]
    [InlineData("é€😀 пароль")]
    public void A_hostile_argument_arrives_exactly(string argument) =>
        Context().RunCommand(Probe.File, "repeat", argument, "1").Should().Be(argument);

#if NETFRAMEWORK
    [Theory]
    [InlineData(false, "0")]
    [InlineData(true, "3")]
    public void Known_limit_with_a_console_in_utf8_the_input_of_a_command_is_a_byte_order_mark(bool isUtf8, string length)
    {
        // Process.Start writes it itself. The field is changed and not the property, which would change the console.
        var encoding = typeof(Console).GetField("_inputEncoding", BindingFlags.NonPublic | BindingFlags.Static)!;
        var before = encoding.GetValue(null);
        encoding.SetValue(null, isUtf8 ? Encoding.UTF8 : Encoding.ASCII);
        try
        {
            Context().RunCommand(Probe.File, "input").Should().Be(length);
        }
        finally
        {
            encoding.SetValue(null, before);
        }
    }
#else
    [Fact]
    public void The_input_of_a_command_is_empty() => Context().RunCommand(Probe.File, "input").Should().Be("0");
#endif

    [Fact]
    public void An_exit_code_that_is_not_zero_gives_no_value()
    {
        Context().RunCommand(Probe.File, "exit", "3").Should().BeNull();
        Context().RunCommand(Probe.File, "exit", "0").Should().Be("output");
    }

    [Fact]
    public void The_exit_code_can_be_read_with_both_outputs_unchanged()
    {
        using var command = new FakeCommand("contoso", arguments => new(int.Parse(arguments[0], CultureInfo.InvariantCulture), "out \n", "error\n"));

        CommandRunner.RunWithExitCode(Context(), command.File, ["0"]).Should().Be(new CommandResult(0, "out \n", "error\n"));
        CommandRunner.RunWithExitCode(Context(), command.File, ["44"]).Should().Be(new CommandResult(44, "out \n", "error\n"));
    }

    [Fact]
    public void A_large_output_does_not_block()
    {
        const int length = 1024 * 1024;

        var output = Context().RunCommand(Probe.File, "large", length.ToString(CultureInfo.InvariantCulture));

        output!.Length.Should().Be(length);
    }

    [Fact]
    public void An_output_of_16_megabytes_is_the_largest()
    {
        Context().RunCommand(Probe.File, "repeat", "x", $"{OutputLimit}")!.Length.Should().Be(OutputLimit);

        var run = () => Context().RunCommand(Probe.File, "repeat", "x", $"{OutputLimit + 1}");

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"'{Probe.File}' wrote more than 16 MB").And.Contain("Fix: ");
    }

    // The output arrives after the end of the command, as the last bytes in a pipe can.
    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    public void Too_much_output_is_the_same_error_for_every_exit_code(string exitCode)
    {
        var run = () => Context().RunCommand(Probe.File, "late", exitCode, Path.Combine(_temp.Path, "ready.txt"));

        run.Should().Throw<ExpressionException>().Which.Message.Should().Contain("wrote more than 16 MB");
    }

    [Theory]
    [InlineData("output")]
    [InlineData("error")]
    public async Task A_command_that_writes_too_much_is_stopped(string stream)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var file = Path.Combine(_temp.Path, "id.txt");
        using var source = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        source.CancelAfter(TimeSpan.FromMinutes(5));

        // The command sleeps for ten minutes after 17 MB.
        var run = () => CommandRunner.RunWithExitCode(new(null, source.Token), Probe.File, ["fill", stream, "17", file]);

        run.Should().Throw<ExpressionException>().Which.Message.Should().Contain("wrote more than 16 MB");
        await Probe.WaitForEnd(await Probe.ReadProcessId(file, cancellation), cancellation);
    }

    [Fact]
    public void The_command_runs_in_the_content_root()
    {
        const string name = "做好事 пароль";
        var root = Directory.CreateDirectory(Path.Combine(_temp.Path, name)).FullName;

        Context(root).RunCommand(Probe.File, "folder").Should().EndWith(Path.Combine(Path.GetFileName(_temp.Path), name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_content_root_the_command_runs_in_its_own_folder(string? root) =>
        Context(root).RunCommand(Probe.File, "folder").Should().Be(Probe.Folder);

    [Theory]
    [InlineData("contoso-missing")]
    [InlineData("./contoso-missing")]
    [InlineData("contoso|missing")]
    public void A_missing_command_is_an_error_with_its_name(string name)
    {
        var run = () => Context().RunCommand(name);

        var error = run.Should().Throw<ExpressionException>().Which;
        error.Keys.Should().BeEmpty();
        error.Message.Should().Contain($"'{name}'").And.Contain("Fix: ").And.Contain("Docs: ");
    }

    [Fact]
    public void A_file_that_cannot_be_started_is_an_error_with_the_command_and_the_file()
    {
        var name = Path.Combine(_temp.Path, "contoso");
        var file = _temp.Add(OperatingSystem.IsWindows() ? "contoso.exe" : "contoso");

        var run = () => Context().RunCommand(name);

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"the command '{name}' cannot be started").And.Contain($"'{file}'").And.Contain("Fix: ");
    }

    // Windows allows 32,767 characters for all arguments, Linux 128 KB for one.
    [Fact]
    public void A_command_line_that_is_too_long_is_an_error_that_says_so()
    {
        var run = () => Context().RunCommand(Probe.File, "print", new string('x', 2 * 1024 * 1024));

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"the arguments for the command '{Probe.File}' are too long").And.Contain("Fix: ").And
            .NotContain("cannot be started").And.NotContain("xxx");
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
        var context = new ExpressionContext(null, source.Token);

        var run = Task.Run(() => context.RunCommand(Probe.File, mode, file), cancellation);
        var id = await Probe.ReadProcessId(file, cancellation);
        Probe.IsRunning(id).Should().BeTrue();
        await source.CancelAsync();

        var wait = () => run.WaitAsync(TimeSpan.FromMinutes(2), cancellation);
        await wait.Should().ThrowAsync<OperationCanceledException>();
        await Probe.WaitForEnd(id, cancellation);
    }

    [Fact]
    public void A_cancelled_token_starts_nothing()
    {
        var file = Path.Combine(_temp.Path, "id.txt");
        var context = new ExpressionContext(null, new CancellationToken(canceled: true));

        var run = () => context.RunCommand(Probe.File, "sleep", file);

        run.Should().Throw<OperationCanceledException>();
        File.Exists(file).Should().BeFalse();
    }

    [Fact]
    public async Task A_child_that_holds_the_output_does_not_stop_the_result()
    {
        var cancellation = TestContext.Current.CancellationToken;
        var file = Path.Combine(_temp.Path, "id.txt");
        var watch = Stopwatch.StartNew();

        // Without a time limit: it could kill the probe before the child wrote its id. The child sleeps for ten minutes.
        var output = Context().RunCommand(Probe.File, "leave", file);

        var elapsed = watch.Elapsed;
        var id = await Probe.ReadProcessId(file, cancellation);
        try
        {
            output.Should().Be("output");
            elapsed.Should().BeLessThan(TimeSpan.FromMinutes(5));
            Probe.IsRunning(id).Should().BeTrue();
        }
        finally
        {
            await Probe.Stop(id, cancellation);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("3")]
    public async Task A_child_that_is_left_behind_does_not_fill_the_memory(string exitCode)
    {
        const long limit = 100 * 1024 * 1024;
        var cancellation = TestContext.Current.CancellationToken;
        var file = Path.Combine(_temp.Path, "id.txt");

        Run();

        // The child writes its id after 100 MB on each stream, which is 200 MB of text in memory.
        var id = await Probe.ReadProcessId(file, cancellation);
        try
        {
            GC.GetTotalMemory(forceFullCollection: true).Should().BeLessThan(limit);
        }
        finally
        {
            await Probe.Stop(id, cancellation);
        }

        void Run()
        {
            try
            {
                Context().RunCommand(Probe.File, "flood", exitCode, file);
            }
            catch (ExpressionException error) when (error.Message.Contains("wrote more than 16 MB"))
            {
                // A fast child reaches the limit while the runner still waits for the pipes.
            }
        }
    }

    [Fact]
    public async Task Output_that_fills_the_buffer_is_not_lost_when_a_child_holds_the_pipe()
    {
        const int characters = 2048;
        var cancellation = TestContext.Current.CancellationToken;
        var file = Path.Combine(_temp.Path, "id.txt");

        // Two bytes for each character: 4096 bytes, which is one full buffer.
        var output = Context().RunCommand(Probe.File, "hold", "é", $"{characters}", file);

        await Probe.Stop(await Probe.ReadProcessId(file, cancellation), cancellation);
        output.Should().Be(new string('é', characters));
    }

    [Fact]
    public void A_character_can_be_split_between_two_reads()
    {
        const int count = 100_000;

        // Three bytes for each character, so a buffer of 4096 bytes ends inside one.
        Context().RunCommand(Probe.File, "repeat", "€", $"{count}").Should().Be(new string('€', count));
    }

    // With a reader that stops at the wrong byte, the command would wait for ever for a place in the pipe.
    [Theory]
    [InlineData("70E9", 0)]
    [InlineData("E9", 1024 * 1024)]
    public void Output_that_is_not_utf8_is_an_error(string output, int more)
    {
        var run = () => Context().RunCommand(Probe.File, "bytes", output, "", $"{more}");

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("is not text in UTF-8").And.Contain(Probe.Name).And.Contain("Fix: ").And.NotContain("\uFFFD");
    }

    [Fact]
    public void An_error_text_that_is_not_utf8_does_not_break_the_output() =>
        CommandRunner.RunWithExitCode(Context(), Probe.File, ["bytes", "C3BC", "E9", "0"]).Output.Should().Be("ü");

    [Fact]
    public void A_content_root_that_does_not_exist_is_an_error_with_its_name()
    {
        var root = Path.Combine(_temp.Path, "missing");

        var run = () => Context(root).RunCommand(Probe.File, "folder");

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain($"the content root '{root}' is not an existing folder").And.Contain("o.ContentRoot").And.EndWith("#content-root");
    }

    [Fact]
    public void A_relative_content_root_is_an_error()
    {
        var run = () => Context(".").RunCommand(Probe.File, "folder");

        run.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("the content root is not an absolute path").And.Contain("o.ContentRoot").And.EndWith("#content-root");
    }

    [Fact]
    public void A_byte_order_mark_is_not_a_part_of_the_output() =>
        Context().RunCommand(Probe.File, "repeat", "\uFEFFa", "1").Should().Be("a");

    private static ExpressionContext Context(string? root = null) => new(root, TestContext.Current.CancellationToken);
}
