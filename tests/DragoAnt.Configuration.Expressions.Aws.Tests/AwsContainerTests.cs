using Amazon.Runtime;
using Amazon.SecretsManager;
using Amazon.SecretsManager.Model;
using Amazon.SimpleSystemsManagement;
using Amazon.SimpleSystemsManagement.Model;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AwsContainerTests(MotoServer moto) : IClassFixture<MotoServer>
{
    private const string Region = "eu-west-1";

    private static readonly BasicAWSCredentials Login = new("test", "test");

    [ContainerFact]
    public async Task A_secret_and_its_fields_are_read()
    {
        var url = await moto.GetUrl();
        using var client = new AmazonSecretsManagerClient(
            Login, new AmazonSecretsManagerConfig { ServiceURL = url, AuthenticationRegion = Region });
        await client.CreateSecretAsync(
            new() { Name = "contoso/db", SecretString = """{"user":"Robin Poe","port":5432}""" },
            TestContext.Current.CancellationToken);

        Read(url, "~{aws-secret(contoso/db)}").Should().Be("""{"user":"Robin Poe","port":5432}""");
        Read(url, "~{aws-secret(contoso/db, user)}:~{aws-secret(contoso/db, port)}").Should().Be("Robin Poe:5432");
        Read(url, "~{aws-secret(contoso/db, password) ?? abc-50}").Should().Be("abc-50");
    }

    [ContainerFact]
    public async Task A_binary_secret_is_an_error()
    {
        var url = await moto.GetUrl();
        using var client = new AmazonSecretsManagerClient(
            Login, new AmazonSecretsManagerConfig { ServiceURL = url, AuthenticationRegion = Region });
        await client.CreateSecretAsync(
            new() { Name = "contoso/file", SecretBinary = new MemoryStream("hunter2"u8.ToArray()) },
            TestContext.Current.CancellationToken);

        AwsReader.Fail("aws-secret(contoso/file)", x => (x.ServiceUrl, x.Region) = (url, Region)).Should()
            .Contain("the secret is binary");
    }

    [ContainerFact]
    public async Task A_secure_parameter_is_decrypted()
    {
        var url = await moto.GetUrl();
        using var client = new AmazonSimpleSystemsManagementClient(
            Login, new AmazonSimpleSystemsManagementConfig { ServiceURL = url, AuthenticationRegion = Region });
        await client.PutParameterAsync(
            new PutParameterRequest { Name = "/contoso/db/password", Value = "abc-50", Type = ParameterType.SecureString },
            TestContext.Current.CancellationToken);

        Read(url, "~{aws-param(/contoso/db/password)}").Should().Be("abc-50");
    }

    [ContainerFact]
    public async Task What_does_not_exist_has_no_value()
    {
        var url = await moto.GetUrl();

        Read(url, "~{aws-secret(contoso/none) ?? a}~{aws-param(/contoso/none) ?? b}").Should().Be("ab");
    }

    private static string? Read(string url, string value) =>
        AwsReader.Read(value, x => (x.ServiceUrl, x.Region) = (url, Region));
}
