using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A Linux container with an unlocked GNOME keyring; the commands run in its D-Bus session.</summary>
internal sealed class KeyringContainer : IAsyncDisposable
{
    private const string Start =
        """
        exec dbus-run-session -- sh -c '
            printf %s "$DBUS_SESSION_BUS_ADDRESS" > /tmp/bus
            printf test | gnome-keyring-daemon --unlock --components=secrets
            touch /tmp/ready
            exec sleep 3600'
        """;

    private readonly IContainer _container;

    private KeyringContainer(IImage image) => _container = new ContainerBuilder(image)
        // The daemon has this capability on its file and does not start without it.
        .WithCreateParameterModifier(parameters => parameters.HostConfig!.CapAdd = ["IPC_LOCK"])
        .WithEntrypoint("sh", "-c")
        .WithCommand(Start)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
            ["test", "-f", "/tmp/ready"],
            strategy => strategy.WithTimeout(TimeSpan.FromMinutes(3))))
        .Build();

    public static async Task<KeyringContainer> StartNew(CancellationToken cancellation)
    {
        var keyring = new KeyringContainer(await KeyringImage.Get());
        try
        {
            await keyring._container.StartAsync(cancellation);
            return keyring;
        }
        catch
        {
            await keyring.DisposeAsync();
            throw;
        }
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public async Task Store(string service, string? user, string password, CancellationToken cancellation) =>
        (await Run(
            """password="$1"; shift; printf %s "$password" | secret-tool store --label=test -- "$@" """,
            [password, "service", service, .. user is null ? Array.Empty<string>() : ["username", user]],
            cancellation)).Should().Be(new Reply(0));

    public async Task Lock(CancellationToken cancellation) =>
        (await Run(
            """
            dbus-send --session --print-reply --dest=org.freedesktop.secrets /org/freedesktop/secrets \
                org.freedesktop.Secret.Service.Lock array:objpath:/org/freedesktop/secrets/collection/login
            for wait in 1 2 3 4 5 6 7 8 9 10; do
                dbus-send --session --print-reply --dest=org.freedesktop.secrets \
                    /org/freedesktop/secrets/collection/login org.freedesktop.DBus.Properties.Get \
                    string:org.freedesktop.Secret.Collection string:Locked | grep -q "boolean true" && exit 0
                sleep 1
            done
            exit 1
            """,
            [],
            cancellation)).ExitCode.Should().Be(0);

    public Task<Reply> SecretTool(string[] arguments, CancellationToken cancellation) =>
        Run("""secret-tool "$@" """, arguments, cancellation);

    /// <summary>Calls the tool as in a service or over ssh: the session has no language.</summary>
    public Task<Reply> SecretToolWithoutLanguage(string[] arguments, string charset, CancellationToken cancellation) =>
        Run("export LC_ALL=C CHARSET=\"$1\"\nshift\nsecret-tool \"$@\"", [charset, .. arguments], cancellation);

    /// <summary>Calls the tool for a German user as on a server: without the address of a D-Bus session.</summary>
    public Task<Reply> SecretToolWithoutSession(string[] arguments, string locale, CancellationToken cancellation) =>
        RunInGerman("""secret-tool "$@" """, arguments, locale, cancellation);

    /// <summary>The same with the address of a D-Bus session that has ended.</summary>
    public Task<Reply> SecretToolAfterSession(string[] arguments, string locale, CancellationToken cancellation) =>
        RunInGerman("""DBUS_SESSION_BUS_ADDRESS=unix:path=/tmp/none secret-tool "$@" """, arguments, locale, cancellation);

    /// <summary>The same in a D-Bus session that knows no service.</summary>
    public Task<Reply> SecretToolWithoutService(string[] arguments, string locale, CancellationToken cancellation) => RunInGerman(
        """
        cat > /tmp/empty.conf <<END
        <busconfig><type>session</type><listen>unix:tmpdir=/tmp</listen>
        <policy context="default"><allow send_destination="*" eavesdrop="true"/><allow eavesdrop="true"/><allow own="*"/></policy></busconfig>
        END
        dbus-run-session --config-file=/tmp/empty.conf -- secret-tool "$@"
        """,
        arguments,
        locale,
        cancellation);

    private Task<Reply> RunInGerman(string script, string[] arguments, string locale, CancellationToken cancellation) =>
        RunAlone($"export LANG=de_DE.UTF-8 LC_ALL=\"$1\"\nshift\n{script}", [locale, .. arguments], cancellation);

    private Task<Reply> Run(string script, string[] arguments, CancellationToken cancellation) =>
        RunAlone($"export DBUS_SESSION_BUS_ADDRESS=\"$(cat /tmp/bus)\"\n{script}", arguments, cancellation);

    private async Task<Reply> RunAlone(string script, string[] arguments, CancellationToken cancellation)
    {
        var result = await _container.ExecAsync(["sh", "-c", script.Replace("\r\n", "\n"), "sh", .. arguments], cancellation);
        return new((int)result.ExitCode!.Value, result.Stdout, result.Stderr);
    }
}
