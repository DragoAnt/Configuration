using System.Runtime.InteropServices;

namespace DragoAnt.Configuration.Expressions;

internal static class MarshalCompatibility
{
    extension(Marshal)
    {
        // Right only as the first call after the native one: anything between them can change the error.
        [MethodImpl(AggressiveInlining)]
        public static int GetLastPInvokeError() => Marshal.GetLastWin32Error();
    }
}
