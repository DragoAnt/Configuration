using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Provider;

internal sealed class RememberingSource(IConfigurationSource source) : IConfigurationSource
{
    public IConfigurationProvider? Provider { get; private set; }

    public static void Wrap(IList<IConfigurationSource> sources)
    {
        for (var index = 0; index < sources.Count; index++)
        {
            if (sources[index] is not (RememberingSource or ExpressionConfigurationSource))
                sources[index] = new RememberingSource(sources[index]);
        }
    }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => Provider = source.Build(builder);
}
