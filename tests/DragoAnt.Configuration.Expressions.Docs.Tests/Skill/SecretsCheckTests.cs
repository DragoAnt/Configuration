namespace DragoAnt.Configuration.Expressions.Docs.Tests;

public sealed class SecretsCheckTests(SecretsCheck check) : IClassFixture<SecretsCheck>
{
    private const string Expression = "expression";
    private const string Plain = "plain";
    private const string Secret = "secret?";

    // A build that fails ends with 1.
    private const int Found = 3;

    // Each part of it is looked for too, so no part may be in a usual word.
    private const string Marker = "zqxjkvbw";

    [Fact]
    public async Task Harmless_values_are_plain()
    {
        var result = await check.RunOnText("""
            {
              "Port": 5000,
              "RequireToken": false,
              "Nothing": null,
              "List": [],
              "Hosts": ["contoso", "localhost:5001"],
              "Smtp": { "Password": "", "Host": "smtp.contoso.com" },
              "Database": "retail-dev",
              "Stand": "abc50-db01-v2-eu1",
              "Class": "AzureServiceBusQueueName",
              "Url": "https://localhost:5001/orders?page=1",
              "Urls": "http://localhost:5000;http://*:5001",
              "Time": "00:00:30",
              "AllowedHosts": "*",
              "Folder": "C:\\work\\contoso",
              "Mail": "robin.poe@contoso.com",
              "Keycloak:Realm": "contoso",
              "Db": "Server=(localdb)\\MSSQLLocalDB;Database=retail;Integrated Security=true"
            }
            """);

        ShouldBe(
            result,
            0,
            [.. new[]
            {
                "Port", "RequireToken", "Nothing", "List", "Hosts:0", "Hosts:1", "Smtp:Password", "Smtp:Host", "Database", "Stand",
                "Class", "Url", "Urls", "Time", "AllowedHosts", "Folder", "Mail", "Keycloak:Realm", "Db",
            }.Select(key => (key, Plain))]);
    }

    [Fact]
    public async Task A_value_with_every_secret_part_from_an_expression_is_an_expression()
    {
        var values = new Dictionary<string, string>
        {
            ["ConnectionStrings:Main"] = "Server=localhost;Database=retail-~{branch ?? main | conn};User ID=app;Password=~{keyring(contoso) | conn}",
            ["ConnectionStrings:Login"] = "Server=localhost;User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}",
            ["Smtp:User"] = "~{keyring-user(smtp) ?? app}",
            ["ConnectionStrings:NoLogin"] = "Server=localhost;Database=~{branch | conn};Integrated Security=true",
            ["ConnectionStrings:Redis"] = "localhost:6379,password=~{env(REDIS_PWD)},ssl=true",
            ["ConnectionStrings:Libpq"] = "host=localhost password=~{keyring(contoso)} user=app",
            ["ApiKey"] = "~{1pass(op://dev/retail/key)}",
            ["Smtp:Password"] = "~{keyring(smtp) ?? ''}",
            ["Token"] = "~{keyring(a) ?? ~{env(API_TOKEN)}}",
            ["Company:Secret"] = "~{co:login(abc)}",
            ["Queue"] = "amqp://app:~{keyring(mq) | url}@localhost:5672",
            ["Orders"] = "http://localhost:~{port(5000)}/orders",
            ["Database"] = "retail-~{branch ?? main}",
            ["ConnectionStrings:Chain"] = "Server=localhost;Password=~{file(keys/db.txt) | trim | conn}",
            ["Name"] = "~{prefix($)}retail-${user}",
        };

        ShouldBe(await check.RunOnValues(values), 0, [.. values.Keys.Select(key => (key, Expression))]);
    }

    [Fact]
    public async Task The_section_of_the_package_is_checked_like_any_other()
    {
        var result = await check.RunOnText("""
            {
              "ConfigurationExpressions": {
                "Preset": "stage",
                "GitBranch": "feature/abc-50",
                "Vars": { "Server": "localhost", "Password": "~{keyring(contoso)}", "Pwd": "abc" },
                "Presets": { "stage": { "ConfigurationExpressions": { "Vars": { "Server": "db", "Token": "abc" } } } }
              },
              "Main": "Server=~{var(Server)};Password=~{var(Password) | conn}",
              "Reports": "Server=~{config(ConfigurationExpressions:Vars:Server)};Database=retail"
            }
            """);

        ShouldBe(
            result,
            Found,
            ("ConfigurationExpressions:Preset", Plain),
            ("ConfigurationExpressions:GitBranch", Plain),
            ("ConfigurationExpressions:Vars:Server", Plain),
            ("ConfigurationExpressions:Vars:Password", Expression),
            ("ConfigurationExpressions:Vars:Pwd", Secret),
            ("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Server", Plain),
            ("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Token", Secret),
            ("Main", Expression),
            ("Reports", Expression));
    }

