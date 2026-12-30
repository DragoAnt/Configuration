using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed class ValidatedSettings
{
    public string? Db { get; set; }
}

internal static class ValidatedSettingsExtensions
{
    public static void AddValidatedSettings(this IServiceCollection services) => services
        .AddOptions<ValidatedSettings>()
        .BindConfiguration("Contoso")
        .Validate(_ => true)
        .ValidateOnStart();
}

internal sealed class ReadingService : RecordingService
{
    public ReadingService(IConfiguration configuration) => _ = configuration["Other"];
}
