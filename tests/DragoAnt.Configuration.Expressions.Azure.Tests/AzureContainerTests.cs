namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AzureContainerTests(LowkeyVault vault) : IClassFixture<LowkeyVault>
{
    private static CancellationToken Stop => TestContext.Current.CancellationToken;

    [ContainerFact]
    public async Task The_newest_version_of_a_secret_is_read()
    {
        var url = await vault.GetUrl();
        var client = LowkeyVault.CreateClient(url);
        await client.SetSecretAsync("contoso-db", "abc-49", Stop);
        await client.SetSecretAsync("contoso-db", "abc-50", Stop);

        AzureReader.Read($"Password=~{{azure-secret({url}, contoso-db)}}", Use).Should().Be("Password=abc-50");
    }

    [ContainerFact]
    public async Task What_does_not_exist_has_no_value()
    {
        var url = await vault.GetUrl();

        AzureReader.Read($"~{{azure-secret({url}, contoso-none) ?? abc-50}}", Use).Should().Be("abc-50");
    }

    [ContainerFact]
    public async Task A_deleted_secret_is_an_error()
    {
        var url = await vault.GetUrl();
        var client = LowkeyVault.CreateClient(url);
        await client.SetSecretAsync("contoso-deleted", "hunter2", Stop);
        await client.StartDeleteSecretAsync("contoso-deleted", Stop);

        AzureReader.Fail($"azure-secret({url}, contoso-deleted)", Use).Should().Contain("the secret is deleted.");
    }

    private static void Use(AzureExtension azure) =>
        (azure.Credential, azure.Transport) = (new FakeLogin(), LowkeyVault.CreateTransport());
}
