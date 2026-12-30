using System.Diagnostics;
using System.Globalization;

switch (args)
{
    case ["print", .. var lines]:
        Console.WriteLine(string.Join('\n', lines));
        return 0;

    case ["exit", var code]:
        Console.WriteLine("output");
        return int.Parse(code, CultureInfo.InvariantCulture);

    case ["large", var length]:
        var text = new string('x', int.Parse(length, CultureInfo.InvariantCulture));
        Console.Error.WriteLine(text);
        Console.WriteLine(text);
        return 0;

    case ["folder"]:
        Console.WriteLine(Environment.CurrentDirectory);
        return 0;

    case ["sleep", var processIdFile]:
        File.WriteAllText(processIdFile, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        Thread.Sleep(TimeSpan.FromMinutes(1));
        return 0;

    case ["child", var processIdFile]:
        using (var child = Process.Start(Environment.ProcessPath!, ["sleep", processIdFile]))
            child.WaitForExit();
        return 0;

    case ["leave", var processIdFile]:
        Console.WriteLine("output");
        Process.Start(Environment.ProcessPath!, ["sleep", processIdFile]).Dispose();
        return 0;

    default:
        return 64;
}
