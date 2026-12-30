using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Unicode;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds an entry where the Python tool keyring stores it.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsKeyring
{
    private const int Generic = 1;
    private const int NotFound = 1168;
    private const int NoSuchLogonSession = 1312;

    public static string? Read(ExpressionContext context, string service, string? user)
    {
        var entry = Find(context, service);
        if (user is not null && entry?.User != user)
            entry = Find(context, $"{user}@{service}");
        return entry is null ? null : Decode(context, entry.Blob);
    }

    public static string ReadUser(ExpressionContext context, string service)
    {
        const string fix = $"run cmdkey /generic:NAME /user:LOGIN /pass in a terminal; {KeyringExtension.StoreHint}";
        var entry = Find(context, service) ?? throw KeyringExtension.NoEntry(fix);
        return entry.User is { Length: > 0 } user ? user : throw Errors.NoLogin(fix);
    }

    internal static Exception Failed(ExpressionContext context, int error) => error == NoSuchLogonSession
        ? context.Unavailable(
            "this logon session has no Windows credentials.",
            $"run the application in the session of a user and not over a network logon, or use another function here, see {KeyringExtension.Page}.")
        : context.Fail(
            $"Windows did not give the entry (error {error}).",
            "look for the entry under Windows Credentials, Generic Credentials: run control /name Microsoft.CredentialManager "
            + "as the user who runs the application.");

    private static Entry? Find(ExpressionContext context, string target)
    {
        if (!CredRead(target, Generic, 0, out var memory))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw Failed(context, error);
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(memory);
            var blob = new byte[credential.BlobSize];
            if (blob.Length > 0)
                Marshal.Copy(credential.Blob, blob, 0, blob.Length);
            return new(Marshal.PtrToStringUni(credential.UserName), blob);
        }
        finally
        {
            CredFree(memory);
        }
    }

    // Windows does not say how the text was written. A final zero ends a text in C only when the length is odd: with an even length it is UTF-16.
    private static string Decode(ExpressionContext context, byte[] blob)
    {
        if ((DecodeUtf8(blob) ?? (blob.Length % 2 == 1 && blob[^1] == 0 ? DecodeUtf8([.. blob.Take(blob.Length - 1)]) : null)) is { } text)
            return text;

        if (blob.Length % 2 != 0)
        {
            throw context.Fail(
                "the entry has no text that can be read.",
                "store the password again as text, for example in the Windows Credential Manager.");
        }

        var utf16 = Encoding.Unicode.GetString(blob);
        return utf16.EndsWith('\0') ? utf16[..^1] : utf16;
    }

    // The zero bytes of UTF-16 are control characters in UTF-8.
    private static string? DecodeUtf8(byte[] bytes)
    {
        if (!Utf8.IsValid(bytes))
            return null;

        var text = Encoding.UTF8.GetString(bytes);
        return text.Any(sign => char.IsControl(sign) && sign is not ('\t' or '\n' or '\r')) ? null : text;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(string target, int type, int flags, out nint credential);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void CredFree(nint credential);

    private sealed record Entry(string? User, byte[] Blob);

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public nint TargetName;
        public nint Comment;
        public int LastWrittenLow;
        public int LastWrittenHigh;
        public int BlobSize;
        public nint Blob;
        public int Persist;
        public int AttributeCount;
        public nint Attributes;
        public nint TargetAlias;
        public nint UserName;
    }
}
