namespace DragoAnt.Configuration.Expressions;

internal static class HttpCompatibility
{
    /// <summary>The method of .NET, which needs no thread of the pool; .NET Framework does not have it.</summary>
    internal static Func<HttpClient, HttpRequestMessage, CancellationToken, HttpResponseMessage>? SendOfRuntime { get; } =
        typeof(HttpClient).GetMethod("Send", [typeof(HttpRequestMessage), typeof(CancellationToken)])
            ?.CreateDelegate(typeof(Func<HttpClient, HttpRequestMessage, CancellationToken, HttpResponseMessage>))
            as Func<HttpClient, HttpRequestMessage, CancellationToken, HttpResponseMessage>;

    public static HttpResponseMessage Send(this HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken) =>
        SendOfRuntime is { } send
            ? send(client, request, cancellationToken)
            : client.SendAsync(request, cancellationToken).GetAwaiter().GetResult();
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
