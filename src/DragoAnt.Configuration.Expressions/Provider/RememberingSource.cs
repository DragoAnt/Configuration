using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class RememberingSource(IConfigurationSource source) : IConfigurationSource
{
    /// <summary>The source as the application has added it.</summary>
    public IConfigurationSource Source { get; } = source;

    public IConfigurationProvider? Provider { get; private set; }

    public static void Wrap(IList<IConfigurationSource> sources)
    {
        for (var index = 0; index < sources.Count; index++)
        {
            if (sources[index] is not (RememberingSource or ExpressionConfigurationSource))
                sources[index] = new RememberingSource(sources[index]);
        }
    }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider = Source.Build(builder);
}
