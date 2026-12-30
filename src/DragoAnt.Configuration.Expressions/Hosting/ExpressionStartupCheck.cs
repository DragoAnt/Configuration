using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragoAnt.Configuration.Expressions.Hosting;

internal sealed class ExpressionStartupCheck : IHostedService
{
    // Constructors of other hosted services and the validation of options read values before any service starts.
    public ExpressionStartupCheck(IConfiguration configuration, IServiceProvider services) =>
        ExpressionVerifier.VerifyAtStart(configuration, services.GetRequiredService<ILoggerFactory>);

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
