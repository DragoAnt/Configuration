namespace DragoAnt.Configuration.Expressions.Docs.Tests;

/// <summary>check-secrets.cs must find the same secrets on a computer with another language.</summary>
public sealed class SecretsCheckCultureTests(SecretsCheck check) : IClassFixture<SecretsCheck>
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    public async Task A_secret_is_found_in_every_culture(string culture)
    {
        var file = check.Write(
            """
            {
              // CONNECTION STRING: hunter2
              // CONNECTION STRING hunter
              "API_SIGNATURE": "abc",
              "MAIL": "PWD=abc",
              "Word": "HKJLMNPQRSTVWXZBCD",
              "Port": 5000
            }
            """,
            "secrets.json");

        var expected = await SecretsCheck.Run([file]);
        var result = await SecretsCheck.Run([file], new Dictionary<string, string?>
        {
            ["DOTNET_STARTUP_HOOKS"] = typeof(StartupHook).Assembly.Location,
            [StartupHook.Variable] = culture,
        });

        expected.Output.Should().Contain("comment in line 2: secret?").And.Contain("comment in line 3: secret?").And
            .Contain("API_SIGNATURE: secret?").And.Contain("MAIL: secret?").And.Contain("Word: secret?");
        result.Should().Be(expected);
    }
}
