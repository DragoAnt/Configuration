namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class CommandFinderTests : IDisposable
{
    private const string OnlyWindows = "Only Windows finds a command by its extension.";

    private readonly TempFolder _first = new();
    private readonly TempFolder _second = new();

    private string BothFolders => $"{_first.Path}{Path.PathSeparator}{_second.Path}";

    public void Dispose()
    {
        _first.Dispose();
        _second.Dispose();
    }

    [Fact]
    public void A_name_is_found_in_the_folders_of_path() =>
        CommandFinder.Find(Probe.Name, $"{_first.Path}{Path.PathSeparator}{Probe.Folder}").Should().BeEquivalentTo(Probe.File);

    [Fact]
    public void An_absolute_path_is_used_as_it_is()
    {
        CommandFinder.Find(Probe.File, null).Should().Be(Probe.File);
        CommandFinder.Find(Path.Combine(_first.Path, "missing"), null).Should().BeNull();
    }

    [Fact]
    public void On_windows_an_absolute_path_without_an_extension_finds_the_program()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var program = _first.Add("tool.exe");
        _first.Add("other.txt.exe");

        CommandFinder.Find(Path.Combine(_first.Path, "tool"), null).Should().Be(program);
        CommandFinder.Find(Path.Combine(_first.Path, "other.txt"), null).Should().BeNull();
    }

    [Fact]
    public void On_windows_an_absolute_path_prefers_a_program_to_the_file_without_an_extension()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var file = _first.Add("tool");
        CommandFinder.Find(file, null).Should().Be(file);

        var program = _first.Add("tool.exe");
        CommandFinder.Find(file, null).Should().Be(program);

        var command = _first.Add("tool.com");
        CommandFinder.Find(file, null).Should().Be(command);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_path_nothing_is_found(string? path) => CommandFinder.Find(Probe.Name, path).Should().BeNull();

    [Fact]
    public void A_relative_folder_in_path_is_ignored()
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Probe.Folder);
        Assert.SkipWhen(Path.IsPathRooted(relative), "The probe is on another drive.");
        File.Exists(Path.Combine(relative, Path.GetFileName(Probe.File))).Should().BeTrue();

        CommandFinder.Find(Probe.Name, relative).Should().BeNull();
    }

    [Fact]
    public void A_name_with_a_folder_is_not_found()
    {
        var parent = Path.GetDirectoryName(Probe.Folder)!;

        CommandFinder.Find($"net10.0/{Path.GetFileName(Probe.File)}", parent).Should().BeNull();
    }

    [Theory]
    [InlineData("tool.cmd")]
    [InlineData("tool.BAT")]
    public void A_batch_file_is_not_found_by_its_absolute_path(string name) =>
        CommandFinder.Find(_first.Add(name), null).Should().BeNull();

    [Theory]
    [InlineData("tool.bat.")]
    [InlineData("tool.bat ")]
    public void A_batch_file_cannot_hide_behind_a_last_dot_or_space(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows ignores these characters.");
        _first.Add("tool.bat");

        CommandFinder.Find($"{_first.Path}\\{name}", null).Should().BeNull();
    }

    [Theory]
    [InlineData("tool")]
    [InlineData("tool.cmd")]
    [InlineData("tool.bat")]
    [InlineData("tool.vbs")]
    [InlineData("tool.js")]
    [InlineData("tool.txt")]
    public void On_windows_other_files_in_path_are_skipped(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        _first.Add(name);
        CommandFinder.Find("tool", BothFolders).Should().BeNull();
        CommandFinder.Find(name, BothFolders).Should().BeNull();

        var program = _second.Add("tool.exe");

        CommandFinder.Find("tool", BothFolders).Should().BeEquivalentTo(program);
    }

    [Theory]
    [InlineData("tool.exe")]
    [InlineData("tool.com")]
    [InlineData("tool1.2.exe")]
    public void On_windows_a_program_is_found_with_and_without_its_extension(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);
        var program = _second.Add(name);

        CommandFinder.Find(name, BothFolders).Should().BeEquivalentTo(program);
        CommandFinder.Find(Path.GetFileNameWithoutExtension(name), BothFolders).Should().BeEquivalentTo(program);
    }

    [Fact]
    public void On_unix_a_file_must_be_executable()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no execute permission.");
        _first.Add("tool");

        CommandFinder.Find("tool", BothFolders).Should().BeNull();
    }
}
