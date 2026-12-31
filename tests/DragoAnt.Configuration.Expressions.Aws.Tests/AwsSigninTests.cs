using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A profile of <c>aws login</c>, which has a session and no IAM Identity Center.</summary>
[Collection(nameof(AwsVariables))]
public sealed class AwsSigninTests : IDisposable
{
    // All tests share one folder of sessions, so every test has its own profile and session.
    private readonly string _profile = $"contoso-{Guid.NewGuid():N}";
    private readonly AwsProfiles _profiles;

    public AwsSigninTests() => _profiles = new(
        $"""
        [profile {_profile}]
        region = eu-west-1
        login_session = {Session}
        """,
        "");

    private string Session => $"arn:aws:iam::123456789012:user/{_profile}";

    public void Dispose() => _profiles.Dispose();

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_profile_of_aws_login_without_a_session_is_a_missing_login(string expression)
    {
        using var aws = Text();

        AwsReader.Fail(expression, x => (x.ServiceUrl, x.Profile) = (aws.Url, _profile)).Should()
            .Contain("no login was found.").And
            .Contain($"Fix: run 'aws login --profile {_profile}' or 'aws sso login --profile {_profile}', or set Profile").And
            .EndWith("#store-unavailable");
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_profile_of_aws_login_in_the_environment_without_a_session_is_a_missing_login()
    {
        using var aws = Text();
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);
        using var profile = new AwsVariable("AWS_PROFILE", _profile);

        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = aws.Url).Should()
            .Contain("no login was found.").And.Contain("Fix: run 'aws login' or 'aws sso login', or set Profile").And
            .EndWith("#store-unavailable");
    }

    [Fact]
    public void A_session_of_aws_login_is_used()
    {
        using var aws = Text();
        KeepSession("2100-01-01T00:00:00Z");

        AwsReader.Read("~{aws-secret(contoso)}", x => (x.ServiceUrl, x.Profile) = (aws.Url, _profile));

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=contoso-session/");
    }

    [Fact]
    public void A_session_of_aws_login_in_the_environment_is_used()
    {
        using var aws = Text();
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);
        using var profile = new AwsVariable("AWS_PROFILE", _profile);
        KeepSession("2100-01-01T00:00:00Z");

        AwsReader.Read("~{aws-secret(contoso)}", x => x.ServiceUrl = aws.Url);

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=contoso-session/");
    }

    [Fact]
    public void A_login_after_the_error_is_used()
    {
        using var aws = Text();
        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, _profile)).Should().EndWith("#store-unavailable");
        KeepSession("2100-01-01T00:00:00Z");

        AwsReader.Read("~{aws-secret(contoso)}", x => (x.ServiceUrl, x.Profile) = (aws.Url, _profile));

        aws.Requests.Should().ContainSingle().Which.Login.Should().Contain("Credential=contoso-session/");
    }

    [Fact]
    public void An_expired_session_of_aws_login_is_not_missing()
    {
        using var aws = Text();
        KeepSession("2020-01-01T00:00:00Z");

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, _profile)).Should()
            .Contain("the call of AWS failed with ").And.Contain($"Fix: run 'aws login --profile {_profile}'").And
            .EndWith("#function-stopped");
        aws.Requests.Should().BeEmpty();
    }

    private void KeepSession(string expiresAt)
    {
        using var hash = SHA256.Create();
        var name = string.Concat(hash.ComputeHash(Encoding.UTF8.GetBytes(Session)).Select(part => part.ToString("x2", CultureInfo.InvariantCulture)));
        File.WriteAllText(
            Path.Combine(AwsEnvironment.SessionFolder, $"{name}.json"),
            $$"""
            {
              "accessToken": {
                "accessKeyId": "contoso-session",
                "secretAccessKey": "test",
                "sessionToken": "test",
                "accountId": "123456789012",
                "expiresAt": "{{expiresAt}}"
              },
              "tokenType": "aws_sigv4",
              "clientId": "arn:aws:signin:::devtools/same-device",
              "refreshToken": "test",
              "idToken": "test",
              "dpopKey": "test"
            }
            """);
    }

    private static FakeAws Text() => FakeAws.Answers("""{"SecretString":"hunter2"}""");
}
