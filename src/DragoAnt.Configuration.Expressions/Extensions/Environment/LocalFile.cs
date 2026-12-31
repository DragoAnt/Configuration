using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal static class LocalFile
{
    private const int SizeLimit = 1024 * 1024;

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    private static readonly Encoding[] WithMark =
    [
        Utf8,
        new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true),
        new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true),
    ];

    // Windows: the server or the share is not there (51, 53, 67, 1203), the connection fails (59, 64, 121, 1231, 1232), the name is wrong (123, 161).
    private static readonly int[] PathErrors = [51, 53, 59, 64, 67, 121, 123, 161, 1203, 1231, 1232];

    public static string? Read(ExpressionContext context, string path)
    {
        var file = FullPath(context, path);

        // An own thread: a pipe can block for ever when it is opened, and no token ends that.
#pragma warning disable VSTHRD002 // A configuration value is read without await.
        return Task.Factory
            .StartNew(() => ReadText(context, file), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
            .WaitAsync(context.CancellationToken)
            .GetAwaiter()
            .GetResult();
#pragma warning restore VSTHRD002
    }

    private static string? ReadText(ExpressionContext context, string file)
    {
        if (Directory.Exists(file))
            throw context.Fail("the path is a folder.", "write the path of a file.");

        try
        {
            var bytes = ReadBytes(file);
            if (bytes.Length > SizeLimit)
                throw context.Fail("the file is larger than 1 MB.", "use a file that has only the value.");

            return Decode(bytes) is { } text
                ? WithoutLastLineBreak(text)
                : throw context.Fail(
                    "the file is not text in UTF-8, or in UTF-16 with a byte order mark.",
                    "save it as UTF-8.");
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException
            || (error is IOException && IsBelowFile(file)))
        {
            return null;
        }
        catch (Exception error) when (IsWrongPath(error))
        {
            throw context.Fail(
                "the file cannot be read, because its path is wrong or cannot be reached.",
                "correct the path; for a network path, check the names of the server and the share, and the network.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw context.Fail(
                "the file cannot be read.",
                "give this user the right to read it (icacls on Windows, chmod on Linux and macOS), or close the program that locks it.");
        }
    }

    // GetFullPath with one argument would use the current folder.
    private static string FullPath(ExpressionContext context, string path) =>
        Path.IsPathFullyQualified(path) ? path : Path.GetFullPath(path, context.RequireExistingContentRoot());

    private static byte[] ReadBytes(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[SizeLimit + 1];
        return bytes.AsSpan(0, stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false)).ToArray();
    }

    // .NET Framework has the first two for names like "a|b" and for the path of a pipe.
    private static bool IsWrongPath(Exception error) =>
        error is ArgumentException or NotSupportedException or PathTooLongException
        || (error is IOException && OperatingSystem.IsWindows() && PathErrors.Contains(error.HResult & 0xFFFF));

    // For a path like "db.txt/x" the systems have different errors.
    private static bool IsBelowFile(string path)
    {
        for (var parent = Path.GetDirectoryName(path); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            if (File.Exists(parent))
                return true;
        }

        return false;
    }

    private static string? Decode(byte[] bytes)
    {
        var marked = WithMark.FirstOrDefault(encoding => bytes.AsSpan().StartsWith(encoding.Preamble));
        try
        {
            var text = (marked ?? Utf8).GetString(bytes.AsSpan(marked?.Preamble.Length ?? 0));

            // UTF-32, and UTF-16 without a mark, can be valid here, but with zeros between the characters.
            return text.Contains('\0') ? null : text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static string WithoutLastLineBreak(string text) =>
        text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2]
        : text.EndsWith('\n') ? text[..^1]
        : text;
}