    [Fact]
    public async Task A_value_that_can_be_a_secret_is_found()
    {
        var values = new Dictionary<string, string>
        {
            ["DbPassword"] = "abc",
            ["db_pwd"] = "abc",
            ["ClientSecret"] = "abc",
            ["AccessToken"] = "abc",
            ["apikey"] = "abc",
            ["ConnectionStrings:Main"] = "Server=localhost",
            ["Pair"] = "Server=localhost;Password=abc",
            ["PairInQuotes"] = "Server=localhost;Password=\"abc\"",
            ["PairWithSpaces"] = "host=localhost password=abc",
            ["PairWithARest"] = "Server=localhost;Password=~{env(A)}abc",
            ["PairWithASecondPart"] = "Server=localhost;Password=~{env(A)};abc",
            ["Login"] = "amqp://app:abc@localhost",
            ["LoginWithoutPassword"] = "https://abc@contoso.com",
            ["LoginWithAnExpression"] = "amqp://~{user}:abc@localhost",
            ["LoginAsText"] = "app:abc",
            ["Signature"] = "https://contoso.com/a?sig=abc",
            ["Random"] = "k8Jw2nQx7LpR4tVz",
            ["Hex"] = "9f86d081884c7d659a2feaa0c55ad015",
            ["Guid"] = "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
            ["Hook"] = "https://contoso.com/services/T0A1B2C3/k8Jw2nQx7LpR4tVz",
            ["Odd"] = "abc!d#e",
            ["SecretWithARest"] = "abc-~{branch}",
            ["FallbackInPassword"] = "Server=localhost;Password=~{env(A) ?? abc | conn}",
            ["FallbackInLogin"] = "amqp://app:~{env(A) ?? abc}@localhost",
            ["FallbackOfAStore"] = "~{1pass(op://dev/retail/login) ?? abc}",
            ["FallbackOfAVariable"] = "~{env(DB_PWD) ?? abc}",
            ["FallbackInside"] = "~{keyring(a) ?? ~{env(B) ?? 'abc'}}",
            ["Argument"] = "~{read(https://app:abc@contoso.com)}",
            ["Broken"] = "~{keyring(contoso",
            ["BadName"] = "~{Branch}",
            ["BadFormat"] = "~{branch | to_slug}",
            ["Escaped"] = "~{{keyring(contoso)}",
        };

        ShouldBe(await check.RunOnValues(values), Found, [.. values.Keys.Select(key => (key, Secret))]);
    }

    [Fact]
    public async Task A_short_word_for_a_secret_is_found()
    {
        string[] keys =
        [
            "Pw", "pw", "SftpPw", "SFTPPw", "db_pw", "DBPW", "userpw", "Pw2", "Pin", "PIN", "UserPin", "PinCode", "door-pin",
        ];
        var values = keys.ToDictionary(key => $"Sftp:{key}", _ => "4821");
        values["Pair"] = "Server=localhost;Pin=4821";

        ShouldBe(await check.RunOnValues(values), Found, [.. values.Keys.Select(key => (key, Secret))]);
    }

    [Fact]
    public async Task A_usual_word_with_the_letters_of_a_short_word_is_plain()
    {
        string[] keys =
        [
            "Spin", "SpinCount", "SPIN", "Pinned", "Mapping", "Shipping", "Ping", "Pinterest", "Opinion", "Pipeline", "HttpWebhook",
            "TopWindow", "MapWidth", "http_webhook",
        ];

        ShouldBe(await check.RunOnValues(keys.ToDictionary(key => key, _ => "4821")), 0, [.. keys.Select(key => (key, Plain))]);
    }

    [Fact]
    public async Task A_key_with_letters_that_are_not_ascii_can_have_a_secret()
    {
        var result = await check.RunOnText("""
            {
              // пароль: hunter2
              "пароль": "Winter2026",
              "密码": 4821,
              "contraseña": "~{keyring(contoso)}",
              "größe": "",
              "用户": { "hunter2": "contoso" },
              "City": "Zürich"
            }
            """);

        ShouldBe(
            result,
            Found,
            ("пароль", Secret),
            ("密码", Secret),
            ("contraseña", Expression),
            ("größe", Plain),
            ("用户:<name>", Secret),
            ("City", Plain),
            ("comment in line 2", Secret));
    }

