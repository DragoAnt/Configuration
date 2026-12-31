using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Images;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>An image with the packages of the keyring, built once for all tests of a run.</summary>
internal static class KeyringImage
{
    private const int Attempts = 3;

    // A download can fail for a moment, and the packages come from the internet.
    private const string Dockerfile =
        """
        FROM alpine:3.22.1
        RUN for wait in 2 5 10 20 0; do \
              apk add --no-cache dbus gnome-keyring libsecret glib-lang && exit 0; \
              sleep $wait; \
            done; \
            exit 1
        """;

    private static readonly Lazy<Task<IImage>> Image = new(Build);

    public static Task<IImage> Get() => Image.Value;

    private static async Task<IImage> Build()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await BuildOnce();
            }
            catch (Exception) when (attempt < Attempts)
            {
                await Task.Delay(TimeSpan.FromSeconds(5 * attempt));
            }
        }
    }

    private static async Task<IImage> BuildOnce()
    {
        using var folder = new TempFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "Dockerfile"), Dockerfile.Replace("\r\n", "\n"));
        var image = new ImageFromDockerfileBuilder().WithDockerfileDirectory(folder.Path).Build();
        await image.CreateAsync();
        return image;
    }
}
