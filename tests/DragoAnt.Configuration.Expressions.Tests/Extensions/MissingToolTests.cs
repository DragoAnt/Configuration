namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A tool that is not installed is a store that this machine cannot use, and not a store that refused.</summary>
[Collection(PathVariableTests.Name)]
public sealed class MissingToolTests : IDisposable
{
    private readonly TempFolder _empty = new();
    private readonly PathVariable _path = new();

    public MissingToolTests() => _path.Set(_empty.Path);

    public void Dispose()
    {
        _path.Dispose();
        _empty.Dispose();
    }

    [Fact]
    public void Docker_names_its_page() =>
        CheckError(new SettingReader<DockerExtension>().Fail("~{docker(contoso-db, 5432)}"), "docker", "docker");

    [Theory]
    [InlineData("namespace")]
    [InlineData("context")]
    public void Kubectl_names_its_page(string part) =>
        CheckError(new SettingReader<KubernetesExtension>().Fail($"~{{kube({part})}}"), "kubectl", "kubernetes");

    [Fact]
    public void Op_names_its_page() =>
        CheckError(new SettingReader<OnePasswordExtension>().Fail("~{1pass(op://dev/contoso/password)}"), "op", "1password");

    [Theory]
    [InlineData("~{keyring(contoso)}")]
    [InlineData("~{keyring-user(contoso)}")]
    public void Secret_tool_names_its_page(string text)
    {
        var file = Path.Combine(_empty.Path, "secret-tool");
        var reader = new SettingReader<KeyringExtension>(keyring =>
        {
            keyring.Store = (context, service, user) => LinuxKeyring.Read(context, file, service, user);
            keyring.UserStore = (context, service) => LinuxKeyring.ReadUser(context, file, service);
        });

        CheckError(reader.Fail(text), "secret-tool", "keyring");
    }

    [Fact]
    public void A_command_of_an_own_function_keeps_its_code()
    {
        var host = new EvaluatorHost();
        host.Options.AddFunc("own", ctx => ctx.RunCommand("contoso"));

        host.Fail("~{own}").Code.Should().Be("command-not-found");
    }

    private static void CheckError(string message, string command, string page) => message.Should()
        .Contain($"failed: the command '{command}' is not found.").And.Contain("Fix: install ").And
        .Contain($"https://dragoant.github.io/Configuration/{page}/").And.EndWith("#store-unavailable");
}
