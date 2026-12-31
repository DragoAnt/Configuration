#:property PublishAot=false

// Says which values of a user secrets file can be a secret, and never shows a value.
// Exit code 0: none. 2: the file cannot be read. 3: at least one. A build that fails ends with 1, so 1 is not used here.
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// The console of Windows has another encoding, which cannot write every path.
Console.OutputEncoding = Encoding.UTF8;
try
{
    if (args is not [var target])
        throw new CheckException("Usage: dotnet run --file check-secrets.cs -- <secrets.json, a folder with a project, or a UserSecretsId>");

    var file = SecretsFile.Find(target);
    var entries = SecretsFile.Read(file);
    Console.WriteLine($"File: {file}");
    foreach (var (name, kind) in entries)
        Console.WriteLine($"{Regex.Replace(name, @"\p{Cc}", "?")}: {kind}");

    var isSafe = entries.All(entry => entry.Kind != Kinds.Secret);
    Console.WriteLine(isSafe ? "No value looks like a secret." : "Do not open the file before each 'secret?' is an expression.");
    return isSafe ? 0 : 3;
}
catch (Exception error)
{
    // The message of any other exception can have a part of the file.
    Console.Error.WriteLine(error is CheckException ? error.Message : $"The file cannot be checked: {error.GetType().Name}.");
    return 2;
}

internal sealed class CheckException(string message) : Exception(message);
internal sealed record Entry(string Name, string Kind);

internal static class Kinds
{
    public const string Expression = "expression";
    public const string Plain = "plain";
    public const string Secret = "secret?";
}

