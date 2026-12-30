using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed record VaultRequest(string Method, string Target, string? Token, string? Namespace);

internal sealed class FakeVault : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ConcurrentQueue<VaultRequest> _requests = new();

    private FakeVault(WebApplication app) => _app = app;

    public string Address => _app.Urls.Single();

    public IReadOnlyList<VaultRequest> Requests => [.. _requests];

    public static Task<FakeVault> Start(int status, string body, string? location = null) => Start(context =>
    {
        context.Response.StatusCode = status;
        if (location is not null)
            context.Response.Headers.Location = location;
        return status == StatusCodes.Status204NoContent ? Task.CompletedTask : context.Response.WriteAsync(body);
    });

    public static async Task<FakeVault> Start(RequestDelegate answer)
    {
        var builder = WebApplication.CreateEmptyBuilder(new());
        builder.WebHost.UseKestrelCore().UseUrls("http://127.0.0.1:0");
        var server = new FakeVault(builder.Build());
        server._app.Run(context =>
        {
            server._requests.Enqueue(new(
                context.Request.Method,
                context.Features.GetRequiredFeature<IHttpRequestFeature>().RawTarget,
                context.Request.Headers["X-Vault-Token"],
                context.Request.Headers["X-Vault-Namespace"]));
            return answer(context);
        });
        await server._app.StartAsync(TestContext.Current.CancellationToken);
        return server;
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
