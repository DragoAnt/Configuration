namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class CommandFinderTests : IDisposable
{
    private const string Extensions = ".COM;.EXE;.BAT;.CMD";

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
        CommandFinder.Find(Probe.Name, $"{_first.Path}{Path.PathSeparator}{Probe.Folder}", Extensions)
            .Should().BeEquivalentTo(Probe.File);

    [Fact]
    public void An_absolute_path_is_used_as_it_is()
    {
        CommandFinder.Find(Probe.File, null, Extensions).Should().Be(Probe.File);
        CommandFinder.Find(Path.Combine(_first.Path, "missing"), null, Extensions).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_path_nothing_is_found(string? path) =>
        CommandFinder.Find(Probe.Name, path, Extensions).Should().BeNull();

    [Fact]
    public void A_relative_folder_in_path_is_ignored()
    {
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Probe.Folder);
        Assert.SkipWhen(Path.IsPathRooted(relative), "The probe is on another drive.");
        File.Exists(Path.Combine(relative, Path.GetFileName(Probe.File))).Should().BeTrue();

        CommandFinder.Find(Probe.Name, relative, Extensions).Should().BeNull();
    }

    [Fact]
    public void A_name_with_a_folder_is_not_found()
    {
        var parent = Path.GetDirectoryName(Probe.Folder)!;

        CommandFinder.Find($"net10.0/{Path.GetFileName(Probe.File)}", parent, Extensions).Should().BeNull();
    }

    [Theory]
    [InlineData("tool.cmd")]
    [InlineData("tool.BAT")]
    public void A_batch_file_is_not_found_by_its_absolute_path(string name) =>
        CommandFinder.Find(_first.Add(name), null, Extensions).Should().BeNull();

    [Theory]
    [InlineData("tool.bat.")]
    [InlineData("tool.bat ")]
    public void A_batch_file_cannot_hide_behind_a_last_dot_or_space(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows ignores these characters.");
        _first.Add("tool.bat");

        CommandFinder.Find($"{_first.Path}\\{name}", null, Extensions).Should().BeNull();
    }

    [Fact]
    public void A_batch_file_in_path_is_skipped()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "PATHEXT is used only on Windows.");
        _first.Add("tool.cmd");

        CommandFinder.Find("tool", BothFolders, Extensions).Should().BeNull();
        CommandFinder.Find("tool.cmd", BothFolders, Extensions).Should().BeNull();

        var program = _second.Add("tool.exe");
        CommandFinder.Find("tool", BothFolders, Extensions).Should().BeEquivalentTo(program);
    }

    [Fact]
    public void On_windows_a_file_needs_an_extension_of_pathext()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "PATHEXT is used only on Windows.");
        _first.Add("tool");
        _first.Add("tool.txt");
        var program = _second.Add("tool.exe");

        CommandFinder.Find("tool", BothFolders, Extensions).Should().BeEquivalentTo(program);
        CommandFinder.Find("tool.exe", BothFolders, Extensions).Should().BeEquivalentTo(program);
        CommandFinder.Find("tool.txt", BothFolders, Extensions).Should().BeNull();
        CommandFinder.Find("tool", BothFolders, ".COM").Should().BeNull();
        CommandFinder.Find("tool", BothFolders, null).Should().BeEquivalentTo(program);
    }

    [Fact]
    public void On_unix_a_file_must_be_executable()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no execute permission.");
        _first.Add("tool");

        CommandFinder.Find("tool", BothFolders, null).Should().BeNull();
    }
}