internal static class SecretsFile
{
    public static string Find(string target)
    {
        if (File.Exists(target))
            return Path.GetFullPath(target);

        var id = Directory.Exists(target) ? ReadId(Path.GetFullPath(target)) : target;
        if (id.IndexOfAny([.. Path.GetInvalidFileNameChars(), '/', '\\']) >= 0 || id.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new CheckException($"This file or folder does not exist: {target}");

        var file = PathOf(id);
        return File.Exists(file) ? file : throw new CheckException($"The file does not exist yet, so it has no secret: {file}");
    }

    // The same rule as in Microsoft.Extensions.Configuration.UserSecrets.
    private static string PathOf(string id)
    {
        if (Environment.GetEnvironmentVariable("APPDATA") is { Length: > 0 } windows)
            return Path.Combine(windows, "Microsoft", "UserSecrets", id, "secrets.json");

        string?[] folders =
        [
            Environment.GetEnvironmentVariable("HOME"), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("DOTNET_USER_SECRETS_FALLBACK_DIR"),
        ];
        var home = folders.FirstOrDefault(folder => !string.IsNullOrEmpty(folder))
            ?? throw new CheckException("The folder of the user is not known: set HOME.");
        return Path.Combine(home, ".microsoft", "usersecrets", id, "secrets.json");
    }

    // MSBuild also finds an id in Directory.Build.props or behind a variable.
    private static string ReadId(string folder)
    {
        var projects = Directory.EnumerateFiles(folder).Where(file => Path.GetExtension(file) is ".csproj" or ".fsproj" or ".vbproj");
        if (projects.ToList() is not [var project])
            throw new CheckException($"The folder must have exactly one project; give its UserSecretsId: {folder}");

        var host = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path ? path : "dotnet";
        var start = new ProcessStartInfo(host, ["msbuild", project, "-nologo", "-getProperty:UserSecretsId"])
            { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true };

        // They belong to the SDK that runs this file, and the project can have another one.
        foreach (var name in start.Environment.Keys.Where(name => name.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
            start.Environment.Remove(name);

        using var process = Process.Start(start)!;
        _ = process.StandardError.ReadToEndAsync();
        var id = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 && id.Length > 0
            ? id
            : throw new CheckException($"The project has no UserSecretsId, or MSBuild cannot read it: {project}");
    }

    public static List<Entry> Read(string file)
    {
        var text = File.ReadAllText(file);
        try
        {
            using var document = JsonDocument.Parse(text, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new CheckException("The file is not a JSON object.");

            List<Entry> entries = [];
            Visit("", "", document.RootElement, entries);
            AddComments(text, entries);
            return entries;
        }
        catch (JsonException error)
        {
            throw new CheckException($"The file is not valid JSON, see line {error.LineNumber + 1}.");
        }
    }

    /// <param name="shown">The path without the names that can be a secret themselves.</param>
    private static void Visit(string path, string shown, JsonElement element, List<Entry> entries)
    {
        List<(string Name, string Shown, JsonElement Value)> children = element.ValueKind switch
        {
            JsonValueKind.Object => [.. element.EnumerateObject().Select(each => (each.Name, Names.Hide(path, each.Name), each.Value))],
            JsonValueKind.Array => [.. element.EnumerateArray().Select((each, index) => ($"{index}", $"{index}", each))],
            _ => [],
        };
        var separator = path.Length == 0 ? "" : ":";
        foreach (var (name, shownName, value) in children)
            Visit($"{path}{separator}{name}", $"{shown}{separator}{shownName}", value, entries);
        if (children.Count > 0 || path.Length == 0)
            return;

        entries.Add(new(shown, element.ValueKind switch
        {
            _ when Names.LookSecret(path) => Kinds.Secret,
            JsonValueKind.String => Value.KindOf(path, element.GetString()!),
            JsonValueKind.Number when Names.SaySecret(path) => Kinds.Secret,
            _ => Kinds.Plain,
        }));
    }

    // Who opens the file reads the comments too, for example an old value.
    private static void AddComments(string text, List<Entry> entries)
    {
        var json = Encoding.UTF8.GetBytes(text);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Allow, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.Comment || Value.IsHarmlessComment(reader.GetComment()))
                continue;
            var line = json.AsSpan(0, (int)reader.TokenStartIndex).Count((byte)'\n') + 1;
            entries.Add(new($"comment in line {line}", Kinds.Secret));
        }
    }
}

internal static class Names
{
    // The names below "ConnectionStrings" are chosen by the code, so they are shown.
    private static readonly string[] SecretParent = ["pass", "pwd", "secret", "token", "key", "cred", "signature", "authorization"];
    private static readonly string[] Secret = [.. SecretParent, "connectionstring", "connstr"];
    private static readonly string[] Harmless = ["keycloak", "keyvault", "keyring", "keyboard", "keyspace", "publickey"];

    public static bool SaySecret(string path) => Say(path, Secret);

    public static bool LookSecret(string path) => path.Contains("://") || !path.Split(':').All(part => Value.IsName(part.TrimStart('$')));

    /// <summary>Puts "&lt;name&gt;" in place of each part that looks like a secret or is below a name that says so.</summary>
    public static string Hide(string parent, string name) => name.Contains("://") ? "<name>" : string.Join(':', name.Split(':').Select(part =>
    {
        var isHidden = LookSecret(part) || Say(parent, SecretParent);
        parent = $"{parent}:{part}";
        return isHidden ? "<name>" : part;
    }));

    private static bool Say(string path, string[] words) => path.Split(':').Any(name =>
    {
        var letters = string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        foreach (var each in Harmless)
            letters = letters.Replace(each, " ");
        return letters == "sig" || words.Any(letters.Contains) || HasShortWord(name) || HasOtherLetters(name);
    });

    // "Spin" and "HttpWebhook" have the same letters, so these two count only as a word, and "pw" also at the end of one, as in "dbpw".
    private static bool HasShortWord(string name) => Regex.Matches(name, "[A-Z]+(?![a-z])|[A-Z]?[a-z]+")
        .Select(word => word.Value.ToLowerInvariant())
        .Any(word => word == "pin" || word.EndsWith("pw", StringComparison.Ordinal));

    // The words above are English, so a name in another language can say "password" too.
    private static bool HasOtherLetters(string name) => name.Any(each => !char.IsAscii(each) && each != Value.Mark);
}

/// <summary>Decides on the safe side: a text is harmless only when it is known to be.</summary>
internal static class Value
{
    /// <summary>Stands for the result of an expression; no usual text has it.</summary>
    public const char Mark = '\uE000';

    // In Turkish, "i" and "I" are not the same letter.
    private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly string[] Stores = ["1pass", "keyring", "vault", "aws-secret", "aws-param", "azure-secret"];

    public static string KindOf(string key, string text)
    {
        var isSecret = Names.SaySecret(key);
        if (isSecret ? string.IsNullOrWhiteSpace(text) : IsConstant(text))
            return Kinds.Plain;
        if (text.Contains(Mark) || TemplateReader.Read(text) is not { } parts)
            return Kinds.Secret;

        var calls = CallsIn(parts);
        if (calls.Count == 0)
            return !isSecret && IsHarmless(text, isSecret) ? Kinds.Plain : Kinds.Secret;

        return calls.All(IsSafe)
            && IsHarmless(Render(parts, withFallbacks: false), isSecret)
            && IsHarmless(Render(parts, withFallbacks: true), isSecret) ? Kinds.Expression : Kinds.Secret;
    }

    /// <summary>A sentence may have a word like "password"; a value stands behind this word, or behind ":" or "is".</summary>
    public static bool IsHarmlessComment(string comment)
    {
        if (TemplateReader.Read(comment) is not { } parts || !CallsIn(parts).All(IsSafe))
            return false;

        var text = Regex.Replace(Render(parts, withFallbacks: true), "[\"']|(?<=connection) (?=string)", "", IgnoreCase).Trim();
        return IsHarmless(text, isSecret: false)
            && !Regex.Matches(text, @"\b(?<name>\w+)(?=(?<is>\s*[:=]|\s+(is|was)\b)?\s*(?<value>\S*)\s*(?<end>$)?)").Any(each =>
                Names.SaySecret(each.Groups["name"].Value)
                && WithoutMarks(each.Groups["value"].Value).Trim('.', ',', ';') is { Length: > 0 } value
                && (each.Groups["is"].Success || value.Any(char.IsDigit) || (each.Index == 0 && each.Groups["end"].Success)));
    }

    private static List<Call> CallsIn(List<Part> parts) => [.. parts.Select(part => part.Call).OfType<Call>()];

    private static string Render(List<Part> parts, bool withFallbacks) => string.Concat(parts.Select(part =>
        part.Call is not { } call ? part.Text
        : withFallbacks && call.Fallback is { } fallback ? Render(fallback, withFallbacks)
        : $"{Mark}"));

    private static bool IsSafe(Call call)
    {
        var arguments = call.Arguments.ConvertAll(argument => Render(argument, withFallbacks: false));
        if (!arguments.All(IsReference) || !call.Arguments.Append(call.Fallback ?? []).SelectMany(CallsIn).All(IsSafe))
            return false;

        var readsSecret = Stores.Contains(call.Name) || arguments.Exists(Names.SaySecret);
        return !readsSecret || call.Fallback is not { } fallback || IsConstant(WithoutMarks(Render(fallback, withFallbacks: true)));
    }

    // 1Password and AWS have random letters in a reference.
    private static bool IsReference(string argument) =>
        argument.StartsWith("op://", StringComparison.Ordinal)
        || argument.StartsWith("arn:", StringComparison.Ordinal)
        || (argument.Contains("://") || argument.Contains('=') ? IsHarmless(argument, isSecret: false) : !IsRandom(argument));

    private static bool IsConstant(string text) => string.IsNullOrWhiteSpace(text) || bool.TryParse(text, out _);

    private static string WithoutMarks(string text) => text.Replace($"{Mark}", "").Trim();

    /// <param name="isSecret">The whole text can be the secret, so a plain part must have a known place in it.</param>
    private static bool IsHarmless(string text, bool isSecret)
    {
        // A separator in a password would cut the login of an address in two.
        if (Regex.IsMatch(text, @"://[^/\\#@]*[;,&?][^/\\#@]*@"))
            return false;

        char[] separators = text.Contains("://") ? [';', ',', '&', '?'] : [';', ','];
        var pieces = text.Split(separators).SelectMany(SplitAtSpaces).Select(piece => piece.Trim()).Where(piece => piece.Length > 0).ToList();
        if (isSecret && !pieces.Exists(piece => piece.Contains('=') || piece.Contains("://")))
            return WithoutMarks(text).Length == 0;

        List<string> rest = [];
        foreach (var piece in pieces)
        {
            var equals = piece.IndexOf('=');
            var address = piece.IndexOf("://", StringComparison.Ordinal);
            if (equals <= 0 || (address >= 0 && address < equals))
            {
                if (address < 0)
                    rest.Add(piece);
                else if (!IsHarmlessAddress(piece))
                    return false;
                continue;
            }

            var name = piece[..equals].Trim();
            var value = piece[(equals + 1)..].Trim().Trim('"', '\'', '{', '}');
            var isSecretPair = Names.SaySecret(name);
            isSecret |= isSecretPair;
            if (!IsName(name) || (isSecretPair ? WithoutMarks(value).Length > 0 : !IsAddressOrName(value)))
                return false;
        }

        // In a text with a password, a piece without a name can be the rest of the password.
        return rest.TrueForAll(piece => IsName(piece) && (!isSecret || Regex.IsMatch(piece, @"^(localhost|\d{1,5}|\uE000+|[\w.\-\uE000]+:[\d\uE000]+)$")));
    }

    // PostgreSQL also allows: host=localhost password=abc
    private static IEnumerable<string> SplitAtSpaces(string piece) =>
        piece.Count(each => each == '=') > 1 ? Regex.Split(piece, @"\s+(?=\w+\s*=)") : [piece];

    private static bool IsAddressOrName(string text) => text.Contains("://") ? IsHarmlessAddress(text) : IsName(text);

    private static bool IsHarmlessAddress(string text)
    {
        if (Regex.Match(text, @"^[A-Za-z][\w+.\-]*://(?<host>[^/\\#]*)(?<path>.*)$", RegexOptions.Singleline) is not { Success: true } match)
            return false;

        var host = match.Groups["host"].Value;
        var at = host.LastIndexOf('@');
        if (at >= 0)
        {
            var login = host[..at];
            var colon = login.IndexOf(':');
            if (WithoutMarks(login[(colon + 1)..]).Length > 0 || (colon > 0 && !IsName(login[..colon])))
                return false;
            host = host[(at + 1)..];
        }

        return Regex.IsMatch(host, @"^(\[[0-9a-fA-F:]+\]|[\w.\-*+\uE000]*)(:[\d\uE000]+)?$")
            && !IsRandom(host)
            && IsName(match.Groups["path"].Value);
    }

    public static bool IsName(string text)
    {
        if (IsRandom(text))
            return false;
        if (Regex.IsMatch(text, @"^[\w.+\-]+@[\w\-]+(\.[\w\-]+)+$"))
            return true;

        // app:abc and app:1abc are logins, but localhost:5000 and C:\work are not.
        return text.All(each => char.IsLetterOrDigit(each) || char.IsWhiteSpace(each) || each == Mark || "_-.:/\\*(),".Contains(each))
            && !Regex.IsMatch(text, @"^[^\s:/\\]+:(?![/\\]|[\d\uE000]+$)[^\s:]+$");
    }

    private static bool IsRandom(string text) =>
        Regex.Matches(text, "[A-Za-z0-9+/_-]{16,}").Any(run =>
        {
            var words = Regex.Matches(run.Value, "[A-Za-z0-9]+").Select(word => word.Value).ToList();
            var changes = words.Sum(CountChanges);
            return changes >= 4 && changes * 5 > words.Sum(word => word.Length);
        })
        || Regex.Matches(text, "[A-Za-z0-9]{8,}").Any(match => IsRandomWord(match.Value));

    private static bool IsRandomWord(string word) =>
        Regex.Matches(word.TrimEnd("0123456789".ToCharArray()), "(?<=[0-9])(?=[A-Za-z])|(?<=[A-Za-z])(?=[0-9])").Count >= 3
        || Regex.IsMatch(word, "^([0-9]{16,}|[a-z]{24,}|[A-Z]{24,})$")
        || (word.Length >= 16 && Regex.IsMatch(word, "[bcdfghjklmnpqrstvwxz]{5,}", IgnoreCase));

    // A number at the end of a word is usual; other changes between letters, digits and capitals are not.
    private static int CountChanges(string word) =>
        Regex.Matches(word.TrimEnd("0123456789".ToCharArray()), "(?<=[0-9])(?=[A-Za-z])|(?<=[A-Za-z])(?=[0-9])|(?<=[a-z])(?=[A-Z])").Count;
}

/// <summary>Text, or a call of a function when it is not null.</summary>
internal sealed record Part(string Text, Call? Call);
internal sealed record Call(string Name, List<List<Part>> Arguments, List<Part>? Fallback);

/// <summary>Reads the expressions of a value with the rules of the library, but keeps no position for an error.</summary>
internal sealed class TemplateReader(string text)
{
    private const int MaxDepth = 16;

    private int _index;
    private int _depth;
    private char _prefix = '~';

    /// <summary>Returns null when an expression is wrong.</summary>
    public static List<Part>? Read(string text)
    {
        if (!text.Contains("~{", StringComparison.Ordinal))
            return [new(text, null)];

        try
        {
            var reader = new TemplateReader(text);
            reader.ReadDirective();
            return reader.ReadParts(isArgument: false);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private void ReadDirective()
    {
        var match = Regex.Match(text, @"^~\{ *prefix *\( *(?<prefix>[!#$%&*+\-./;<=>@^_~]) *\) *\}");
        if (match.Success)
            (_index, _prefix) = (match.Length, match.Groups["prefix"].Value[0]);
    }

    private List<Part> ReadParts(bool isArgument)
    {
        List<Part> parts = [];
        var literal = new StringBuilder();
        while (_index < text.Length && !(isArgument && (",(){}'|".Contains(text[_index]) || At("??"))))
        {
            if (Skip($"{_prefix}{{{{"))
                literal.Append(_prefix).Append('{');
            else if (!Skip($"{_prefix}{{"))
                literal.Append(text[_index++]);
            else
            {
                parts.Add(new(literal.ToString(), null));
                literal.Clear();
                parts.Add(new("", ReadCall()));
            }
        }

        return [.. parts, new(literal.ToString(), null)];
    }

    private Call ReadCall()
    {
        if (++_depth > MaxDepth)
            throw new FormatException();

        SkipSpaces();
        var name = ReadWord();
        if (name == "prefix")
            throw new FormatException();
        if (Skip(":"))
            name = ReadWord();
        SkipSpaces();

        List<List<Part>> arguments = [];
        if (Skip("("))
        {
            SkipSpaces();
            if (!Skip(")"))
            {
                do
                    arguments.Add(ReadArgument());
                while (Skip(","));
                Expect(")");
            }

            SkipSpaces();
        }

        var fallback = Skip("??") ? ReadArgument() : null;
        while (Skip("|"))
        {
            SkipSpaces();
            ReadWord();
            SkipSpaces();
        }

        Expect("}");
        _depth--;
        return new(name, arguments, fallback);
    }

    private List<Part> ReadArgument()
    {
        SkipSpaces();
        if (Skip("'"))
        {
            var quoted = ReadQuoted();
            SkipSpaces();
            return [new(quoted, null)];
        }

        var parts = ReadParts(isArgument: true);
        return parts.Exists(part => part.Call is not null || part.Text.Length > 0) ? parts : throw new FormatException();
    }

    private string ReadQuoted()
    {
        var quoted = new StringBuilder();
        while (true)
        {
            if (Skip("''"))
                quoted.Append('\'');
            else if (Skip("'"))
                return quoted.ToString();
            else if (Skip($"{_prefix}{{{{"))
                quoted.Append(_prefix).Append('{');
            else if (_index == text.Length || At($"{_prefix}{{"))
                throw new FormatException();
            else
                quoted.Append(text[_index++]);
        }
    }

    private string ReadWord()
    {
        var word = Regex.Match(text[_index..], "^[a-z0-9]+(-[a-z0-9]+)*(?![A-Za-z0-9_-])");
        _index += word.Length;
        return word.Success ? word.Value : throw new FormatException();
    }

    private void SkipSpaces() => _index = text.Length - text.AsSpan(_index).TrimStart(' ').Length;

    private bool At(string expected) => string.CompareOrdinal(text, _index, expected, 0, expected.Length) == 0;

    private bool Skip(string expected)
    {
        if (!At(expected))
            return false;
        _index += expected.Length;
        return true;
    }

    private void Expect(string expected) => _ = Skip(expected) ? true : throw new FormatException();
}
