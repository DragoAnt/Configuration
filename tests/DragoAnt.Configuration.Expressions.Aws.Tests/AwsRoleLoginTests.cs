namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A profile with a role has no login of its own: the user logs in to its source profile.</summary>
[Collection(nameof(AwsVariables))]
public sealed class AwsRoleLoginTests : IDisposable
{
    private readonly string _source = $"contoso-{Guid.NewGuid():N}";
    private readonly AwsProfiles _profiles;

    public AwsRoleLoginTests() => _profiles = new(
        $"""
        [profile {_source}]
        region = eu-west-1
        login_session = arn:aws:iam::123456789012:user/{_source}

        [profile contoso-role]
        region = eu-west-1
        role_arn = arn:aws:iam::123456789012:role/contoso
        source_profile = {_source}

        [profile contoso-second-role]
        region = eu-west-1
        role_arn = arn:aws:iam::123456789012:role/second
        source_profile = contoso-role

        [profile contoso-loop]
        region = eu-west-1
        role_arn = arn:aws:iam::123456789012:role/loop
        source_profile = contoso-loop-back

        [profile contoso-loop-back]
        region = eu-west-1
        role_arn = arn:aws:iam::123456789012:role/loop
        source_profile = contoso-loop
        """,
        "");

    public void Dispose() => _profiles.Dispose();

    [Theory]
    [InlineData("contoso-role")]
    [InlineData("contoso-second-role")]
    public void Without_a_session_of_the_source_profile_the_login_is_missing(string profile)
    {
        using var aws = FakeAws.Answers("{}");

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, profile)).Should()
            .Contain("no login was found.").And
            .Contain($"Fix: run 'aws login --profile {_source}' or 'aws sso login --profile {_source}', or set Profile").And
            .EndWith("#store-unavailable");
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_role_from_the_environment_names_its_source_profile_too()
    {
        using var aws = FakeAws.Answers("{}");
        using var noKey = new AwsVariable("AWS_ACCESS_KEY_ID", null);
        using var profile = new AwsVariable("AWS_PROFILE", "contoso-role");

        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = aws.Url).Should()
            .Contain($"Fix: run 'aws login --profile {_source}'").And.EndWith("#store-unavailable");
    }

    [Fact]
    public void Two_roles_that_name_each_other_are_a_mistake_and_not_a_missing_login()
    {
        using var aws = FakeAws.Answers("{}");

        AwsReader.Fail("aws-secret(contoso)", x => (x.ServiceUrl, x.Profile) = (aws.Url, "contoso-loop")).Should()
            .EndWith("#function-stopped");
    }
}
