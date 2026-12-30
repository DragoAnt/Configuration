using System.Diagnostics;
using Amazon.Runtime;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Tests that change variables of the process, so no other test runs at the same time.</summary>
[CollectionDefinition(nameof(AwsVariables), DisableParallelization = true)]
public sealed class AwsVariables;

[Collection(nameof(AwsVariables))]
public sealed class AwsLoginTests
{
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
        using var address = new Variable("AWS_ENDPOINT_URL", aws.Url);

        AwsReader.Read("~{aws-secret(contoso)}", x => x.Region = "eu-north-1");

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("/eu-north-1/secretsmanager/");
    }

    [Theory]
    [InlineData("AWS_REGION", "eu-north-1", "eu-north-1")]
    [InlineData("AWS_PROFILE", "contoso-key", "eu-west-1")]
    public void Without_settings_the_region_of_the_environment_is_used(string name, string value, string region)
    {
        using var aws = Text();
        using var variable = new Variable(name, value);

        AwsReader.Read("~{aws-secret(contoso)}", x => x.ServiceUrl = aws.Url);
        using (new Variable("AWS_ENDPOINT_URL", aws.Url))
            AwsReader.Read("~{aws-secret(contoso)}", _ => { });

        aws.Requests.Should().HaveCount(2).And.OnlyContain(request => request.Login.Contains($"/{region}/secretsmanager/"));
    }

    [Fact]
    public async Task A_login_that_hangs_ends_at_the_timeout()
    {
        using var aws = Text();
        var time = Stopwatch.StartNew();
        try
        {
            AwsReader.Fail("aws-secret(contoso)", x =>
            {
                (x.ServiceUrl, x.Profile) = (aws.Url, AwsEnvironment.SlowProfile);
                x.CommandTimeout = TimeSpan.FromSeconds(2);
            }).Should().Contain("took longer than 2 s");

            time.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30), "the login takes a minute");
        }
        finally
        {
            var id = await Probe.ReadProcessId(AwsEnvironment.SlowProcessIdFile, TestContext.Current.CancellationToken);
            await Probe.Stop(id, TestContext.Current.CancellationToken);
        }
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
            factory: null,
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

    [Fact]
    public void A_profile_with_a_space_is_quoted_in_the_fix()
    {
        using var aws = Text();

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso dev")).Should()
            .Contain("""Fix: run 'aws sso login --profile "contoso dev"', or set Profile""");
    }

    // InvalidOperationException means that the SDK refuses SSO or misses an assembly, so a login would not help.
    [Theory]
    [InlineData("aws-secret(contoso)", "contoso-sso")]
    [InlineData("aws-secret(contoso)", "contoso-old-sso")]
    [InlineData("aws-param(contoso)", "contoso-sso")]
    public void A_profile_with_sso_and_without_a_login_is_an_error(string expression, string profile)
    {
        using var aws = Text();

        AwsReader.Fail(expression, x => (x.ServiceUrl, x.Profile) = (aws.Url, profile)).Should()
            .Contain("the call of AWS failed with AmazonClientException.").And
            .Contain($"Fix: run 'aws sso login --profile {profile}', or set Profile");
        aws.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_profile_with_sso_in_the_environment_is_used_before_the_login_of_a_container(string expression)
    {
        using var aws = Text();
        using var container = FakeAws.Answers(
            """{"AccessKeyId":"container","SecretAccessKey":"test","Token":"test","Expiration":"2100-01-01T00:00:00Z"}""");
        using var noKey = new Variable("AWS_ACCESS_KEY_ID", null);
        using var profile = new Variable("AWS_PROFILE", "contoso-sso");
        using var address = new Variable("AWS_CONTAINER_CREDENTIALS_FULL_URI", container.Url);

        AwsReader.Fail(expression, x => x.ServiceUrl = aws.Url).Should()
            .Contain("the call of AWS failed with AmazonClientException.").And.Contain("Fix: run 'aws sso login', or set Profile");
        container.Requests.Should().BeEmpty();
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_key_in_the_environment_wins_over_a_profile_with_sso_in_the_environment()
    {
        using var aws = Text();
        using var profile = new Variable("AWS_PROFILE", "contoso-sso");

        AwsReader.Read("~{aws-secret(contoso)}", x => x.ServiceUrl = aws.Url);

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=test/");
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

    /// <summary>A variable of this process for one test; the SDK keeps the region it found, so it must forget it.</summary>
    private sealed class Variable : IDisposable
    {
        private readonly string _name;
        private readonly string? _before;

        public Variable(string name, string? value)
        {
            (_name, _before) = (name, Environment.GetEnvironmentVariable(name));
            Set(value);
        }

        public void Dispose() => Set(_before);

        private void Set(string? value)
        {
            Environment.SetEnvironmentVariable(_name, value);
            FallbackRegionFactory.Reset();
        }
    }
}
