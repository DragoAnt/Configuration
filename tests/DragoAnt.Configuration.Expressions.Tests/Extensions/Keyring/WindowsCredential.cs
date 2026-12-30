using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>An entry in the Windows Credential Manager that is removed when it is disposed.</summary>
internal sealed class WindowsCredential : IDisposable
{
    private const int Generic = 1;

    // Windows itself removes such an entry at the next logoff, also when a test run is killed.
    private const int PersistSession = 1;

    private readonly string _target;

    public WindowsCredential(string target, string user, byte[] blob)
    {
        _target = target;
        var memory = Marshal.AllocHGlobal(blob.Length + 1);
        try
        {
            Marshal.Copy(blob, 0, memory, blob.Length);
            var credential = new Credential
            {
                Type = Generic,
                TargetName = target,
                UserName = user,
                Blob = memory,
                BlobSize = blob.Length,
                Persist = PersistSession,
            };
            if (!CredWriteW(ref credential, 0))
                throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally
        {
            Marshal.FreeHGlobal(memory);
        }
    }

    public void Dispose()
    {
        if (!CredDeleteW(_target, Generic, 0))
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CredWriteW(ref Credential credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int BlobSize;
        public nint Blob;
        public int Persist;
        public int AttributeCount;
        public nint Attributes;
        public string? TargetAlias;
        public string UserName;
    }
}
