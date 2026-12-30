using System.Net;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that change variables which every HttpClient of the test process reads run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProxyVariablesGroup
{
    public const string Name = "proxy variables";
}

/// <summary>Our rules for the proxy variables; on .NET each row is also checked with the real class.</summary>
[Collection(ProxyVariablesGroup.Name)]
public sealed class EnvironmentProxyTests
{
    private const string Http = "http://vault.contoso.com:8200/";
    private const string Https = "https://vault.contoso.com/";
    private const string Direct = "direct";

    [Theory]
    [InlineData("HTTP_PROXY=http://proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080")]
    [InlineData("HTTP_PROXY=http://proxy.contoso.com:8080", Https, Direct)]
    [InlineData("HTTPS_PROXY=http://proxy.contoso.com:8080", Https, "http://proxy.contoso.com:8080")]
    [InlineData("HTTPS_PROXY=http://proxy.contoso.com:8080", Http, Direct)]
    [InlineData("ALL_PROXY=http://proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080")]
    [InlineData("ALL_PROXY=http://proxy.contoso.com:8080", Https, "http://proxy.contoso.com:8080")]
    [InlineData("ALL_PROXY=http://all.contoso.com;HTTPS_PROXY=http://proxy.contoso.com:8080", Https, "http://proxy.contoso.com:8080")]
    [InlineData("HTTP_PROXY=proxy.contoso.com", Http, "http://proxy.contoso.com:80")]
    [InlineData("HTTP_PROXY=proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080")]
    [InlineData("HTTP_PROXY=http://proxy.contoso.com:8080/path", Http, "http://proxy.contoso.com:8080")]
    [InlineData("HTTP_PROXY=http://Robin%20Poe:a%3Ab@proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080 Robin Poe a:b")]
    [InlineData("HTTP_PROXY=http://robin:a:b@proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080 robin a:b")]
    [InlineData("HTTP_PROXY=http://robin@proxy.contoso.com:8080", Http, "http://proxy.contoso.com:8080 robin ")]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=vault.contoso.com", Http, Direct)]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=VAULT.contoso.com", Http, Direct)]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=a.contoso.com, vault.contoso.com", Http, Direct)]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=.contoso.com", Http, Direct)]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=.vault.contoso.com", Http, Direct)]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=contoso.com", Http, "http://p:1")]
    [InlineData("HTTP_PROXY=http://p:1;NO_PROXY=.toso.com", Http, "http://p:1")]
    [InlineData("HTTP_PROXY=http://p:1", "http://localhost:8200/", "http://p:1")]
    [InlineData("HTTP_PROXY=http://p:1", "http://127.0.0.1:8200/", "http://p:1")]
    public void The_variables_choose_the_proxy(string variables, string address, string expected)
    {
        var values = variables.Split(';').Select(each => each.Split(['='], 2)).ToDictionary(each => each[0], each => each[1]);
        var target = new Uri(address);

        Describe(EnvironmentProxy.Find(name => values.TryGetValue(name, out var value) ? value : null)!, target).Should().Be(expected);
#if !NETFRAMEWORK
        Describe(ProxyOfRuntime(values)!, target).Should().Be(expected, "this is the rule of .NET");
#endif
    }

    [Theory]
    [InlineData("NO_PROXY=vault.contoso.com")]
    [InlineData("HTTP_PROXY=")]
    [InlineData("HTTP_PROXY=http://")]
    public void Without_a_proxy_the_one_of_the_system_counts(string variable)
    {
        var values = new Dictionary<string, string> { [variable.Split('=')[0]] = variable.Split('=')[1] };

        EnvironmentProxy.Find(name => values.TryGetValue(name, out var value) ? value : null).Should().BeNull();
#if !NETFRAMEWORK
        ProxyOfRuntime(values).Should().BeNull("this is the rule of .NET");
#endif
    }

#if NETFRAMEWORK
    [Fact]
    public async Task On_dotnet_framework_a_request_goes_through_the_proxy_of_the_variable()
    {
        const string variable = "HTTP_PROXY";
        await using var proxy = await FakeVault.Start(200, "answer");
        var before = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, proxy.Address);
        try
        {
            using var client = new HttpClient(new SocketsHttpHandler());

            (await client.GetStringAsync("http://vault.contoso.example/a")).Should().Be("answer");

            proxy.Requests.Should().ContainSingle().Which.Target.Should().Be("http://vault.contoso.example/a");
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, before);
        }
    }
#endif

    private static string Describe(IWebProxy proxy, Uri target)
    {
        if (proxy.IsBypassed(target) || proxy.GetProxy(target) is not { } uri)
            return Direct;

        var login = proxy.Credentials?.GetCredential(uri, "Basic");
        return $"{uri.Scheme}://{uri.Host}:{uri.Port}{(login is null ? "" : $" {login.UserName} {login.Password}")}";
    }

#if !NETFRAMEWORK
    private static IWebProxy? ProxyOfRuntime(Dictionary<string, string> values)
    {
        string[] names = ["HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY"];
        var before = Array.ConvertAll(names, Environment.GetEnvironmentVariable);
        try
        {
            foreach (var name in names)
                Environment.SetEnvironmentVariable(name, values.GetValueOrDefault(name));

            var create = typeof(HttpClient).Assembly.GetType("System.Net.Http.HttpEnvironmentProxy", throwOnError: true)!
                .GetMethod("TryCreate")!;
            object?[] arguments = [null];
            return create.Invoke(null, arguments) is true ? (IWebProxy)arguments[0]! : null;
        }
        finally
        {
            for (var index = 0; index < names.Length; index++)
                Environment.SetEnvironmentVariable(names[index], before[index]);
        }
    }
#endif
}