    [Theory]
    [InlineData("Queue", "amqp://app:123;456@mq.contoso.com")]
    [InlineData("Queue", "amqp://app:123,456@mq.contoso.com")]
    [InlineData("Queue", "amqp://app:123?456@mq.contoso.com")]
    [InlineData("Login", "sa:2024Summer")]
    [InlineData("Password", "true")]
    [InlineData("Db", "Server=localhost;Password=true")]
    public async Task A_password_that_looks_like_another_part_is_found(string key, string value) =>
        ShouldBe(await check.RunOnValues(new Dictionary<string, string> { [key] = value }), Found, (key, Secret));

    [Fact]
    public async Task A_name_that_can_be_a_secret_is_not_shown()
    {
        var result = await check.RunOnText("""
            {
              "ApiKeys": { "k8Jw2nQx7LpR4tVz": "partner-a", "hunter2": true },
              "Partners": { "k8Jw2nQx7LpR4tVz": "partner-a", "3f2504e0-4f89-11d3-9a0c-0305e82c3301": { "Url": "https://contoso.com" } },
              "Credentials:App:Name": "contoso",
              "Tokens": ["abc", { "Deep": "abc" }],
              "Server=db;Pin=12": 1,
              "https://app:abc@contoso.com": "partner-a"
            }
            """);

        ShouldBe(
            result,
            Found,
            ("ApiKeys:<name>", Secret),
            ("ApiKeys:<name>", Plain),
            ("Partners:<name>", Secret),
            ("Partners:<name>:Url", Secret),
            ("Credentials:<name>:<name>", Secret),
            ("Tokens:0", Secret),
            ("Tokens:1:<name>", Secret),
            ("<name>", Secret),
            ("<name>", Secret));
    }

    [Fact]
    public async Task A_usual_name_is_shown()
    {
        var result = await check.RunOnText("""
            {
              "$schema": "https://json.schemastore.org/appsettings.json",
              "ConnectionStrings": { "Main": "Server=localhost" },
              "Logging": { "LogLevel": { "Microsoft.EntityFrameworkCore.Database.Command": "Debug" } },
              "MySql": "Server=localhost;AllowPublicKeyRetrieval=true"
            }
            """);

        ShouldBe(
            result,
            Found,
            ("$schema", Plain),
            ("ConnectionStrings:Main", Secret),
            ("Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command", Plain),
            ("MySql", Plain));
    }

    [Fact]
    public async Task One_possible_secret_is_enough_for_exit_code_3()
    {
        var result = await check.RunOnText("""{ "Port": 1, "Door": { "Password": 1234 }, "Name": "~{user}" }""");

        ShouldBe(result, Found, ("Port", Plain), ("Door:Password", Secret), ("Name", Expression));
    }

    [Fact]
    public async Task Comments_and_trailing_commas_are_read_and_a_secret_in_a_comment_is_found()
    {
        ShouldBe(await check.RunOnText("{\n  // the local database\n  \"Db\": \"dev\", /* one */\n}"), 0, ("Db", Plain));

        var result = await check.RunOnText("{\n  \"Db\": \"dev\",\n  // \"Password\": \"abc\"\n}");

        ShouldBe(result, Found, ("Db", Plain), ("comment in line 3", Secret));
    }

    [Fact]
    public async Task A_comment_that_only_names_a_password_has_no_secret()
    {
        var result = await check.RunOnText("""
            {
              // No password here: write ~{keyring(name)}.
              // The token comes from ~{1pass(op://dev/retail/token) ?? '' | trim}, see the wiki
              // "Password": "~{keyring(name)}"
              // password
              /* The connection string of the local database. */
              "Db": "dev"
            }
            """);

        ShouldBe(result, 0, ("Db", Plain));
    }

