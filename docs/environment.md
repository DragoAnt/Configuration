# Environment variables, files, user and machine

`EnvironmentExtension` reads values from the system. It needs nothing to install:

```csharp
using DragoAnt.Configuration.Expressions;

// Only for this example: a file in a folder of its own. In your application, leave o.ContentRoot out.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
File.WriteAllText(Path.Combine(project, "db.txt"), "ab;cd\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Main", "Server=db;Password=~{file(db.txt) | conn}"),
    new("Name", "~{env(CONTOSO_DB_NAME) ?? dev}"),
]);
builder.Configuration.AddExpressions(o =>
{
    o.ContentRoot = project;
    o.AddExtension<EnvironmentExtension>();
}); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Main"]);
// Server=db;Password="ab;cd"
Console.WriteLine(builder.Configuration["Name"]);
// dev
```

A value of `env`, `file`, `user` or `machine` is not in the log. Use a [format](formats.md) when it can have special characters.

## env

`~{env(DB_PWD)}` reads an environment variable of the process.

- A variable that is not set has no value, so `??` works.
- A variable that is set to an empty text gives an empty text. `??` does not count then.
- On Linux and macOS, upper and lower case matter in the name.

Other programs of the same user can often read the variables of a process. A password in a [store](README.md#where-a-value-can-come-from) is better protected.

## file

`~{file(keys/db.txt)}` reads a text file.

- A relative path starts at the [content root](environments.md#content-root). An absolute path works without one.
- One line break at the end is removed, and nothing more. Spaces stay.
- The file can be UTF-8, or UTF-16 with a byte order mark. The mark is removed.
- The largest file is 1 MB.
- A path with a comma, a bracket or a quote needs single quotes: `~{file('keys/a, b.txt')}`. In JSON write `/`, or `\\` for each `\`.
- The file is read once. A later change of the file changes nothing until you restart.

| Case | Result |
| --- | --- |
| the file or its folder does not exist | no value, so `??` works |
| the path is relative, and the [content root](environments.md#content-root) does not exist | an error |
| the path is a folder | an error |
| the file is locked, or this user may not read it | an error |
| the path has a character that Windows does not allow, or its server or share cannot be reached | an error about the path |
| the file is not text, or is too large | an error |

An error is not hidden by `??`, unless you set [`FallbackOnFailure`](functions.md#fallbacks).

Keep a file with a password out of git.

## user

`~{user}` is the name of the user who runs the application. A name can have a space, so write `User ID=~{user | conn}` in a connection string.

A user id without a name, as in a container that runs with any id, has no value: `~{user ?? app}`.

## machine

`~{machine}` is the name of the machine in lower case. With it each developer can have an own queue or topic: `"Queue": "orders-~{machine}"`.
