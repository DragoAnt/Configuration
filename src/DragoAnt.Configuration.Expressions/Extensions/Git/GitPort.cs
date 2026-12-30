using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal static class GitPort
{
    private const int LargestPort = 65535;
    private const int Step = 10;
    private const int WorktreeNumbers = 500;

    public static string Find(GitContext context, string basePort)
    {
        if (!int.TryParse(basePort, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            throw context.Expression.Fail("the base is not a port number.", "write a whole number, like port(5000).");

        var port = (long)number + (context.Worktree is { } worktree ? Step * NumberOf(worktree) : 0);
        if (port > LargestPort)
        {
            throw context.Expression.Fail(
                "the port is above 65535.",
                $"use a smaller base; up to {LargestPort - (Step * WorktreeNumbers)} works in every worktree.");
        }

        return port.ToString(CultureInfo.InvariantCulture);
    }

    // Changing this moves the ports of every worktree.
    private static int NumberOf(string worktree)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(worktree));
        return 1 + (int)(BinaryPrimitives.ReadUInt32BigEndian(hash) % WorktreeNumbers);
    }
}
