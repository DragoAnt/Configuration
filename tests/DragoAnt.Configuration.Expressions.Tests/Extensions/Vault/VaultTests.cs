using System.Diagnostics;

namespace DragoAnt.Configuration.Expressions.Tests;

public sealed class VaultTests : IDisposable
{
    private const string Secret = SettingReader<VaultExtension>.Secret;
    private const string Token = $"token-{Secret}";
    private const string Answer = """{"data":{"data":{"password":"hunter2","port":5432,"on":true,"list":[1, "a"]},"metadata":{}}}""";

    private readonly TempFolder _home = new();
    private readonly Dictionary<string, string?> _variables = new() { ["VAULT_TOKEN"] = Token };

    public VaultTests() => _variables["HOME"] = _home.Path;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task An_answer_of_4_megabytes_is_the_largest()
    {
        const int limit = 4 * 1024 * 1024;
        await using var server = await FakeVault.Start(200, Answer.PadRight(limit));
        await using var endless = await FakeVault.StartWithoutEnd(Answer.PadRight(limit + 1));

        Reader(server.Address).Read("~{vault(app, password)}").Should().Be(Secret);
        Reader(endless.Address, vault => vault.FunctionTimeout = TimeSpan.FromSeconds(15))
            .Fail("~{vault(app, password)}").Should().Contain("larger than 4 MB");
    }

    [Fact]
    public async Task A_field_of_a_secret_is_read()
    {
        await using var server = await FakeVault.Start(200, Answer);

        Reader(server.Address).Read("Password=~{vault(app/db, password)}").Should().Be($"Password={Secret}");

        server.Requests.Should().Equal(new VaultRequest("GET", "/v1/secret/data/app/db", Token, null));
    }

    [Fact]
    public async Task The_settings_choose_the_address_the_mount_and_the_namespace()
    {
        await using var server = await FakeVault.Start(200, Answer);
        var reader = Reader($"{server.Address}/proxy/", vault =>
        {
            vault.Mount = "team/key values";
            vault.Namespace = "contoso";
        });

        reader.Read("~{vault(app, password)}").Should().Be(Secret);

        server.Requests.Should().Equal(new VaultRequest("GET", "/proxy/v1/team/key%20values/data/app", Token, "contoso"));
    }

    [Fact]
    public async Task Each_part_of_the_path_is_escaped()
    {
        await using var server = await FakeVault.Start(200, Answer);

        Reader(server.Address).Read(@"~{vault('a b/c?d#e%2F../..\f/%2E%2E', password)}").Should().Be(Secret);

        server.Requests.Should().ContainSingle()
            .Which.Target.Should().Be("/v1/secret/data/a%20b/c%3Fd%23e%252F../..%5Cf/%252E%252E");
    }

    [Theory]
    [InlineData("port", "5432")]
    [InlineData("on", "true")]
    [InlineData("list", """[1, "a"]""")]
    public async Task A_field_that_is_not_a_text_is_given_as_json(string field, string expected)
    {
        await using var server = await FakeVault.Start(200, Answer);

        Reader(server.Address).Read($"~{{vault(app, {field})}}").Should().Be(expected);
    }

