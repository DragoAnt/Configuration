namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class KubernetesTests : IDisposable
{
    private const string Variable = "KUBECONFIG";

    private readonly TempFolder _temp = new();
    private readonly string? _before = Environment.GetEnvironmentVariable(Variable);
    private readonly SettingReader<KubernetesExtension> _reader = new();

    public KubernetesTests() => Environment.SetEnvironmentVariable(Variable, ConfigFile);

    private string ConfigFile => Path.Combine(_temp.Path, "config");

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Variable, _before);
        _temp.Dispose();
    }

    [KubectlFact]
    public void The_current_context_and_its_namespace_are_read()
    {
        Write("dev");

        _reader.Read("~{kube(context)}/~{kube(namespace)}").Should().Be("dev/abc-50");
    }

    [KubectlFact]
    public void A_context_without_a_namespace_has_the_default_one()
    {
        Write("plain");
        _reader.Read("~{kube(context)}/~{kube(namespace)}").Should().Be("plain/default");

        Write("empty");
        _reader.Read("~{kube(context)}/~{kube(namespace)}").Should().Be("empty/default");
    }

    [KubectlFact]
    public void Without_a_usable_current_context_both_are_an_error()
    {
        FailBoth();

        Write("");
        FailBoth();

        Write("hunter2");
        FailBoth();

        File.WriteAllText(ConfigFile, "hunter2: [");
        FailBoth();

        void FailBoth()
        {
            foreach (var part in new[] { "namespace", "context" })
            {
                _reader.Fail($"~{{kube({part})}}").Should()
                    .Contain("kubectl shows no current context").And.Contain("kubectl config use-context");
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("hunter2")]
    [InlineData("Namespace")]
    [InlineData("cluster")]
    public void Another_argument_is_an_error_that_names_both(string part) =>
        _reader.Fail($"~{{kube('{part}')}}").Should().Contain("~{kube(namespace)}").And.Contain("~{kube(context)}");

    private void Write(string current) => File.WriteAllText(ConfigFile, $$"""
        apiVersion: v1
        kind: Config
        current-context: "{{current}}"
        clusters:
        - name: contoso
          cluster:
            server: https://127.0.0.1:1
        users:
        - name: contoso
          user:
            token: hunter2
        contexts:
        - name: other
          context: { cluster: contoso, user: contoso, namespace: other }
        - name: plain
          context: { cluster: contoso, user: contoso }
        - name: empty
          context: { cluster: contoso, user: contoso, namespace: "" }
        - name: dev
          context: { cluster: contoso, user: contoso, namespace: abc-50 }
        """);
}
