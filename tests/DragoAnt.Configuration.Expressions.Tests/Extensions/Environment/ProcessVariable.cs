using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DragoAnt.Configuration.Expressions.Tests;

/// <summary>A variable of this process only, removed at the end.</summary>
internal sealed class ProcessVariable : IDisposable
{
    private readonly string _name;

    public ProcessVariable(string name, string value)
    {
        _name = name;
        if (value.Length > 0 || Environment.Version.Major >= 9)
            Environment.SetEnvironmentVariable(name, value);
        else
            SetEmpty(name);
    }

    public void Dispose() => Environment.SetEnvironmentVariable(_name, null);

    // Before .NET 9 an empty text removes the variable.
    private static void SetEmpty(string name)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "This .NET cannot set an empty variable here.");
        if (!SetEnvironmentVariableW(name, ""))
            throw new Win32Exception();
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool SetEnvironmentVariableW(string name, string value);
}
