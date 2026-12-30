using Azure.Identity;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AzureLoginTests
{
    [Fact]
    public void The_default_logins_are_the_tools_of_a_developer_and_no_managed_identity() =>
        new AzureExtension().CreateLogins().Select(login => login.GetType()).Should().Equal(
            typeof(AzureCliCredential),
            typeof(AzureDeveloperCliCredential),
            typeof(VisualStudioCredential),
            typeof(AzurePowerShellCredential));

    [Fact]
    public void Without_a_credential_the_logins_are_asked_in_order_until_one_answers()
    {
        using var vault = Vault(new());
        var asked = new List<string>();

        AzureReader.Read($"~{{azure-secret({vault.Name}, db)}}", azure =>
        {
            vault.Use(azure);
            azure.Credential = null;
            azure.CreateLogins = () => [Login("first", isFound: false), Login("second", isFound: false), Login("third"), Login("fourth")];
        }).Should().Be("hunter2");

        asked.Should().Equal("first", "second", "third");
        vault.RequestsWithToken.Should().ContainSingle().Which.Token.Should().Be("third");

        FakeLogin Login(string name, bool isFound = true) =>
            new(name, isFound ? null : new CredentialUnavailableException("hunter2"), () => asked.Add(name));
    }

    // The vault does not ask for a login, so no tool of this machine is started.
    [Fact]
    public void A_credential_is_not_needed()
    {
        using var vault = new FakeVault((_, _) => Task.FromResult((200, FakeVault.SecretWith("hunter2")))) { NeedsLogin = false };

        AzureReader.Read($"~{{azure-secret({vault.Name}, db)}}", azure =>
        {
            vault.Use(azure);
            azure.Credential = null;
        }).Should().Be("hunter2");
    }

    [Fact]
    public void The_token_of_the_credential_is_sent()
    {
        using var vault = Vault(new("contoso-token"));

        AzureReader.Read($"~{{azure-secret({vault.Name}, db)}}", vault.Use);

        vault.RequestsWithToken.Should().ContainSingle().Which.Token.Should().Be("contoso-token");
    }

    [Fact]
    public void The_credential_is_taken_at_the_first_call_and_kept()
    {
        using var vault = Vault(new("early"));
        AzureExtension? extension = null;
        var root = AzureReader.Build(
            azure =>
            {
                extension = azure;
                vault.Use(azure);
            },
            ("First", $"~{{azure-secret({vault.Name}, first)}}"),
            ("Second", $"~{{azure-secret(https://{vault.Name}-2.vault.azure.net, second)}}"));

        extension!.Credential = new FakeLogin("first");
        _ = root["First"];
        extension.Credential = new FakeLogin("second");
        _ = root["Second"];

        vault.RequestsWithToken.Should().HaveCount(2).And.OnlyContain(request => request.Token == "first");
    }

    [Fact]
    public void One_vault_needs_one_token()
    {
        using var vault = Vault(new());
        var root = AzureReader.Build(
            vault.Use,
            ("First", $"~{{azure-secret({vault.Name}, first)}}"),
            ("Second", $"~{{azure-secret(https://{vault.Name}.vault.azure.net/, second)}}"),
            ("Third", $"~{{azure-secret({vault.Name}-2, third)}}"));

        _ = root["First"];
        _ = root["Second"];
        vault.Login.Calls.Should().Be(1);

        _ = root["Third"];
        vault.Login.Calls.Should().Be(2);
    }

    [Theory]
    [InlineData("vault.azure.net")]
    [InlineData("localhost.contoso.example")]
    public void No_token_is_asked_for_a_resource_of_another_host(string domain)
    {
        using var vault = Vault(new(), "https://other.example");

        AzureReader.Fail($"azure-secret(https://{vault.Name}.{domain}, db)", vault.Use).Should()
            .Contain("the call of the vault failed with InvalidOperationException.").And.Contain("Fix: check the address");
        vault.Login.Calls.Should().Be(0);
    }

    [Fact]
    public void A_vault_on_localhost_can_name_any_resource()
    {
        using var vault = Vault(new(), "https://localhost:8443");

        AzureReader.Read("~{azure-secret(https://localhost:8443, db)}", vault.Use).Should().Be("hunter2");
    }

    private static FakeVault Vault(FakeLogin login, string resource = "https://vault.azure.net") =>
        new((_, _) => Task.FromResult((200, FakeVault.SecretWith("hunter2")))) { Login = login, Resource = resource };
}