    [Fact]
    public async Task A_comment_with_a_value_behind_such_a_word_is_found()
    {
        string[] comments =
        [
            "password: abc", "Password = abc", "\"Password\": \"abc\",", "password abc", "the old password is abc", "it was the password abc1",
            "password: ~{env(A) ?? abc}", "ConnectionString: Server=db;Password=abc", "the token k8Jw2nQx7LpR4tVz", "password: ~{keyring(a)}abc",
        ];

        var result = await check.RunOnText($"{{\n{string.Join('\n', comments.Select(comment => $"// {comment}"))}\n}}");

        ShouldBe(result, Found, [.. comments.Select((_, index) => ($"comment in line {index + 2}", Secret))]);
    }

    [Fact]
    public async Task The_example_of_the_documentation_has_no_possible_secret()
    {
        var example = Repository.SitePages["secrets-json.md"].Blocks.Single(block => block.Language == "jsonc").Text;

        ShouldBe(
            await check.RunOnText(example),
            0,
            ("ConnectionStrings:Main", Expression),
            ("Payments:Url", Plain),
            ("Queue", Expression),
            ("ConfigurationExpressions:Vars:Server", Plain));
    }

    [Fact]
    public async Task No_output_has_a_part_of_a_value_or_its_length()
    {
        var result = await check.RunOnText(WithMarker(Marker));
        var longer = await check.RunOnText(WithMarker($"{Marker} {Marker}"));
        var broken = await check.RunOnText($$"""{ "Password": "{{Marker}}", "Db": {{Marker}} }""");

        result.ExitCode.Should().Be(Found);
        broken.ExitCode.Should().Be(2);
        LinesOf(longer).Should().Equal(LinesOf(result));
        LinesOf(result).Should().Contain($"Password: {Secret}").And.Contain($"Name: {Plain}").And.Contain($"Expression: {Expression}");
        foreach (var each in new[] { result, longer, broken })
        {
            for (var i = 0; i <= Marker.Length - 4; i++)
                (each.Output + each.Error).Should().NotContain(Marker.Substring(i, 4));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{ \"A\": ")]
    public async Task A_file_that_is_not_an_object_of_json_cannot_be_read(string text)
    {
        var result = await check.RunOnText(text);

        result.ExitCode.Should().Be(2);
        result.Error.Should().Contain("JSON");
    }

    [Fact]
    public async Task A_folder_with_a_project_and_an_id_give_the_file_of_the_user()
    {
        const string id = "contoso-orders";
        var root = Path.GetFullPath(Path.Combine(check.Write("""{ "Port": 1 }""", "Microsoft", "UserSecrets", id, "secrets.json"), "../../../.."));
        var home = Path.GetFullPath(Path.Combine(check.Write("""{ "Host": "a" }""", ".microsoft", "usersecrets", id, "secrets.json"), "../../../.."));
        var project = check.Write(
            $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><Name>orders</Name><UserSecretsId>contoso-$(Name)</UserSecretsId></PropertyGroup></Project>""",
            "Contoso.Orders.csproj");
        var windows = new Dictionary<string, string?> { ["APPDATA"] = root };
        var unix = new Dictionary<string, string?> { ["APPDATA"] = null, ["HOME"] = home };

        ShouldBe(await SecretsCheck.Run([id], windows), 0, ("Port", Plain));
        ShouldBe(await SecretsCheck.Run(["."], windows, Path.GetDirectoryName(project)), 0, ("Port", Plain));
        ShouldBe(await SecretsCheck.Run([id], unix), 0, ("Host", Plain));
    }

    [Fact]
    public async Task A_file_that_does_not_exist_is_named()
    {
        var folder = Path.GetDirectoryName(check.Write("", "empty.txt"))!;

        var noFile = await SecretsCheck.Run(["contoso-missing"], new Dictionary<string, string?> { ["APPDATA"] = folder });
        var noProject = await SecretsCheck.Run([folder]);

        noFile.ExitCode.Should().Be(2);
        noFile.Error.Should().Contain("does not exist").And.Contain(Path.Combine(folder, "Microsoft", "UserSecrets", "contoso-missing"));
        noProject.ExitCode.Should().Be(2);
        noProject.Error.Should().Contain("project");
    }

    [Fact]
    public async Task Every_letter_of_a_path_and_a_name_is_shown()
    {
        var file = check.Write("""{ "做好事": 1 }""", "做好事", "secrets.json");
        var missing = Path.Combine(Path.GetDirectoryName(file)!, "missing.json");

        var result = await SecretsCheck.Run([file]);
        var noFile = await SecretsCheck.Run([missing]);

        ShouldBe(result, Found, ("做好事", Secret));
        result.Output.Should().Contain($"File: {file}");
        noFile.Error.Should().Contain(missing);
    }

    private static string WithMarker(string marker) => $$"""
        {
          // {{marker}} password
          "Password": "{{marker}}",
          "Name": "{{marker}}",
          "Url": "https://app:{{marker}}@contoso.com/{{marker}}",
          "Pair": "Server={{marker}};Password={{marker}}",
          "Expression": "~{env({{marker}})}",
          "Fallback": "~{keyring({{marker}}) ?? {{marker}}}",
          "Broken": "~{keyring({{marker}}",
          "List": ["{{marker}}", { "Token": "{{marker}}" }]
        }
        """;

    private static List<string> LinesOf(ProcessResult result) =>
        [.. result.Output.ReplaceLineEndings("\n").Split('\n').Where(line => !line.StartsWith("File: ", StringComparison.Ordinal))];

    private static void ShouldBe(ProcessResult result, int exitCode, params (string Key, string Kind)[] expected)
    {
        result.Error.Should().BeEmpty();
        LinesOf(result).Where(line => line.Contains(": ", StringComparison.Ordinal))
            .Should().Equal(expected.Select(each => $"{each.Key}: {each.Kind}"));
        result.ExitCode.Should().Be(exitCode);
    }
}