    [Theory]
    [InlineData(404, """{"errors":[]}""")]
    [InlineData(404, """{"data":{"data":null,"metadata":{"custom_metadata":"hunter2"}}}""")]
    [InlineData(200, """{"data":{"data":{"other":"hunter2"}}}""")]
    [InlineData(200, """{"data":{"data":{"password":null}}}""")]
    public async Task A_missing_secret_or_field_has_no_value(int status, string body)
    {
        await using var server = await FakeVault.Start(status, body);
        var reader = Reader(server.Address);

        reader.Read("~{vault(app, password) ?? abc-50}").Should().Be("abc-50");
        reader.Fail("~{vault(app, password)}").Should().Contain("has no value.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>hunter2</html>")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"errors":["hunter2"]}""")]
    [InlineData("""{"errors":"hunter2"}""")]
    [InlineData("""{"data":{"data":"hunter2","metadata":null}}""")]
    public async Task Another_answer_with_404_is_an_error_that_a_fallback_does_not_hide(string body)
    {
        await using var server = await FakeVault.Start(404, body);
        var reader = Reader(server.Address);

        reader.Fail("~{vault(app, password)}").Should()
            .Contain("the status 404").And.Contain("Address").And.Contain("Mount").And.Contain("Namespace");
        var read = () => reader.Read("~{vault(app, password) ?? abc-50}");
        read.Should().Throw<ExpressionException>().Which.Message.Should().Contain("the status 404");
    }

    [Theory]
    [InlineData(204)]
    [InlineData(400)]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Another_status_is_an_error_that_shows_only_the_status(int status)
    {
        await using var server = await FakeVault.Start(status, """{"errors":["hunter2"]}""");

        Reader(server.Address).Fail("~{vault(app, password)}").Should()
            .Contain($"the status {status}").And.EndWith("#function-stopped");
    }

    [Fact]
    public async Task A_refused_token_is_an_error_that_names_everything_to_check()
    {
        await using var server = await FakeVault.Start(403, """{"errors":["hunter2"]}""");

        Reader(server.Address).Fail("~{vault(app, password)}").Should()
            .Contain("the status 403").And.Contain("VAULT_TOKEN wins over 'vault login'").And.Contain("Namespace");
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(303)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task A_redirect_is_an_error_and_the_token_goes_nowhere_else(int status)
    {
        await using var other = await FakeVault.Start(200, Answer);
        await using var server = await FakeVault.Start(status, "", $"{other.Address}/{Secret}");

        Reader(server.Address).Fail("~{vault(app, password)}").Should().Contain("redirect");

        server.Requests.Should().NotBeEmpty();
        other.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_slow_answer_ends_with_the_time_of_the_extension()
    {
        await using var server = await FakeVault.StartWithoutEnd("""{"data":"hunter2""");
        var time = Stopwatch.StartNew();

        Reader(server.Address, vault => vault.FunctionTimeout = TimeSpan.FromMilliseconds(500))
            .Fail("~{vault(app, password)}").Should().Contain("took longer than 0.5 s");

        // The server holds the connection open for a minute.
        time.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void An_answer_that_the_timeout_cuts_is_not_read_as_complete()
    {
        using var source = new CancellationTokenSource();
        using var stream = new CutStream(source);

        var read = () => VaultClient.ReadBody(new(null, source.Token), stream);

        read.Should().Throw<OperationCanceledException>();
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("")]
    [InlineData("""["hunter2"]""")]
    [InlineData("""{"data":"hunter2"}""")]
    [InlineData("""{"data":{"password":"hunter2"}}""")]
    [InlineData("""{"data":{"data":["hunter2"]}}""")]
    public async Task An_answer_without_fields_is_an_error(string body)
    {
        await using var server = await FakeVault.Start(200, body);

        Reader(server.Address).Fail("~{vault(app, password)}").Should().Contain("version 2").And.Contain("Mount");
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_is_an_error()
    {
        var server = await FakeVault.Start(200, Answer);
        var address = server.Address;
        await server.DisposeAsync();

        Reader($"{address}/{Secret}").Fail("~{vault(app, password)}").Should().Contain("cannot be reached");
    }

    [Theory]
    [InlineData("hunter2")]
    [InlineData("vault.contoso.com:8200/hunter2")]
    [InlineData("ftp://contoso.com/hunter2")]
    [InlineData("file:///hunter2")]
    public void Only_an_http_address_is_allowed(string address) =>
        Reader(address).Fail("~{vault(app, password)}").Should().Contain("not an http or https address");

    [Fact]
    public async Task The_address_comes_from_the_setting_and_then_from_the_variable()
    {
        await using var set = await FakeVault.Start(200, Answer);
        await using var fromVariable = await FakeVault.Start(200, Answer);
        _variables["VAULT_ADDR"] = fromVariable.Address;

        Reader(set.Address).Read("~{vault(app, password)}").Should().Be(Secret);
        fromVariable.Requests.Should().BeEmpty();

        Reader(null).Read("~{vault(app, password)}").Should().Be(Secret);
        fromVariable.Requests.Should().ContainSingle();
    }

    [Fact]
    public void A_missing_address_is_an_error() =>
        Reader(null).Fail("~{vault(app, password)}").Should().Contain("Address").And.Contain("VAULT_ADDR");

    [Fact]
    public async Task The_token_comes_from_the_variable_and_then_from_the_file()
    {
        await using var server = await FakeVault.Start(200, Answer);
        await File.WriteAllTextAsync(TokenFile, "from-file\n", TestContext.Current.CancellationToken);

        Reader(server.Address).Read("~{vault(app, password)}").Should().Be(Secret);
        _variables["VAULT_TOKEN"] = " ";
        Reader(server.Address).Read("~{vault(app, password)}").Should().Be(Secret);

        server.Requests.Select(request => request.Token).Should().Equal(Token, "from-file");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" \n")]
    public async Task A_missing_token_is_an_error_and_nothing_is_sent(string? file)
    {
        await using var server = await FakeVault.Start(200, Answer);
        _variables["VAULT_TOKEN"] = null;
        if (file is not null)
            await File.WriteAllTextAsync(TokenFile, file, TestContext.Current.CancellationToken);

        Reader(server.Address).Fail("~{vault(app, password)}").Should()
            .Contain("vault login").And.Contain("VAULT_TOKEN").And.NotContain("HOME").And.EndWith("#store-unavailable");

        server.Requests.Should().BeEmpty();
    }

