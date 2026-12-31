using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record VaultRequest(string Method, string Target, string? Token, string? Namespace);

/// <summary>A small web server on plain sockets, so it runs in every target and needs no thread of the pool.</summary>
internal sealed class FakeVault : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentQueue<VaultRequest> _requests = new();
    private readonly CancellationTokenSource _end = new();
    private readonly byte[] _answer;
    private readonly bool _isComplete;

    private FakeVault(string answer, bool isComplete)
    {
        (_answer, _isComplete) = (Encoding.UTF8.GetBytes(answer), isComplete);
        _listener.Start();
        Address = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        Run(Listen);
    }

    public string Address { get; }

    public IReadOnlyList<VaultRequest> Requests => [.. _requests];

    public static Task<FakeVault> Start(int status, string body, string? location = null)
    {
        var redirect = location is null ? "" : $"Location: {location}\r\n";
        // 204 must not have a length.
        var length = status == 204 ? "" : $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n";
        return Task.FromResult(new FakeVault(
            $"HTTP/1.1 {status} Test\r\n{redirect}{length}Connection: close\r\n\r\n{(status == 204 ? "" : body)}",
            isComplete: true));
    }

    /// <summary>Sends the start of an answer and nothing more.</summary>
    public static Task<FakeVault> StartWithoutEnd(string body) => Task.FromResult(new FakeVault(
        $"HTTP/1.1 200 Test\r\nContent-Length: {Encoding.UTF8.GetByteCount(body) + 1000}\r\n\r\n{body}",
        isComplete: false));

    public ValueTask DisposeAsync()
    {
#pragma warning disable VSTHRD103 // CancelAsync needs a thread of the pool.
        _end.Cancel();
#pragma warning restore VSTHRD103
        _listener.Stop();
        return default;
    }

    private static void Run(Action action) => new Thread(() => action()) { IsBackground = true }.Start();

    private void Listen()
    {
        try
        {
            while (true)
            {
                var client = _listener.AcceptTcpClient();
                Run(() => Serve(client));
            }
        }
        catch (Exception) when (_end.IsCancellationRequested)
        {
            // The test is over.
        }
    }

    private void Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                Serve(client.GetStream());
            }
            catch (IOException)
            {
                // The client gave up.
            }
        }
    }

    private void Serve(NetworkStream stream)
    {
        var reader = new StreamReader(stream, Encoding.ASCII);
        if (reader.ReadLine()?.Split(' ') is not [var method, var target, _])
            return;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            var colon = line.IndexOf(':');
            headers[line[..colon]] = line[(colon + 1)..].Trim();
        }

        _requests.Enqueue(new(method, target, Find("X-Vault-Token"), Find("X-Vault-Namespace")));
        stream.Write(_answer, 0, _answer.Length);
        if (!_isComplete)
            _end.Token.WaitHandle.WaitOne(TimeSpan.FromMinutes(1));

        string? Find(string name) => headers.TryGetValue(name, out var value) ? value : null;
    }
}
