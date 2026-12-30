using System.Collections.Concurrent;
using System.Net;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Lets no request go to the real AWS, and remembers which hosts were asked for.</summary>
internal sealed class ClosedProxy : IWebProxy
{
    private static readonly Uri NobodyListens = new("http://127.0.0.1:1");

    private readonly ConcurrentQueue<string> _hosts = new();

    public static ClosedProxy Instance { get; } = new();

    public IReadOnlyList<string> Hosts => [.. _hosts];

    public ICredentials? Credentials { get; set; }

    public Uri GetProxy(Uri destination)
    {
        _hosts.Enqueue(destination.Host);
        return NobodyListens;
    }

    public bool IsBypassed(Uri host) =>
        !host.Host.EndsWith(".amazonaws.com", StringComparison.Ordinal) && !host.Host.EndsWith(".aws", StringComparison.Ordinal);
}
