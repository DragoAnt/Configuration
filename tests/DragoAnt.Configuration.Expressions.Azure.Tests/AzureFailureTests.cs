using Azure.Identity;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class AzureFailureTests
{
    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(409)]
    public void Any_other_answer_is_an_error_with_its_status(int status)
    {
        using var vault = FakeVault.Answers(status);

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain($"failed: the vault answered with status {status}").And.Contain("Fix: run 'az login'");
    }

    [Fact]
    public void A_failure_is_not_hidden_by_the_fallback_in_the_text()
    {
        using var vault = FakeVault.Answers(403);

        var read = () => AzureReader.Read($"~{{azure-secret({vault.Name}, db) ?? abc-50}}", vault.Use);

        read.Should().Throw<ExpressionException>().Which.Message.Should().Contain("status 403");
    }

    [Theory]
    [InlineData("<html>hunter2</html>")]
    [InlineData("""{"error":{"code":"hunter2","message":"hunter2"}}""")]
    [InlineData("")]
    public void A_404_that_is_not_about_the_secret_is_an_error(string body)
    {
        using var vault = FakeVault.Answers(404, body);
        using var vaultWithoutDeleted = FakeVault.HasNoSecret(404, body);

        foreach (var server in new[] { vault, vaultWithoutDeleted })
        {
            AzureReader.Fail($"azure-secret({server.Name}, db)", server.Use).Should()
                .Contain("failed: the vault answered with status 404.").And.Contain("Fix: check the address of the vault.");
        }
    }

    [Fact]
    public void A_404_of_another_server_is_not_hidden_by_the_fallback_in_the_text()
    {
        using var vault = FakeVault.Answers(404, "<html>hunter2</html>");

        var read = () => AzureReader.Read($"~{{azure-secret({vault.Name}, db) ?? abc-50}}", vault.Use);

        read.Should().Throw<ExpressionException>().Which.Message.Should().Contain("status 404");
    }

    [Fact]
    public void A_failed_search_for_a_deleted_secret_is_an_error()
    {
        using var vault = FakeVault.HasNoSecret(500);

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should().Contain("the vault answered with status 500.");
    }

    [Theory]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(503)]
    public void A_broken_vault_is_called_twice_at_most(int status)
    {
        using var vault = FakeVault.Answers(status);

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain($"status {status}").And.Contain("Fix: try again later, or check the state of the vault.");

        vault.RequestsWithToken.Should().HaveCount(2);
    }

    [Fact]
    public void A_missing_login_is_an_error()
    {
        using var vault = LoginFails(new CredentialUnavailableException("hunter2"));

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain("failed: no login was found.").And.Contain("Fix: run 'az login'").And.Contain("Credential of AzureExtension").And
            .EndWith("#store-unavailable");
    }

    [Fact]
    public void A_login_that_fails_is_an_error()
    {
        using var vault = LoginFails(new AuthenticationFailedException("hunter2", new InvalidOperationException("hunter2")));

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain("failed: the login was refused.").And.Contain("Fix: run 'az login'").And.EndWith("#function-stopped");
    }

    [Fact]
    public void A_vault_that_cannot_be_reached_is_an_error()
    {
        using var vault = new FakeVault((_, _) => throw new HttpRequestException("hunter2"));

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should()
            .Contain("failed: the vault cannot be reached.").And.Contain("Fix: check the name of the vault and the network");
    }

    [Theory]
    [InlineData("<html>hunter2</html>", "JsonReaderException")]
    [InlineData("{}", "without a value")]
    public void An_answer_that_is_no_secret_is_an_error(string body, string problem)
    {
        using var vault = FakeVault.Answers(200, body);

        AzureReader.Fail($"azure-secret({vault.Name}, db)", vault.Use).Should().Contain(problem);
    }

    [Fact]
    public void A_vault_that_does_not_answer_ends_at_the_timeout()
    {
        using var vault = new FakeVault(async (_, stop) =>
        {
            await Task.Delay(Timeout.Infinite, stop);
            return default;
        });

        AzureReader.Fail($"azure-secret({vault.Name}, db)", azure =>
        {
            vault.Use(azure);
            azure.FunctionTimeout = TimeSpan.FromSeconds(1);
        }).Should().Contain("took longer than 1 s");
    }

    private static FakeVault LoginFails(Exception error) =>
        new((_, _) => Task.FromResult((200, FakeVault.SecretWith("hunter2")))) { Login = new(error: error) };
}
