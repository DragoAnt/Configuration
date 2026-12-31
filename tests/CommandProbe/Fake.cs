using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

/// <summary>Lets a test answer for the command, over the pipe that a file next to the command names.</summary>
internal static class Fake
{
    private const int ConnectLimit = 30_000;

    private static string PipeFile => Path.Combine(AppContext.BaseDirectory, "pipe.txt");

    public static bool IsUsed => File.Exists(PipeFile);

    public static int Run(string[] arguments)
    {
        using var pipe = new NamedPipeClientStream(".", File.ReadAllText(PipeFile), PipeDirection.InOut);
        pipe.Connect(ConnectLimit);
        using var reader = new StreamReader(pipe, leaveOpen: true);
        using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
        string[] call =
        [
            Environment.GetEnvironmentVariable("LC_ALL") ?? "", Environment.GetEnvironmentVariable("CHARSET") ?? "", .. arguments,
        ];
        writer.WriteLine(JsonSerializer.Serialize(call));
        if (reader.ReadLine() is not { } line)
            return 65;

        var reply = JsonSerializer.Deserialize<string[]>(line)!;
        using (var output = Console.OpenStandardOutput())
            output.Write(Encoding.UTF8.GetBytes(reply[1]));
        using (var error = Console.OpenStandardError())
            error.Write(Encoding.UTF8.GetBytes(reply[2]));
        return int.Parse(reply[0], CultureInfo.InvariantCulture);
    }
}
