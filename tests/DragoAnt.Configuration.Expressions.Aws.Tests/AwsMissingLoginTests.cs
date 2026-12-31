using System.Diagnostics;
using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A program asks for a login that is missing, but not for one that is there and refused.</summary>
[Collection(nameof(AwsVariables))]
public sealed class AwsMissingLoginTests
{
    private const string Missing = "failed: no login was found.";

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void Without_any_login_the_store_is_unavailable(string expression)
    {
        using var aws = Text();
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);

        AwsReader.Fail(expression, x => (x.ServiceUrl, x.Region) = (aws.Url, "eu-west-1")).Should()
            .Contain(Missing).And.Contain("Fix: run 'aws login' or 'aws sso login', or set Profile").And.EndWith("#store-unavailable");
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void Without_a_login_and_without_a_region_the_login_comes_first()
    {
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);

        AwsReader.Fail("aws-secret(contoso)", _ => { }).Should().Contain(Missing).And.EndWith("#store-unavailable");
    }

    [Fact]
    public void A_profile_of_the_environment_that_is_missing_is_a_missing_login()
    {
        using var aws = Text();
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);
        using var profile = new AwsVariable("AWS_PROFILE", "contoso-missing");

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Region) = (aws.Url, "eu-west-1")).Should()
            .Contain(Missing).And.EndWith("#store-unavailable");
    }

    [Theory]
    [InlineData("contoso-sso")]
    [InlineData("contoso-old-sso")]
    public void A_login_with_sso_that_is_expired_is_not_missing(string profile)
    {
        using var aws = Text();

        AwsReader.Fail("aws-secret(contoso)", x =>
        {
            (x.ServiceUrl, x.Profile) = (aws.Url, profile);
            x.HasSsoToken = _ => true;
        }).Should().Contain("the call of AWS failed with AmazonClientException.").And
            .Contain($"Fix: run 'aws login --profile {profile}' or 'aws sso login --profile {profile}'").And.EndWith("#function-stopped");
    }

    [Theory]
    [InlineData(typeof(TypeLoadException))]
    [InlineData(typeof(MissingMethodException))]
    [InlineData(typeof(IOException))]
    public void A_check_of_the_login_that_fails_does_not_say_that_the_login_is_missing(Type type)
    {
        using var aws = Text();
        Func<CredentialProfileOptions, bool> failing = _ => throw (Exception)Activator.CreateInstance(type)!;

        new AwsLogin(new() { Profile = "contoso-sso", HasSsoToken = failing }).IsMissing(new AmazonClientException("expired"))
            .Should().BeFalse();
        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile, x.HasSsoToken) = (aws.Url, "contoso-sso", failing)).Should()
            .EndWith("#function-stopped");
    }

    [Fact]
    public void A_check_of_the_login_that_hangs_ends_at_the_timeout()
    {
        using var aws = Text();
        using var end = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var time = Stopwatch.StartNew();
        try
        {
            AwsReader.Fail("aws-secret(contoso)", x =>
            {
                (x.ServiceUrl, x.Profile, x.FunctionTimeout) = (aws.Url, "contoso-sso", TimeSpan.FromSeconds(3));
                x.HasSsoToken = _ =>
                {
                    started.Set();
                    return end.Wait(TimeSpan.FromMinutes(1));
                };
            }).Should().Contain("took longer than 3 s.").And.Contain("Fix: check what the function waits for").And.EndWith("#timeout");
        }
        finally
        {
            end.Set();
        }

        time.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30), "the check itself waits longer");
        started.IsSet.Should().BeTrue("the time must end in the check, not before it");
    }

    [Theory]
    [InlineData("UnrecognizedClientException")]
    [InlineData("ExpiredTokenException")]
    [InlineData("AccessDeniedException")]
    public void A_login_that_aws_refuses_is_not_missing(string code)
    {
        using var aws = FakeAws.Fails(code);

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Region) = (aws.Url, "eu-west-1")).Should()
            .Contain($"the call of AWS failed with {code}.").And.EndWith("#function-stopped");
    }

    [Fact]
    public void A_profile_that_is_not_complete_is_a_mistake_and_not_a_missing_login()
    {
        using var aws = Text();
        using var profiles = new AwsProfiles(
            """
            [profile contoso-half]
            region = eu-west-1
            role_arn = arn:aws:iam::123456789012:role/contoso
            """,
            "");

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso-half")).Should()
            .EndWith("#function-stopped");
    }

    private static FakeAws Text() => FakeAws.Answers("""{"SecretString":"hunter2"}""");
}
