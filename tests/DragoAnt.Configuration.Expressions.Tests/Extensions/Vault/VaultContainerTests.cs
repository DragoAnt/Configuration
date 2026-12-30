namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class VaultContainerTests
{
    [ContainerFact]
    public async Task A_real_server_gives_the_newest_value_and_none_after_a_delete()
    {
        const string secret = SettingReader<VaultExtension>.Secret;
        var cancellation = TestContext.Current.CancellationToken;
        await using var server = await OpenBao.Start(cancellation);
        await Write("old", 1);
        await Write(secret, 5432);
        var reader = Reader(OpenBao.Token);

        reader.Read("~{vault(app/abc 50/db, password)}").Should().Be(secret);
        reader.Read("~{vault(app/abc 50/db, port)}").Should().Be("5432");
        reader.Fail("~{vault(app/abc 50/db, user)}").Should().Contain("has no value.");
        reader.Fail("~{vault(app/other, password)}").Should().Contain("has no value.");
        Reader($"wrong-{secret}").Fail("~{vault(app/abc 50/db, password)}").Should()
            .Contain("the status 403").And.Contain("vault login");

        await server.Send(HttpMethod.Delete, "secret/data/app/abc%2050/db", null, cancellation);
        reader.Fail("~{vault(app/abc 50/db, password)}").Should().Contain("has no value.");

        Task Write(string password, int port) => server.Send(
            HttpMethod.Post,
            "secret/data/app/abc%2050/db",
            new { data = new { password, port } },
            cancellation);

        SettingReader<VaultExtension> Reader(string token) => new(vault =>
        {
            vault.Address = server.Address;
            vault.ReadVariable = name => name == "VAULT_TOKEN" ? token : null;
        });
    }
}
