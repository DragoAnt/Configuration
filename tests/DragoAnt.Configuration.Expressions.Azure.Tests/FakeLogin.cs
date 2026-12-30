using System.Collections.Concurrent;
using Azure.Core;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Gives a fixed token, or fails.</summary>
internal sealed class FakeLogin(string token = "token", Exception? error = null, Action? onCall = null) : TokenCredential
{
    private readonly ConcurrentQueue<TokenRequestContext> _calls = new();

    public int Calls => _calls.Count;

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        _calls.Enqueue(requestContext);
        onCall?.Invoke();
        return error is null ? new(token, DateTimeOffset.UtcNow.AddHours(1)) : throw error;
    }

    public override ValueTask<AccessToken> GetTokenAsync(
        TokenRequestContext requestContext,
        CancellationToken cancellationToken) => new(GetToken(requestContext, cancellationToken));
}
