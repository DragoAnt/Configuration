namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AwsLoginTests
{
    private const string EndpointVariable = "AWS_ENDPOINT_URL";

    [Fact]
    public void Without_settings_the_login_of_the_environment_is_used()
    {
        using var aws = Text();

        AwsReader.Read("~{aws-secret(contoso)}", x => x.ServiceUrl = aws.Url);

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=test/");
    }

    [Fact]
    public void The_profile_wins_over_the_environment()
    {
        using var aws = Text();

        AwsReader.Read("~{aws-secret(contoso)}", x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso-key"));

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=contoso/");
    }

    [Fact]
    public void The_region_is_also_used_with_a_test_container()
    {
        using var aws = Text();

        AwsReader.Read("~{aws-secret(contoso)}", x => (x.ServiceUrl, x.Region) = (aws.Url, "eu-north-1"));

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("/eu-north-1/secretsmanager/");
    }

    [Fact]
    public void The_region_is_also_used_with_an_address_of_the_environment()
    {
        using var aws = Text();

        Environment.SetEnvironmentVariable(EndpointVariable, aws.Url);
        try
        {
            AwsReader.Read("~{aws-secret(contoso)}", x => x.Region = "eu-north-1");
        }
        finally
        {
            Environment.SetEnvironmentVariable(EndpointVariable, null);
        }

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("/eu-north-1/secretsmanager/");
    }

    [Theory]
    [InlineData(null, "secretsmanager.eu-west-1.amazonaws.com")]
    [InlineData("eu-south-1", "secretsmanager.eu-south-1.amazonaws.com")]
    public void The_region_wins_over_the_one_of_the_profile(string? region, string host)
    {
        AwsReader.Fail("aws-secret(contoso)", x => (x.Profile, x.Region) = ("contoso-key", region));

        ClosedProxy.Instance.Hosts.Should().Contain(host);
    }

    [Fact]
    public void The_client_is_made_at_the_first_call_and_kept()
    {
        using var aws = Text();
        AwsExtension? extension = null;
        var root = AwsReader.Build(
            x =>
            {
                extension = x;
                x.ServiceUrl = aws.Url;
            },
            ("First", "~{aws-secret(first)}"),
            ("Second", "~{aws-secret(second)}"));

        extension!.Profile = "contoso-key";
        _ = root["First"];
        extension.Profile = "contoso-other";
        _ = root["Second"];

        aws.Requests.Should().HaveCount(2).And.OnlyContain(request => request.Login.Contains("Credential=contoso/"));
    }

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_profile_that_is_missing_is_an_error(string expression)
    {
        using var aws = Text();

        AwsReader.Fail(expression, x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso-missing")).Should()
            .Contain("Fix: run 'aws sso login --profile contoso-missing', or set Profile");
        aws.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_profile_with_sso_and_without_a_login_is_an_error(string expression)
    {
        using var aws = Text();

        AwsReader.Fail(expression, x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso-sso")).Should()
            .Contain("Fix: run 'aws sso login --profile contoso-sso', or set Profile");
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void The_assemblies_for_sso_come_with_the_package() =>
        Directory.GetFiles(AppContext.BaseDirectory, "AWSSDK.SSO*.dll").Select(Path.GetFileName)
            .Should().BeEquivalentTo("AWSSDK.SSO.dll", "AWSSDK.SSOOIDC.dll");

    [Fact]
    public void A_missing_region_is_an_error()
    {
        AwsReader.Fail("aws-secret(contoso)", _ => { }).Should()
            .Contain("the call of AWS failed with AmazonClientException.").And.Contain("Region of AwsExtension");
    }

    private static FakeAws Text() => FakeAws.Answers("""{"SecretString":"hunter2"}""");
}
