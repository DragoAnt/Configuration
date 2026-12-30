namespace DragoAnt.Configuration.Expressions;

internal sealed class VaultRequestBuilder(ExpressionContext context, Func<string, string?> readVariable)
{
    private const string AddressVariable = "VAULT_ADDR";
    private const string TokenVariable = "VAULT_TOKEN";
    private const string TokenFile = ".vault-token";

    public HttpRequestMessage Build(string? address, string mount, string? space, string path)
    {
        if (!IsSafe(path))
        {
            throw context.Fail(
                "the path of the secret has an empty part, '.' or '..'.",
                "write it like app/db, without the mount and without '/' at the start or the end.");
        }

        if (!IsSafe(mount))
        {
            throw context.Fail(
                "the mount has an empty part, '.' or '..'.",
                "set Mount of VaultExtension to a path like secret, without '/' at the start or the end.");
        }

        var server = FindAddress(address).GetLeftPart(UriPartial.Path).TrimEnd('/');
        var request = new HttpRequestMessage(HttpMethod.Get, $"{server}/v1/{Escape(mount)}/data/{Escape(path)}");
        request.Headers.Add("X-Vault-Token", FindToken());
        if (NotBlank(space) is { } name)
        {
            request.Headers.Add("X-Vault-Namespace", IsHeader(name) ? name : throw context.Fail(
                "the namespace has a character that is not allowed.",
                "set Namespace of VaultExtension to ASCII text without spaces."));
        }

        return request;
    }

    private Uri FindAddress(string? setting)
    {
        var text = NotBlank(setting) ?? NotBlank(readVariable(AddressVariable)) ?? throw context.Fail(
            "the address of the Vault server is not set.",
            $"set Address of VaultExtension or the variable {AddressVariable}.");

        return Uri.TryCreate(text, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
                ? address
                : throw context.Fail(
                    "the address of the Vault server is not an http or https address.",
                    $"write Address of VaultExtension or the variable {AddressVariable} like https://vault.contoso.com:8200.");
    }

    private string FindToken()
    {
        var home = FindHome();
        var token = NotBlank(readVariable(TokenVariable)) ?? NotBlank(home is null ? null : ReadTokenFile(home)) ?? throw (home is null
            ? context.Fail(
                $"there is no Vault token; the file {TokenFile} was not read, because HOME is not set to an absolute path.",
                $"correct HOME and log in with 'vault login', or set the variable {TokenVariable}.")
            : context.Unavailable(
                "there is no Vault token.",
                $"log in with 'vault login', or set the variable {TokenVariable}."));

        return IsHeader(token) ? token : throw context.Fail(
            "the Vault token has a character that is not allowed.",
            $"log in again with 'vault login', or correct the variable {TokenVariable}.");
    }

    private string? FindHome()
    {
        // The Vault command also takes HOME first, on Windows too.
        var home = NotBlank(readVariable("HOME")) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.IsPathFullyQualified(home) ? home : null;
    }

    private string? ReadTokenFile(string home)
    {
        var file = Path.Combine(home, TokenFile);
        try
        {
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw context.Fail(
                $"the file ~/{TokenFile} cannot be read.",
                $"check who can read it, or set the variable {TokenVariable}.");
        }
    }

    private static string? NotBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static bool IsHeader(string text) => text.All(character => character is > ' ' and <= '~');

    private static bool IsSafe(string path) => path.Split('/').All(part => part is not ("" or "." or ".."));

    private static string Escape(string path) => string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
}
