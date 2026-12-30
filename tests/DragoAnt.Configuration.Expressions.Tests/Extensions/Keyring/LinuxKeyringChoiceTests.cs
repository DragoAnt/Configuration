namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Uses the store that the extension chooses itself, so it changes PATH and runs alone.</summary>
[Collection(PathVariableTests.Name)]
public sealed class LinuxKeyringChoiceTests
{
    [Fact]
    public void On_linux_the_extension_uses_secret_tool_from_path()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux uses secret-tool.");
        using var secretTool = new FakeCommand("secret-tool", _ => new(0, "hunter2"));
        using var path = new PathVariable();
        path.PutFirst(secretTool.Folder);
        using var reader = new ExtensionReader<KeyringExtension>();

        reader.Read("~{keyring(contoso, Robin Poe)}").Should().Be("hunter2");

        secretTool.Calls.Should().ContainSingle().Which.Should()
            .Equal("lookup", "--", "service", "contoso", "username", "Robin Poe");
    }
}
