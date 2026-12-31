using System.Text.Json;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AwsFunctionTests
{
    private const string Secret = AwsReader.Secret;

    [Fact]
    public void A_secret_is_its_text()
    {
        using var aws = FakeAws.Answers("""{"SecretString":"hunter2"}""");

        AwsReader.Read("Password=~{aws-secret(contoso/db)}", x => x.ServiceUrl = aws.Url).Should().Be("Password=hunter2");

        var request = aws.Requests.Should().ContainSingle().Which;
        request.Target.Should().Be("secretsmanager.GetSecretValue");
        Json(request.Body).GetProperty("SecretId").GetString().Should().Be("contoso/db");
    }

    [Fact]
    public void A_parameter_is_read_with_decryption()
    {
        using var aws = FakeAws.Answers("""{"Parameter":{"Value":"hunter2"}}""");

        AwsReader.Read("~{aws-param(/contoso/db/password)}", x => x.ServiceUrl = aws.Url).Should().Be(Secret);

        var request = aws.Requests.Should().ContainSingle().Which;
        request.Target.Should().Be("AmazonSSM.GetParameter");
        Json(request.Body).GetProperty("Name").GetString().Should().Be("/contoso/db/password");
        Json(request.Body).GetProperty("WithDecryption").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("text", "hunter2")]
    [InlineData("empty", "")]
    [InlineData("number", "5432")]
    [InlineData("flag", "true")]
    [InlineData("object", """{"a": [1]}""")]
    public void A_field_that_is_not_a_text_is_its_json(string field, string expected)
    {
        using var aws = FakeAws.Answers(SecretWith(
            """{"text":"hunter2","empty":"","number":5432,"flag":true,"object":{"a": [1]}}"""));

        AwsReader.Read($"~{{aws-secret(contoso/db, {field})}}", x => x.ServiceUrl = aws.Url).Should().Be(expected);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("Text")]
    [InlineData("nothing")]
    public void A_field_that_is_missing_or_null_has_no_value(string field)
    {
        using var aws = FakeAws.Answers(SecretWith("""{"text":"hunter2","nothing":null}"""));

        AwsReader.HasNoValue($"aws-secret(contoso/db, {field})", x => x.ServiceUrl = aws.Url);
    }

    [Theory]
    [InlineData("aws-secret(contoso)", "ResourceNotFoundException")]
    [InlineData("aws-secret(contoso, field)", "ResourceNotFoundException")]
    [InlineData("aws-param(contoso)", "ParameterNotFound")]
    public void What_does_not_exist_has_no_value(string expression, string code)
    {
        using var aws = FakeAws.Fails(code);

        AwsReader.HasNoValue(expression, x => x.ServiceUrl = aws.Url);
    }

    [Theory]
    [InlineData("aws-secret(contoso)", "{}")]
    [InlineData("aws-secret(contoso, field)", """{"Name":"hunter2"}""")]
    [InlineData("aws-param(contoso)", "{}")]
    [InlineData("aws-param(contoso)", """{"Parameter":{"Name":"hunter2"}}""")]
    public void An_answer_without_a_value_is_an_error(string expression, string answer)
    {
        using var aws = FakeAws.Answers(answer);

        AwsReader.Fail(expression, x => x.ServiceUrl = aws.Url).Should()
            .Contain("failed: AWS answered without a value.").And.Contain("ServiceUrl or AWS_ENDPOINT_URL");
    }

    [Theory]
    [InlineData("aws-secret(contoso)", "AccessDeniedException")]
    [InlineData("aws-secret(contoso)", "ExpiredTokenException")]
    [InlineData("aws-secret(contoso, field)", "DecryptionFailure")]
    [InlineData("aws-param(contoso)", "AccessDeniedException")]
    [InlineData("aws-param(contoso)", "ParameterVersionNotFound")]
    public void Any_other_answer_is_an_error_with_its_code(string expression, string code)
    {
        using var aws = FakeAws.Fails(code);

        AwsReader.Fail(expression, x => x.ServiceUrl = aws.Url).Should()
            .Contain($"failed: the call of AWS failed with {code}.").And
            .Contain("Fix: run 'aws login' or 'aws sso login', or set Profile and Region of AwsExtension");
    }

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_failure_is_not_hidden_by_the_fallback_in_the_text(string expression)
    {
        using var aws = FakeAws.Fails("AccessDeniedException");

        var read = () => AwsReader.Read($"~{{{expression} ?? abc-50}}", x => x.ServiceUrl = aws.Url);

        read.Should().Throw<ExpressionException>().Which.Message.Should().Contain("AccessDeniedException");
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("Access denied for hunter2")]
    public void A_code_that_is_no_name_is_not_shown(string code)
    {
        using var aws = FakeAws.Fails(code);

        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = aws.Url).Should()
            .Contain("the call of AWS failed with AmazonSecretsManagerException.");
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void A_code_is_shown_up_to_64_letters(int length, bool isShown)
    {
        var code = new string('A', length);
        using var aws = FakeAws.Fails(code);

        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = aws.Url).Should()
            .Contain($"the call of AWS failed with {(isShown ? code : "AmazonSecretsManagerException")}.");
    }

    [Theory]
    [InlineData("aws-secret(contoso)")]
    [InlineData("aws-param(contoso)")]
    public void A_broken_service_is_called_twice_at_most(string expression)
    {
        using var aws = FakeAws.Fails("InternalServiceError", 500);

        AwsReader.Fail(expression, x => x.ServiceUrl = aws.Url).Should().Contain("InternalServiceError");

        aws.Requests.Should().HaveCount(2);
    }

    [Fact]
    public void A_binary_secret_is_an_error()
    {
        using var aws = FakeAws.Answers("""{"SecretBinary":"aHVudGVyMg=="}""");

        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = aws.Url).Should()
            .Contain("the secret is binary").And.NotContain("aHVudGVyMg==");
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("""["hunter2"]""")]
    [InlineData("""{"field":"hunter2" """)]
    public void A_field_of_a_secret_that_is_no_json_object_is_an_error(string secret)
    {
        using var aws = FakeAws.Answers(SecretWith(secret));

        AwsReader.Fail("aws-secret(contoso, field)", x => x.ServiceUrl = aws.Url).Should()
            .Contain("the secret is not a JSON object").And.Contain("~{aws-secret(name)}");
    }

    [Theory]
    [InlineData("aws-secret()", 0)]
    [InlineData("aws-secret(a, b, c)", 3)]
    public void Another_number_of_arguments_is_an_error_that_shows_both_forms(string expression, int count)
    {
        using var aws = FakeAws.Answers("""{"SecretString":"hunter2"}""");

        AwsReader.Fail(expression, x => x.ServiceUrl = aws.Url).Should()
            .Contain($"it has {count} arguments").And
            .Contain("~{aws-secret(name)}").And.Contain("~{aws-secret(name, field)}");
        aws.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_service_that_does_not_answer_ends_at_the_timeout()
    {
        using var aws = FakeAws.NeverAnswers();

        AwsReader.Fail("aws-secret(contoso)", x =>
        {
            x.ServiceUrl = aws.Url;
            x.FunctionTimeout = TimeSpan.FromSeconds(1);
        }).Should().Contain("took longer than 1 s");
    }

    [Fact]
    public void An_address_without_a_service_is_an_error()
    {
        AwsReader.Fail("aws-secret(contoso)", x => x.ServiceUrl = FakeAws.UnusedUrl()).Should()
            .Contain("the call of AWS failed with ").And.Contain("Fix: run 'aws login' or 'aws sso login'");
    }

    [Fact]
    public void The_names_are_the_ones_in_a_value()
    {
        AwsExtension.Names.Secret.Should().Be("aws-secret");
        AwsExtension.Names.Param.Should().Be("aws-param");
    }

    private static string SecretWith(string text) => JsonSerializer.Serialize(new { SecretString = text });

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;
}