    [Fact]
    public void A_token_file_that_cannot_be_read_is_an_error()
    {
        _variables["VAULT_TOKEN"] = null;
        using var locked = new FileStream(TokenFile, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        locked.Write("hunter2"u8);
        locked.Flush();

        Reader("http://127.0.0.1:1").Fail("~{vault(app, password)}").Should().Contain(".vault-token cannot be read");
    }

    [Fact]
    public async Task A_token_file_in_a_relative_home_folder_is_not_read()
    {
        await using var server = await FakeVault.Start(200, Answer);
        await File.WriteAllTextAsync(TokenFile, Token, TestContext.Current.CancellationToken);

        // On Windows the temp folder can be on another drive, and C:folder is the relative path to it.
        var drive = OperatingSystem.IsWindows() ? Path.GetPathRoot(_home.Path)![..2] : "";
        var home = drive + Path.GetRelativePath(Path.GetFullPath(drive.Length > 0 ? drive : "."), _home.Path);
        Path.IsPathFullyQualified(home).Should().BeFalse();
        File.Exists(Path.Combine(home, ".vault-token")).Should().BeTrue();
        _variables["VAULT_TOKEN"] = null;
        _variables["HOME"] = home;

        Reader(server.Address).Fail("~{vault(app, password)}").Should()
            .Contain("there is no Vault token").And.Contain("HOME is not set to an absolute path").And.NotContain(home).And
            .EndWith("#function-stopped", "a login can exist in the real home folder");

        server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("hunter2\nX-Other: a")]
    [InlineData("hunter2 a")]
    [InlineData("hunter2é")]
    public async Task A_token_or_namespace_that_cannot_be_a_header_is_an_error(string text)
    {
        await using var server = await FakeVault.Start(200, Answer);

        Reader(server.Address, vault => vault.Namespace = text).Fail("~{vault(app, password)}").Should().Contain("Namespace");
        _variables["VAULT_TOKEN"] = text;
        Reader(server.Address).Fail("~{vault(app, password)}").Should().Contain("vault login");

        server.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData("''")]
    [InlineData("'/hunter2'")]
    [InlineData("'hunter2/'")]
    [InlineData("'hunter2//b'")]
    [InlineData("'./hunter2'")]
    [InlineData("'hunter2/../b'")]
    [InlineData("'hunter2/..'")]
    public async Task A_path_with_an_empty_part_or_dots_is_an_error(string path)
    {
        await using var server = await FakeVault.Start(200, Answer);

        Reader(server.Address).Fail($"~{{vault({path}, password)}}").Should().Contain("the path");
        Reader(server.Address, vault => vault.Mount = path.Trim('\'')).Fail("~{vault(app, password)}").Should().Contain("Mount");

        server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task The_variables_of_the_process_are_used()
    {
        await using var server = await FakeVault.Start(200, Answer);
        string[] names = ["VAULT_ADDR", "VAULT_TOKEN"];
        var before = Array.ConvertAll(names, Environment.GetEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(names[0], server.Address);
            Environment.SetEnvironmentVariable(names[1], Token);

            new SettingReader<VaultExtension>().Read("~{vault(app, password)}").Should().Be(Secret);

            server.Requests.Should().ContainSingle().Which.Token.Should().Be(Token);
        }
        finally
        {
            for (var index = 0; index < names.Length; index++)
                Environment.SetEnvironmentVariable(names[index], before[index]);
        }
    }

    private string TokenFile => Path.Combine(_home.Path, ".vault-token");

    private SettingReader<VaultExtension> Reader(string? address, Action<VaultExtension>? configure = null) => new(vault =>
    {
        vault.Address = address;
        vault.ReadVariable = _variables.GetValueOrDefault;
        configure?.Invoke(vault);
    });

    /// <summary>Ends like the stream of an answer that the timeout disposed: with 0 bytes and without an error.</summary>
    private sealed class CutStream(CancellationTokenSource source) : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count)
        {
            source.Cancel();
            return 0;
        }
    }
}
