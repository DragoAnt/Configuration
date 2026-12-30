using Amazon.Runtime;
using Amazon.SecretsManager;

namespace DragoAnt.Configuration.Expressions.Tests;

[Collection(nameof(AwsVariables))]
public sealed class AwsRoleTests(MotoServer moto) : IClassFixture<MotoServer>
{
    private const string Region = "eu-west-1";

    [ContainerFact]
    public async Task A_profile_with_a_role_reads_a_secret()
    {
        var url = await moto.GetUrl();
        using var client = new AmazonSecretsManagerClient(
            new BasicAWSCredentials("test", "test"),
            new AmazonSecretsManagerConfig { ServiceURL = url, AuthenticationRegion = Region });
        await client.CreateSecretAsync(
            new() { Name = "contoso/role", SecretString = "abc-50" },
            TestContext.Current.CancellationToken);
        using var address = new AwsVariable("AWS_ENDPOINT_URL", url);
        using var profiles = new AwsProfiles(
            $"""
            [profile contoso-role]
            region = {Region}
            role_arn = arn:aws:iam::123456789012:role/contoso
            source_profile = contoso-source
            """,
            """
            [contoso-source]
            aws_access_key_id = contoso
            aws_secret_access_key = test
            """);

        AwsReader.Read("~{aws-secret(contoso/role)}", x => x.Profile = "contoso-role").Should().Be("abc-50");
    }
}
