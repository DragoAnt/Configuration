using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
#if NET11_0_OR_GREATER
using Microsoft.Extensions.Options;
#endif

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>The services with which the host runs the check before everything else.</summary>
internal static class StartupCheckServices
{
#if NET11_0_OR_GREATER
    // .NET 11 validates the options before it creates the hosted services, older versions do it after that.
    private static readonly ServiceDescriptor[] All =
    [
        ServiceDescriptor.Singleton<ExpressionStartupCheck, ExpressionStartupCheck>(),
        ServiceDescriptor.Singleton<IAsyncStartupValidator, CheckBeforeValidation>(),
        ServiceDescriptor.Singleton<IHostedService>(services => services.GetRequiredService<ExpressionStartupCheck>()),
    ];

    private sealed class CheckBeforeValidation(IServiceProvider services) : IAsyncStartupValidator
    {
        public Task ValidateAsync(CancellationToken cancellationToken)
        {
            services.GetRequiredService<ExpressionStartupCheck>();
            return Task.CompletedTask;
        }
    }
#else
    private static readonly ServiceDescriptor[] All = [ServiceDescriptor.Singleton<IHostedService, ExpressionStartupCheck>()];
#endif

    // Hosted services are created and started in the order of their registration.
    public static void PutFirst(IServiceCollection services)
    {
        foreach (var service in All)
        {
            services.Remove(service);
            services.Insert(0, service);
        }
    }
}
