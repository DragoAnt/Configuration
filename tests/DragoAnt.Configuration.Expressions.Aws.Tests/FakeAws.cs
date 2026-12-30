using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record AwsRequest(string Target, string Login, string Body);

/// <summary>Answers like AWS on a local port, for the errors that a container cannot give.</summary>
internal sealed class FakeAws : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<AwsRequest> _requests = new();
    private readonly int _status;
    private readonly string? _answer;

    private FakeAws(int status, string? answer)
    {
        (_status, _answer) = (status, answer);
        Url = $"http://localhost:{FreePort()}";
        _listener.Prefixes.Add($"{Url}/");
        _listener.Start();
        _ = AnswerAll();
    }

    public string Url { get; }

    public IReadOnlyList<AwsRequest> Requests => [.. _requests];

    public static FakeAws Answers(string json) => new(200, json);

    public static FakeAws Fails(string code, int status = 400) =>
        new(status, $$"""{"__type":"{{code}}","message":"hunter2","Message":"hunter2"}""");

    public static FakeAws NeverAnswers() => new(200, null);

    public static string UnusedUrl() => $"http://127.0.0.1:{FreePort()}";

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
        _stop.Dispose();
    }

    private static int FreePort()
    {
        using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        probe.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.LocalEndPoint!).Port;
    }

    private async Task AnswerAll()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
                await Answer(await _listener.GetContextAsync());
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
    }

    private async Task Answer(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream);
        _requests.Enqueue(new(
            context.Request.Headers["X-Amz-Target"] ?? "",
            context.Request.Headers["Authorization"] ?? "",
            await reader.ReadToEndAsync(_stop.Token)));
        if (_answer is null)
            await Task.Delay(Timeout.Infinite, _stop.Token);

        var body = Encoding.UTF8.GetBytes(_answer!);
        context.Response.StatusCode = _status;
        context.Response.ContentType = "application/x-amz-json-1.1";
        context.Response.ContentLength64 = body.Length;
        await context.Response.OutputStream.WriteAsync(body, _stop.Token);
        context.Response.Close();
    }
}
