using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class EnvironmentExtensionTests : IDisposable
{
    private const string Secret = LocalValues<EnvironmentExtension>.Secret;
    private const int SizeLimit = 1024 * 1024;

    private readonly TempFolder _temp = new();
    private readonly LocalValues<EnvironmentExtension> _values;

    public EnvironmentExtensionTests() => _values = new(_temp.Path);

    public void Dispose()
    {
        _values.Dispose();
        _temp.Dispose();
    }

    [Fact]
    public void The_names_are_the_names_in_a_value()
    {
        EnvironmentExtension.Names.Env.Should().Be("env");
        EnvironmentExtension.Names.File.Should().Be("file");
        EnvironmentExtension.Names.User.Should().Be("user");
        EnvironmentExtension.Names.Machine.Should().Be("machine");
    }

    [Fact]
    public void Env_reads_a_variable()
    {
        var name = NewName();
        using var variable = new ProcessVariable(name, "ab;cd");

        _values.Read($"Password=~{{env({name}) | conn}}").Should().Be("Password=\"ab;cd\"");
    }

    [Fact]
    public void A_missing_variable_has_no_value()
    {
        var name = NewName();

        _values.Read($"~{{env({name}) ?? dev}}").Should().Be("dev");
        _values.Fail($"~{{env({name})}}").Should().Contain("has no value");
    }

    [Fact]
    public void An_empty_variable_is_an_empty_text()
    {
        var name = NewName();
        using var variable = new ProcessVariable(name, "");

        _values.Read($"[~{{env({name}) ?? dev}}]").Should().Be("[]");
    }

    [Fact]
    public void User_and_machine_come_from_the_system()
    {
        _values.Read("~{user}").Should().Be(Environment.UserName);
        _values.Read("~{machine}").Should().Be(Environment.MachineName.ToLowerInvariant());
    }

    [Fact]
    public void A_relative_path_starts_at_the_content_root()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, "keys"));
        Write("keys/db.txt", "pwd"u8);

        _values.Read("~{file(keys/db.txt)}").Should().Be("pwd");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_content_root_only_an_absolute_path_works(string? root)
    {
        var file = Write("db.txt", "pwd"u8);
        using var values = new LocalValues<EnvironmentExtension>(root);

        values.Read($"~{{file('{file}')}}").Should().Be("pwd");
        values.Fail("~{file('hunter2.txt') ?? dev}").Should().Contain("the content root is not set").And.Contain("o.ContentRoot");
    }

    [Fact]
    public void A_relative_content_root_is_an_error()
    {
        using var values = new LocalValues<EnvironmentExtension>(Secret);

        values.Fail("~{file(db.txt) ?? dev}").Should().Contain("not an absolute path").And.Contain("o.ContentRoot");
    }

    [Fact]
    public void A_path_without_a_drive_uses_the_drive_of_the_content_root()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows has drives.");
        var file = Write("db.txt", "pwd"u8);

        _values.Read($"~{{file('{file[2..]}')}}").Should().Be("pwd");

        var onCurrentDrive = typeof(EnvironmentExtensionTests).Assembly.Location[2..];
        using var values = new LocalValues<EnvironmentExtension>($@"{FindMissingDrive()}\app");
        values.Fail($"~{{file('{onCurrentDrive}') ?? dev}}").Should().Contain("is not an existing folder");
    }

    [Fact]
    public void A_content_root_that_does_not_exist_is_an_error_only_for_a_relative_path()
    {
        var file = Write("db.txt", "pwd"u8);
        var root = Path.Combine(_temp.Path, "missing");
        using var values = new LocalValues<EnvironmentExtension>(root);

        values.Read($"~{{file('{file}')}}").Should().Be("pwd");
        values.Fail("~{file(db.txt) ?? dev}").Should()
            .Contain($"the content root '{root}' is not an existing folder").And.Contain("o.ContentRoot");
    }

    [Theory]
    [InlineData("db.txt")]
    [InlineData("missing/db.txt")]
    [InlineData("other.txt/db.txt")]
    [InlineData("other.txt/keys/db.txt")]
    [InlineData("other.txt/")]
    public void A_missing_file_or_folder_has_no_value(string path)
    {
        Write("other.txt", "hunter2"u8);

        _values.Read($"~{{file({path}) ?? dev}}").Should().Be("dev");
        _values.Fail($"~{{file({path})}}").Should().Contain("has no value");
    }

    [Fact]
    public void A_folder_is_an_error()
    {
        Directory.CreateDirectory(Path.Combine(_temp.Path, Secret));

        _values.Fail("~{file('hunter2') ?? dev}").Should().Contain("the path is a folder");
    }

    [Fact]
    public void A_locked_file_is_an_error()
    {
        using var locked = new FileStream(Write("hunter2.txt", "hunter2"u8), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        _values.Fail("~{file('hunter2.txt') ?? dev}").Should().Contain("the file cannot be read").And.Contain("locks it");
    }

    [Fact]
    public void A_file_without_access_is_an_error()
    {
        Deny(Write("hunter2.txt", "hunter2"u8));

        _values.Fail("~{file('hunter2.txt') ?? dev}").Should().Contain("the file cannot be read").And.Contain("the right to read it");
    }

    [Fact]
    public void A_file_that_another_program_writes_can_be_read()
    {
        using var open = new FileStream(Write("db.txt", "pwd"u8), FileMode.Open, FileAccess.Write, FileShare.ReadWrite);

        _values.Read("~{file(db.txt)}").Should().Be("pwd");
    }

    [Theory]
    [InlineData("pwd", "pwd")]
    [InlineData("pwd\n", "pwd")]
    [InlineData("pwd\r\n", "pwd")]
    [InlineData("pwd\n\n", "pwd\n")]
    [InlineData("pwd \r", "pwd \r")]
    [InlineData("\n", "")]
    [InlineData("", "")]
    public void Only_the_last_line_break_is_removed(string text, string expected)
    {
        Write("db.txt", Encoding.UTF8.GetBytes(text));

        _values.Read("~{file(db.txt) ?? dev}").Should().Be(expected);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void A_byte_order_mark_gives_the_encoding_and_is_removed(string name)
    {
        var encoding = Encoding.GetEncoding(name);
        Write("db.txt", [.. encoding.GetPreamble(), .. encoding.GetBytes("pwd-ü\r\n")]);

        _values.Read("~{file(db.txt)}").Should().Be("pwd-ü");
    }

    [Theory]
    [InlineData("utf-8", false, "FC")]
    [InlineData("utf-8", true, "FC")]
    [InlineData("utf-16", true, "68")]
    [InlineData("utf-16", true, "00D8")]
    [InlineData("utf-16BE", true, "D800")]
    [InlineData("utf-16", false, "")]
    [InlineData("utf-32", true, "")]
    [InlineData("utf-32BE", true, "")]
    [InlineData("utf-32", false, "")]
    public void A_file_that_is_not_text_is_an_error(string name, bool hasMark, string end)
    {
        var encoding = Encoding.GetEncoding(name);
        Write("db.txt", [.. hasMark ? encoding.GetPreamble() : [], .. encoding.GetBytes(Secret), .. Convert.FromHexString(end)]);

        _values.Fail("~{file(db.txt) ?? dev}").Should().Contain("the file is not text");
    }

    [Fact]
    public async Task A_file_that_blocks_ends_with_the_timeout()
    {
        var cancellation = TestContext.Current.CancellationToken;
        using var pipe = new SilentPipe(_temp.Path);
        using var values = new LocalValues<EnvironmentExtension>(
            _temp.Path,
            env => env.FunctionTimeout = TimeSpan.FromMilliseconds(200));

        var fail = Task.Run(() => values.Fail($"~{{file('{pipe.File}') ?? dev}}"), cancellation);

        var message = await fail.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
#if NETFRAMEWORK
        // It does not open a pipe as a file, so there is nothing to wait for.
        message.Should().Contain("the file cannot be read");
#else
        message.Should().Contain("took longer than 0.2 s");
#endif
    }

    [Theory]
    [InlineData("a|b")]
    [InlineData("<a>")]
    [InlineData("db?.txt")]
    [InlineData(@"\\localhost\contoso-missing\db.txt")]
    public void A_path_that_windows_cannot_open_is_an_error_about_the_path(string path)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses these paths.");

        _values.Fail($"~{{file('{path}') ?? dev}}").Should()
            .Contain("its path is wrong or cannot be reached").And.NotContain("the right to read").And.NotContain("locks");
    }

    [Fact]
    public void A_named_stream_of_a_missing_file_is_a_missing_file_but_dotnet_framework_refuses_it()
    {
        const string text = "~{file('ab:c') ?? dev}";
#if NETFRAMEWORK
        _values.Fail(text).Should().Contain("the file cannot be read");
#else
        _values.Read(text).Should().Be("dev");
#endif
    }

    [Fact]
    public void A_file_of_one_megabyte_is_the_largest()
    {
        var text = string.Concat(Enumerable.Repeat(Secret, (SizeLimit / Secret.Length) + 1));
        Write("large.txt", Encoding.UTF8.GetBytes(text[..SizeLimit]));
        Write("larger.txt", Encoding.UTF8.GetBytes(text[..(SizeLimit + 1)]));

        _values.Read("~{file(large.txt)}").Should().HaveLength(SizeLimit);
        _values.Fail("~{file(larger.txt) ?? dev}").Should().Contain("larger than 1 MB");
    }

    [Fact]
    public void A_result_is_not_logged()
    {
        var name = NewName();
        using var variable = new ProcessVariable(name, Secret);
        Write("db.txt", "hunter2"u8);

        _values.Read($"~{{env({name})}}~{{file(db.txt)}}").Should().Be(Secret + Secret);

        _values.Log.Should().HaveCount(2).And.NotContain(entry => entry.Contains(Secret));
    }

    private static string NewName() => $"CONTOSO_{Guid.NewGuid():N}";

    private static string FindMissingDrive() => Enumerable.Range('D', 'Z' - 'D' + 1)
        .Select(letter => $"{(char)letter}:")
        .Except(Directory.GetLogicalDrives().Select(drive => drive[..2]))
        .First();

    private string Write(string name, ReadOnlySpan<byte> bytes)
    {
        var file = Path.Combine(_temp.Path, name);
        using var stream = File.Create(file);
        stream.Write(bytes);
        return file;
    }

    private static void Deny(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            DenyOnWindows(file);
            return;
        }

        Assert.SkipWhen(Environment.IsPrivilegedProcess, "Root can read every file.");
        File.SetUnixFileMode(file, UnixFileMode.None);
    }

    [SupportedOSPlatform("windows")]
    private static void DenyOnWindows(string file)
    {
        using var user = WindowsIdentity.GetCurrent();
        var security = new FileSecurity();
        security.AddAccessRule(new(user.User!, FileSystemRights.ReadData, AccessControlType.Deny));
        new FileInfo(file).SetAccessControl(security);
    }
}
