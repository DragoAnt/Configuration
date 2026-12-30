namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Our rules for full paths; on .NET each row is also checked with the real method.</summary>
public sealed class PathCompatibilityTests
{
    private const string OnlyWindows = "Windows has its own rules for paths.";
    private const string OnlyUnix = "Linux and macOS have their own rules for paths.";

    [Theory]
    [InlineData(@"C:\a", true)]
    [InlineData("c:/a", true)]
    [InlineData(@"\\contoso\share", true)]
    [InlineData("//contoso/share", true)]
    [InlineData(@"\\?\C:\a", true)]
    [InlineData(@"\??\C:\a", true)]
    [InlineData("", false)]
    [InlineData("a", false)]
    [InlineData("C:", false)]
    [InlineData("C:a", false)]
    [InlineData(@"\a", false)]
    [InlineData("/a", false)]
    [InlineData(@"1:\a", false)]
    [InlineData(@"..\a", false)]
    public void On_windows_only_a_drive_with_a_folder_or_a_server_is_a_full_path(string path, bool expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);

        IsFull(path).Should().Be(expected);
    }

    [Theory]
    [InlineData("a.txt", @"C:\base\folder\a.txt")]
    [InlineData("a/b.txt", @"C:\base\folder\a\b.txt")]
    [InlineData(@"..\a.txt", @"C:\base\a.txt")]
    [InlineData("", @"C:\base\folder")]
    [InlineData(@"\a.txt", @"C:\a.txt")]
    [InlineData("C:a.txt", @"C:\base\folder\a.txt")]
    [InlineData("c:a.txt", @"C:\base\folder\a.txt")]
    [InlineData("C:", @"C:\base\folder")]
    [InlineData("D:a.txt", @"D:\a.txt")]
    [InlineData(@"D:\x\..\a.txt", @"D:\a.txt")]
    [InlineData(@"\\contoso\share\a.txt", @"\\contoso\share\a.txt")]
    [InlineData("a|b.txt", @"C:\base\folder\a|b.txt")]
    public void On_windows_a_path_starts_at_the_base_folder(string path, string expected)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyWindows);

        FullPath(path, @"C:\base\folder").Should().Be(expected);
    }

    [Theory]
    [InlineData("a.txt", "/base/folder/a.txt")]
    [InlineData("../a.txt", "/base/a.txt")]
    [InlineData("", "/base/folder")]
    [InlineData("/a.txt", "/a.txt")]
    [InlineData("C:a.txt", "/base/folder/C:a.txt")]
    [InlineData(@"\a.txt", @"/base/folder/\a.txt")]
    public void On_unix_a_path_starts_at_the_base_folder(string path, string expected)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), OnlyUnix);

        IsFull(path).Should().Be(path.StartsWith('/'));
        FullPath(path, "/base/folder").Should().Be(expected);
    }

    [Fact]
    public void A_base_folder_that_is_not_a_full_path_is_an_error()
    {
        var get = () => PathCompatibility.GetFullPath("a.txt", "folder");

        get.Should().Throw<ArgumentException>().WithParameterName("basePath");
    }

    private static bool IsFull(string path)
    {
        var result = PathCompatibility.IsPathFullyQualified(path);
#if !NETFRAMEWORK
        Path.IsPathFullyQualified(path).Should().Be(result, "this is the rule of .NET");
#endif
        return result;
    }

    private static string FullPath(string path, string basePath)
    {
        var result = PathCompatibility.GetFullPath(path, basePath);
#if !NETFRAMEWORK
        Path.GetFullPath(path, basePath).Should().Be(result, "this is the rule of .NET");
#endif
        return result;
    }
}
