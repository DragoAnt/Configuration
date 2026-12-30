using System.Text;

namespace DragoAnt.Configuration.Expressions;

internal static class LocalFile
{
    private const int SizeLimit = 1024 * 1024;

    // With the identifier a StreamReader keeps this encoding after a byte order mark; without it, it takes one that hides errors.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

    public static string? Read(ExpressionContext context, string path)
    {
        var file = FullPath(context, path);
        if (Directory.Exists(file))
            throw context.Fail("the path is a folder.", "write the path of a file.");

        try
        {
            var bytes = ReadBytes(file);
            if (bytes.Length > SizeLimit)
                throw context.Fail("the file is larger than 1 MB.", "use a file that has only the value.");
            return WithoutLastLineBreak(Decode(bytes));
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw context.Fail(
                "the file cannot be read.",
                "give this user the right to read it (icacls on Windows, chmod on Linux and macOS), or close the program that locks it.");
        }
        catch (DecoderFallbackException)
        {
            throw context.Fail("the file is not UTF-8 text.", "save it as UTF-8, or as UTF-16 with a byte order mark.");
        }
    }

    // GetFullPath with one argument would use the current folder.
    private static string FullPath(ExpressionContext context, string path)
    {
        if (Path.IsPathFullyQualified(path))
            return path;

        var root = context.RequireContentRoot();
        return Path.IsPathFullyQualified(root)
            ? Path.GetFullPath(path, root)
            : throw context.Fail("the content root is not an absolute path.", "set o.ContentRoot to an absolute path.");
    }

    private static byte[] ReadBytes(string file)
    {
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var bytes = new byte[SizeLimit + 1];
        return bytes[..stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false)];
    }

    private static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), StrictUtf8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string WithoutLastLineBreak(string text) =>
        text.EndsWith("\r\n", StringComparison.Ordinal) ? text[..^2]
        : text.EndsWith('\n') ? text[..^1]
        : text;
}
