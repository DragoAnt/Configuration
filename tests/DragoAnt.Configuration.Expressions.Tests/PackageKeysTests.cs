using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>Everything that the package reads for itself is in its one section.</summary>
public sealed class PackageKeysTests
{
    [Theory]
    [InlineData("ConfigurationExpressions")]
    [InlineData("Contoso:Expressions")]
    public void The_package_reads_no_key_outside_of_its_section(string section)
    {
        var source = new RecordingSource(new()
        {
            [$"{section}:Vars:server"] = "db1",
            [$"{section}:Preset"] = "stage",
            [$"{section}:Presets:stage:{section}:Vars:server"] = "db2",
            [$"{section}:GitBranch"] = "feature/ABC-50",
            ["Db"] = "~{var(server)} ~{preset} ~{branch} ~{ticket} ~{worktree ?? main} ~{port(5000)}",
        });
        using var folder = new TempFolder();
        var root = new ConfigurationBuilder().Add(source).AddExpressions(ExpressionMode.Expand, o =>
        {
            o.SectionName = section;
            o.ContentRoot = folder.Path;
            o.UsePresets().AddExtension<GitExtension>(git => git.TicketProjects = ["ABC"]);
        }).Build();
        source.Keys.Clear();

        root["Db"].Should().Be("db2 stage feature/ABC-50 ABC-50 main 5000");

        var keys = source.Keys.Distinct().ToList();
        keys.Should().Contain([$"{section}:Presets:stage:{section}:Vars:server", $"{section}:Preset", $"{section}:GitBranch"]);
        keys.Should().OnlyContain(key => key == "Db" || key.StartsWith($"{section}:"));
    }

    private sealed class RecordingSource(Dictionary<string, string?> values) : IConfigurationSource
    {
        public ConcurrentQueue<string> Keys { get; } = new();

        public IConfigurationProvider Build(IConfigurationBuilder builder) => new Provider(values, Keys);

        private sealed class Provider : ConfigurationProvider
        {
            private readonly ConcurrentQueue<string> _keys;

            public Provider(Dictionary<string, string?> values, ConcurrentQueue<string> keys)
            {
                _keys = keys;
                Data = new Dictionary<string, string?>(values, StringComparer.OrdinalIgnoreCase);
            }

            public override bool TryGet(string key, out string? value)
            {
                _keys.Enqueue(key);
                return base.TryGet(key, out value);
            }

            public override IEnumerable<string> GetChildKeys(IEnumerable<string> earlierKeys, string? parentPath)
            {
                _keys.Enqueue(parentPath ?? "");
                return base.GetChildKeys(earlierKeys, parentPath);
            }
        }
    }
}
