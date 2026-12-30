using System.Net;

namespace DragoAnt.Configuration.Expressions;

/// <summary>The proxy that the variables HTTP_PROXY, HTTPS_PROXY, ALL_PROXY and NO_PROXY name, with the rules of .NET.</summary>
internal sealed class EnvironmentProxy : IWebProxy
{
    private readonly Uri? _http;
    private readonly Uri? _https;
    private readonly string[] _direct;

    private EnvironmentProxy(Uri? http, Uri? https, string? direct)
    {
        (_http, _https) = (http, https);
        _direct = [.. (direct ?? "").Split(',').Select(host => host.Trim()).Where(host => host.Length > 0)];
        Credentials = FindLogins(http, https);
    }

    public ICredentials? Credentials { get; set; }

    /// <summary>Returns null when no variable names a proxy, so the one of the system counts.</summary>
    public static EnvironmentProxy? Find(Func<string, string?> readVariable)
    {
        var all = Read("ALL_PROXY");
        var http = Read("HTTP_PROXY") ?? all;
        var https = Read("HTTPS_PROXY") ?? all;
        return http is null && https is null ? null : new(http, https, readVariable("NO_PROXY"));

        Uri? Read(string variable) => Parse(variable, readVariable(variable));
    }

    public Uri? GetProxy(Uri destination) =>
        _direct.Any(host => Matches(host, destination.Host)) ? null
        : destination.Scheme == Uri.UriSchemeHttps ? _https
        : _http;

    public bool IsBypassed(Uri host) => GetProxy(host) is null;

    // ".contoso.com" is the domain and everything in it, "contoso.com" is only this host.
    private static bool Matches(string pattern, string host) => pattern[0] == '.'
        ? host.EndsWith(pattern, StringComparison.OrdinalIgnoreCase) || string.Equals(pattern[1..], host, StringComparison.OrdinalIgnoreCase)
        : string.Equals(pattern, host, StringComparison.OrdinalIgnoreCase);

    private static Uri? Parse(string variable, string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        var address = text.Trim();
        return Uri.TryCreate(address.Contains("://", StringComparison.Ordinal) ? address : $"http://{address}", UriKind.Absolute, out var uri)
            ? uri
            : throw Errors.FunctionStopped(
                $"the variable {variable} has no address of a proxy that can be read.",
                "write it like http://proxy.contoso.com:8080, and a special character of the user or the password as its code, for example %23 for #.");
    }

    private static CredentialCache? FindLogins(params Uri?[] proxies)
    {
        CredentialCache? logins = null;
        foreach (var proxy in proxies.OfType<Uri>().Where(proxy => proxy.UserInfo.Length > 0).Distinct())
        {
            var parts = proxy.UserInfo.Split([':'], 2);
            var password = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            (logins ??= []).Add(proxy, "Basic", new(Uri.UnescapeDataString(parts[0]), password));
        }

        return logins;
    }
}
