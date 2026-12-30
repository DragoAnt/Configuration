using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds the port of this machine that leads to a running container, with the command <c>docker</c>.</summary>
/// <remarks><see href="https://dragoant.github.io/Configuration/docker/#the-first-value"/></remarks>
/// <example><code>o.AddExtension&lt;DockerExtension&gt;();</code></example>
public sealed class DockerExtension : ExpressionExtension<ExpressionContext>
{
    /// <inheritdoc/>
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    /// <inheritdoc/>
    protected internal override void AddBuiltIns() => AddFunc(Names.Docker, Read);

    internal static string? FindPort(string? output) => output?
        .Split('\n', StringSplitOptions.TrimEntries)
        .Select(line => IPEndPoint.TryParse(line, out var address) ? address : null)
        .FirstOrDefault(address => address is { AddressFamily: AddressFamily.InterNetwork, Port: > 0 })?
        .Port.ToString(CultureInfo.InvariantCulture);

    private static string? Read(ExpressionContext context, string container, string port)
    {
        if (!IsName(container))
        {
            throw context.Fail(
                "the container name is not valid.",
                "use letters, digits, '_', '.' and '-', and start with a letter or a digit.");
        }

        if (!ushort.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number == 0)
        {
            throw context.Fail(
                "the port is not a number from 1 to 65535.",
                "use the TCP port inside the container, like 5432.");
        }

        var output = context.WithTool(
            "docker",
            "install Docker, then restart the terminal and the IDE, see https://dragoant.github.io/Configuration/docker/.",
            () => context.RunCommand("docker", "port", container, $"{number}/tcp"));
        return FindPort(output) ?? throw context.Fail(
            "docker shows no IPv4 host port for this container and port.",
            "start Docker and the container, and publish the port; 'docker ps' shows the running containers and their ports.");
    }

    // The first character matters: a name like --help would be an option of the command.
    private static bool IsName(string text) =>
        text.Length > 0
        && char.IsAsciiLetterOrDigit(text[0])
        && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '-');

    /// <summary>The names of the functions of this extension, for a fallback or a test.</summary>
    /// <remarks><see href="https://dragoant.github.io/Configuration/docker/#the-first-value"/></remarks>
    /// <example><code>docker.AddFallback(DockerExtension.Names.Docker, (ctx, container, port) => port);</code></example>
    public static class Names
    {
        /// <summary>The host port of a TCP port of a container, written as <c>~{docker(container, port)}</c>.</summary>
        /// <remarks>
        /// A stopped or missing container is an error and not "no value", so <c>??</c> hides it only with <c>FallbackOnFailure</c>:
        /// <see href="https://dragoant.github.io/Configuration/docker/#errors"/>
        /// </remarks>
        /// <example><code>"Main": "Host=localhost;Port=~{docker(contoso-db, 5432)}"</code></example>
        public const string Docker = "docker";
    }
}
