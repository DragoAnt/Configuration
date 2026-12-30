namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AzureSecretTests
{
    [Fact]
    public void A_vault_name_becomes_its_address()
    {
        using var vault = FakeVault.Has("hunter2");

        AzureReader.Read($"Password=~{{azure-secret({vault.Name}, db-password)}}", vault.Use).Should().Be("Password=hunter2");

        vault.Requests.Should().OnlyContain(request => request.Host == $"{vault.Name}.vault.azure.net");
        vault.RequestsWithToken.Should().ContainSingle()
            .Which.Path.TrimEnd('/').Should().Be("/secrets/db-password");
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    public void A_full_address_is_used_as_it_is(string end)
    {
        using var vault = new FakeVault((_, _) => Task.FromResult((200, FakeVault.SecretWith("hunter2"))))
        {
            Resource = "https://vault.contoso.example",
        };

        AzureReader.Read($"~{{azure-secret(https://{vault.Name}.vault.contoso.example{end}, db)}}", vault.Use).Should().Be("hunter2");

        vault.Requests.Should().OnlyContain(request => request.Host == $"{vault.Name}.vault.contoso.example");
    }

    [Fact]
    public void An_empty_secret_is_a_value()
    {
        using var vault = FakeVault.Has("");

        AzureReader.Read($"~{{azure-secret({vault.Name}, db) ?? abc-50}}", vault.Use).Should().BeEmpty();
    }

    [Theory]
    [InlineData(404)]
    [InlineData(403)]
    public void A_secret_that_does_not_exist_has_no_value(int statusOfDeletedSecrets)
    {
        using var vault = FakeVault.HasNoSecret(statusOfDeletedSecrets);

        AzureReader.Read($"~{{azure-secret({vault.Name}, db) ?? abc-50}}", vault.Use).Should().Be("abc-50");

        var read = () => AzureReader.Read($"~{{azure-secret({vault.Name}, db)}}", vault.Use);
        read.Should().Throw<ExpressionException>().Which.Message.Should()
            .Contain("has no value").And.NotContain(AzureReader.Secret);
    }

    [Fact]
    public void A_deleted_secret_is_an_error()
    {
        using var vault = FakeVault.HasNoSecret(200,FakeVault.SecretWith("hunter2"));

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain("the secret is deleted.").And.Contain("Fix: run 'az login'").And.Contain("az keyvault secret recover");
    }

    [Fact]
    public void A_disabled_secret_is_an_error()
    {
        using var vault = FakeVault.Answers(403);

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain("status 403: no access, or the secret is disabled.").And.Contain("Fix: run 'az login'");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a_b")]
    [InlineData("contoso.vault.azure.net")]
    [InlineData("http://contoso.vault.azure.net")]
    [InlineData("https://contoso.vault.azure.net/secrets")]
    [InlineData("https://contoso.vault.azure.net?a=b")]
    [InlineData("https://contoso.vault.azure.net#a")]
    [InlineData("https://user@contoso.vault.azure.net")]
    public void Any_other_vault_is_an_error_that_shows_both_forms(string name)
    {
        using var vault = FakeVault.Has("hunter2");

        AzureReader.Fail($"azure-secret('{name}', db)", vault.Use).Should()
            .Contain("the vault is not a name and not an https address").And
            .Contain("~{azure-secret(contoso-dev, name)}").And.Contain("https://contoso-dev.vault.azure.net");
        vault.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("a_b")]
    [InlineData("db/1")]
    [InlineData("../keys/db")]
    public void A_secret_name_that_cannot_exist_is_an_error(string name)
    {
        using var vault = FakeVault.Has("hunter2");

        AzureReader.Fail($"azure-secret({vault.Name}, '{name}')", vault.Use).Should()
            .Contain("Key Vault does not allow this name of a secret").And.Contain("letters, digits and '-'");
        vault.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_secret_name_has_127_characters_at_most()
    {
        using var vault = FakeVault.Has("hunter2");

        AzureReader.Read($"~{{azure-secret({vault.Name}, {new string('a', 127)})}}", vault.Use).Should().Be("hunter2");
        var requests = vault.Requests.Count;

        AzureReader.Fail($"azure-secret({vault.Name}, {new string('a', 128)})", vault.Use).Should()
            .Contain("Key Vault does not allow this name of a secret").And.Contain("use 1 to 127 letters");
        vault.Requests.Should().HaveCount(requests);
    }

    [Fact]
    public void The_name_is_the_one_in_a_value() => AzureExtension.Names.Secret.Should().Be("azure-secret");
}
