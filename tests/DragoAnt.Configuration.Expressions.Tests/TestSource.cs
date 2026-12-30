using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

internal sealed class TestSource(string key, string value) : IConfigurationSource
{
    public const string Name = "the contoso source";

    public int Loads { get; private set; }

    public int Reads { get; private set; }

    public int NameReads { get; private set; }

    public IConfigurationProvider Build(IConfigurationBuilder builder) => new Provider(this, key, value);

    private sealed class Provider(TestSource source, string key, string value) : ConfigurationProvider
    {
        public override void Load()
        {
            source.Loads++;
            Data[key] = value;
        }

        public override bool TryGet(string key, out string? value)
        {
            source.Reads++;
            return base.TryGet(key, out value);
        }

        public override string ToString()
        {
            source.NameReads++;
            return Name;
        }
    }
}
