namespace DragoAnt.Configuration.Expressions;

internal static class HttpCompatibility
{
    /// <summary>The method of .NET, which needs no thread of the pool; .NET Framework does not have it.</summary>
    internal static Func<HttpClient, HttpRequestMessage, HttpCompletionOption, CancellationToken, HttpResponseMessage>? SendOfRuntime { get; } =
        typeof(HttpClient).GetMethod("Send", [typeof(HttpRequestMessage), typeof(HttpCompletionOption), typeof(CancellationToken)])
            ?.CreateDelegate(typeof(Func<HttpClient, HttpRequestMessage, HttpCompletionOption, CancellationToken, HttpResponseMessage>))
            as Func<HttpClient, HttpRequestMessage, HttpCompletionOption, CancellationToken, HttpResponseMessage>;

    public static HttpResponseMessage Send(
        this HttpClient client,
        HttpRequestMessage request,
        HttpCompletionOption option,
        CancellationToken cancellationToken) =>
        SendOfRuntime is { } send
            ? send(client, request, option, cancellationToken)
#pragma warning disable VSTHRD002 // .NET Framework has only SendAsync.
            : client.SendAsync(request, option, cancellationToken).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
}

/// <summary>The handler of the runtime with the proxy rules of .NET.</summary>
internal sealed class SocketsHttpHandler : HttpClientHandler
{
    public SocketsHttpHandler()
    {
        // .NET reads these variables itself; .NET Framework knows only the proxy of the system.
        if (HttpCompatibility.SendOfRuntime is null && EnvironmentProxy.Find(Environment.GetEnvironmentVariable) is { } proxy)
            Proxy = proxy;
    }
}
