using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DragoAnt.Configuration.Expressions.Hosting;

/// <summary>The services with which the host runs the check before everything else.</summary>
internal static class StartupCheckServices
{
    private static readonly ServiceDescriptor Check = ServiceDescriptor.Singleton<ExpressionStartupCheck, ExpressionStartupCheck>();

    private static readonly ServiceDescriptor HostedCheck =
        ServiceDescriptor.Singleton<IHostedService>(services => services.GetRequiredService<ExpressionStartupCheck>());

    public static void PutFirst(IServiceCollection services)
    {
        if (!services.Contains(Check))
        {
            services.Add(Check);
            AddToValidation(services);
        }

        // Hosted services are created and started in the order of their registration.
        services.Remove(HostedCheck);
        services.Insert(0, HostedCheck);
    }

    // Version 11 of the host validates options before it creates the hosted services; its validator now needs the check.
    private static void AddToValidation(IServiceCollection services) => services
        .AddOptions<CheckedOptions>()
        .Configure<ExpressionStartupCheck>((_, _) => { })
        .ValidateOnStart();

    private sealed class CheckedOptions;
}
