using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Tests;

[Collection(PathVariableTests.Name)]
public sealed class OnePasswordExtensionTests : IDisposable
{
    private const string Secret = ExtensionReader<OnePasswordExtension>.Secret;
    private const string Reference = "op://dev/retail/password";
    private const string Page = "https://dragoant.github.io/Configuration/1password/";

    private readonly PathVariable _path = new();
    private readonly ExtensionReader<OnePasswordExtension> _reader = new();
    private readonly FakeCommand _op;
    private Reply? _reply = new(0, Secret);

    public OnePasswordExtensionTests()
    {
        _op = new("op", _ => _reply);
        _path.PutFirst(_op.Folder);
    }

    public void Dispose()
    {
        _path.Dispose();
        _op.Dispose();
        _reader.Dispose();
    }

    [Fact]
    public void The_value_is_read_with_op()
    {
        _reader.Read($"Password=~{{1pass({Reference})}}").Should().Be($"Password={Secret}");

        _op.Calls.Should().ContainSingle().Which.Should().Equal("read", "--no-newline", Reference);
        _reader.Entries.Should().ContainSingle();
    }

    [Fact]
    public void The_name_is_a_constant() => OnePasswordExtension.Names.OnePass.Should().Be("1pass");

    [Fact]
    public void The_account_is_passed_when_it_is_set()
    {
        _reader.Read($"~{{1pass({Reference})}}", op => op.Account = "contoso.1password.com").Should().Be(Secret);

        _op.Calls.Should().ContainSingle().Which.Should()
            .Equal("read", "--no-newline", Reference, "--account", "contoso.1password.com");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void An_empty_account_is_not_passed(string account)
    {
        _reader.Read($"~{{1pass({Reference})}}", op => op.Account = account).Should().Be(Secret);

        _op.Calls.Should().ContainSingle().Which.Should().Equal("read", "--no-newline", Reference);
    }

    [Theory]
    [InlineData("~{1pass('op://dev/Retail, old/password')}", "op://dev/Retail, old/password")]
    [InlineData("~{1pass(op://dev/retail/one-time password?attribute=otp)}", "op://dev/retail/one-time password?attribute=otp")]
    public void A_reference_reaches_op_unchanged(string text, string reference)
    {
        _reader.Read(text).Should().Be(Secret);

        _op.Calls.Should().ContainSingle().Which.Should().Equal("read", "--no-newline", reference);
    }

    [Theory]
    [InlineData("two spaces  ")]
    [InlineData(" ab;cd ü € ")]
    [InlineData("")]
    public void The_output_is_the_value(string value)
    {
        _reply = new(0, value);

        _reader.Read($"~{{1pass({Reference})}}").Should().Be(value);
    }

    [Theory]
    [InlineData("~{1pass(op://dev/retail/password)}")]
    [InlineData("~{1pass(op://dev/retail/password) ?? hunter2}")]
    public void A_failure_of_op_is_an_error_and_never_no_value(string text)
    {
        _reply = new(1, Secret, $"[ERROR] {Secret}");

        _reader.Fail(text).Should().Contain("failed: 1Password did not give the value.")
            .And.Contain("""Fix: run op read "<reference>" in a terminal""");
    }

    [Fact]
    public void The_fix_names_the_account_option_when_an_account_is_set()
    {
        _reply = new(1);

        _reader.Fail($"~{{1pass({Reference})}}", op => op.Account = Secret).Should()
            .Contain("""run op read "<reference>" --account <account> in a terminal""");
    }

    [Fact]
    public void A_fallback_in_the_text_replaces_a_failure_only_when_it_is_allowed()
    {
        _reply = new(1, Secret, Secret);

        _reader.Read($"~{{1pass({Reference}) ?? dev}}", op => op.FallbackOnFailure = true).Should().Be("dev");

        _reader.Entries.Should().ContainSingle().Which.Level.Should().Be(LogLevel.Warning);
    }

    [Fact]
    public void A_fallback_in_code_gets_the_reference()
    {
        _reply = new(1, Secret, Secret);

        var value = _reader.Read(
            $"~{{1pass({Reference})}}",
            op => op.AddFallback(OnePasswordExtension.Names.OnePass, (_, reference) => $"for {reference}"));

        value.Should().Be($"for {Reference}");
    }

    [Theory]
    [InlineData("~{1pass('hunter2')}")]
    [InlineData("~{1pass('--hunter2')}")]
    [InlineData("~{1pass('')}")]
    [InlineData("~{1pass('OP://dev/hunter2/password')}")]
    public void A_text_that_is_not_a_reference_is_an_error_before_op_starts(string text)
    {
        _reader.Fail(text).Should().Contain("the reference does not start with op://.")
            .And.Contain("Copy Secret Reference").And.Contain(Page);

        _op.Calls.Should().BeEmpty();
    }

    [Fact]
    public void Without_op_the_error_names_the_setup_page()
    {
        using var empty = new TempFolder();
        _path.Set(empty.Path);

        _reader.Fail($"~{{1pass({Reference}) ?? hunter2}}").Should()
            .Contain("the command 'op' is not found.").And.Contain("Fix: install").And.Contain(Page);
    }

    [Fact]
    public void Op_that_waits_is_stopped_after_the_time_of_the_extension()
    {
        _reply = null;

        _reader.Fail($"~{{1pass({Reference}) ?? hunter2}}", op => op.FunctionTimeout = TimeSpan.FromMilliseconds(500)).Should()
            .Contain("took longer than 0.5 s").And.Contain("FunctionTimeout");
    }

    [Fact]
    public void The_time_is_30_seconds_by_default()
    {
        TimeSpan? time = null;

        new ConfigurationBuilder().AddExpressions(
            ExpressionMode.Expand,
            o => o.AddExtension<OnePasswordExtension>(op => time = op.FunctionTimeout ?? o.FunctionTimeout));

        time.Should().Be(TimeSpan.FromSeconds(30));
    }
}
