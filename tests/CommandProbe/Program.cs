using System.Diagnostics;
using System.Globalization;
using System.Text;

if (Fake.IsUsed)
    return Fake.Run(args);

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

    case ["input"]:
        using (var input = Console.OpenStandardInput())
        using (var copy = new MemoryStream())
        {
            input.CopyTo(copy);
            Console.WriteLine(copy.Length);
        }

        return 0;

    case ["folder"]:
        // On Windows the console has another encoding.
        WriteOnce(Environment.CurrentDirectory);
        return 0;

    case ["user"]:
        Console.WriteLine($"[{Environment.UserName}]");
        return 0;

    case ["sleep", var processIdFile]:
        return Sleep(processIdFile);

    case ["child", var processIdFile]:
        using (var child = Process.Start(Environment.ProcessPath!, ["sleep", processIdFile]))
            child.WaitForExit();
        return 0;

    case ["leave", var processIdFile]:
        Console.WriteLine("output");
        Process.Start(Environment.ProcessPath!, ["sleep", processIdFile]).Dispose();
        return 0;

    case ["repeat", var part, var count]:
        WriteOnce(string.Concat(Enumerable.Repeat(part, int.Parse(count, CultureInfo.InvariantCulture))));
        return 0;

    case ["late", var code, var readyFile]:
        Process.Start(Environment.ProcessPath!, ["after", $"{Environment.ProcessId}", readyFile]).Dispose();
        while (!File.Exists(readyFile))
            Thread.Sleep(10);
        return int.Parse(code, CultureInfo.InvariantCulture);

    case ["after", var parentId, var readyFile]:
        // Ready before the parent ends, so that the output comes soon after it.
        var lateBytes = new byte[17 * 1024 * 1024];
        using (var late = Console.OpenStandardOutput())
        using (var parent = Process.GetProcessById(int.Parse(parentId, CultureInfo.InvariantCulture)))
        {
            WriteProcessId(readyFile);
            parent.WaitForExit();
            late.Write(lateBytes);
        }

        return 0;

    case ["bytes", var output, var error, var count]:
        using (var stream = Console.OpenStandardError())
            stream.Write(Convert.FromHexString(error));
        using (var stream = Console.OpenStandardOutput())
        {
            stream.Write(Convert.FromHexString(output));
            stream.Write(Encoding.UTF8.GetBytes(new string('x', int.Parse(count, CultureInfo.InvariantCulture))));
        }

        return 0;

    case ["hold", var part, var count, var processIdFile]:
        WriteOnce(string.Concat(Enumerable.Repeat(part, int.Parse(count, CultureInfo.InvariantCulture))));
        Process.Start(Environment.ProcessPath!, ["sleep", processIdFile]).Dispose();
        return 0;

    case ["flood", var code, var processIdFile]:
        Process.Start(Environment.ProcessPath!, ["pour", $"{Environment.ProcessId}", processIdFile]).Dispose();
        return int.Parse(code, CultureInfo.InvariantCulture);

    case ["fill", var name, var count, var processIdFile]:
        WriteProcessId(processIdFile);
        var megabyte = CreateMegabyte();
        using (var stream = name == "error" ? Console.OpenStandardError() : Console.OpenStandardOutput())
        {
            for (var i = 0; i < int.Parse(count, CultureInfo.InvariantCulture); i++)
                stream.Write(megabyte);
        }

        SleepForLong();
        return 0;

    case ["pour", var floodId, var processIdFile]:
        // While the parent runs, too much output stops the whole tree, and this process could not write its id.
        WaitForEnd(int.Parse(floodId, CultureInfo.InvariantCulture));
        var block = CreateMegabyte();
        using (var output = Console.OpenStandardOutput())
        using (var error = Console.OpenStandardError())
        {
            for (var i = 0; i < 100; i++)
            {
                output.Write(block);
                error.Write(block);
            }
        }

        return Sleep(processIdFile);

    default:
        return 64;
}

static int Sleep(string processIdFile)
{
    WriteProcessId(processIdFile);
    SleepForLong();
    return 0;
}

// Much longer than any wait of the tests, so an end always means that somebody stopped it.
static void SleepForLong() => Thread.Sleep(TimeSpan.FromMinutes(10));

static void WaitForEnd(int id)
{
    try
    {
        using var process = Process.GetProcessById(id);
        process.WaitForExit();
    }
    catch (ArgumentException)
    {
        // It has already ended.
    }
}

static void WriteProcessId(string file) =>
    File.WriteAllText(file, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

static byte[] CreateMegabyte()
{
    var bytes = new byte[1024 * 1024];
    Array.Fill(bytes, (byte)'x');
    return bytes;
}

// Console.Write splits the text; the tests need one write.
static void WriteOnce(string text)
{
    using var output = Console.OpenStandardOutput();
    output.Write(Encoding.UTF8.GetBytes(text));
}
