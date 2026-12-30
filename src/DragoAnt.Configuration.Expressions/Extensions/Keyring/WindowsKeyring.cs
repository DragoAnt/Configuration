using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace DragoAnt.Configuration.Expressions;

/// <summary>Finds an entry where the Python tool keyring stores it.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsKeyring
{
    private const int Generic = 1;
    private const int NotFound = 1168;

    public static string? Read(ExpressionContext context, string service, string user)
    {
        var entry = Find(context, service);
        if (entry?.User != user)
            entry = Find(context, $"{user}@{service}");
        return entry?.Password;
    }

    private static Entry? Find(ExpressionContext context, string target)
    {
        if (!CredRead(target, Generic, 0, out var memory))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == NotFound ? null : throw context.Fail(
                $"Windows did not give the entry (error {error}).",
                "look for the entry under Windows Credentials, Generic Credentials: run control /name Microsoft.CredentialManager "
                + "as the user who runs the application.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<Credential>(memory);
            var blob = new byte[credential.BlobSize];
            if (blob.Length > 0)
                Marshal.Copy(credential.Blob, blob, 0, blob.Length);
            var encoding = blob.Length % 2 == 0 ? Encoding.Unicode : Encoding.UTF8;
            return new(Marshal.PtrToStringUni(credential.UserName), encoding.GetString(blob));
        }
        finally
        {
            CredFree(memory);
        }
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CredRead(string target, int type, int flags, out nint credential);

    [DllImport("advapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void CredFree(nint credential);

    private sealed record Entry(string? User, string Password);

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
