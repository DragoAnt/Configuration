# Testing

A test puts a plain value over the expression. The function does not run, so the test needs no store and no password:

```csharp
using DragoAnt.Configuration.Expressions;

var runs = 0;
var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Password", "~{password}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("password", _ => $"real {++runs}")); // must be last: values added below are not replaced

// added later on purpose: the plain value of the test wins
builder.Configuration.AddInMemoryCollection([new("Password", "test")]);

Console.WriteLine(builder.Configuration["Password"]);
// test
Console.WriteLine(runs);
// 0
```

## WebApplicationFactory

`ConfigureAppConfiguration` in a test adds its source after the expressions of the application. So a plain value wins:

<!-- no-run: needs a test project with Microsoft.AspNetCore.Mvc.Testing -->
```csharp
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

await using var factory = new WebApplicationFactory<Program>()
    .WithWebHostBuilder(builder => builder
        .ConfigureAppConfiguration(configuration => configuration
            .AddInMemoryCollection([new("ConnectionStrings:Main", "Server=test")])));
using var client = factory.CreateClient();

Console.WriteLine(await client.GetStringAsync("/"));
```

- `app.Configuration.VerifyExpressions()` in the application checks all values at the start. So put a plain value over **every** key with an expression that the test machine cannot replace.
- An expression in this late source is an [error](errors.md#later-source). Use plain values only.
- A function does not run when a plain value is over its expression, so the check does not see the [variables](variables.md) that it reads. Declare each of them in the application with [`o.AddVar`](variables.md#declare-a-variable), or the start fails with [`unused-variable`](errors.md#unused-variable).
- Another way is a test environment: `builder.UseEnvironment("Test")`. The environment is then not local, and an expression that no test value covers is an error, with `VerifyExpressions()` at the start. This finds a forgotten key on every machine.

## An application with MustBeLast

A test adds its values last on purpose. With [`o.MustBeLast = true`](builder.md#must-be-last) in the application this is an [error](errors.md#must-be-last). There are two ways out:

- Leave the option off where the tests run, for example `o.MustBeLast = !builder.Environment.IsEnvironment("Test")`.
- Call `AddExpressions(_ => { })` after the values of the test. Then the expressions are last again, and the mode, the settings and the functions of the first call stay:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Password", "~{password}")]);
builder.Configuration.AddExpressions(o =>
{
    o.MustBeLast = true;
    o.AddFunc("password", _ => "real");
});

// added later on purpose: the plain value of the test wins
builder.Configuration.AddInMemoryCollection([new("Password", "test")]);
builder.Configuration.AddExpressions(_ => { }); // must be last

builder.Configuration.VerifyExpressions();
Console.WriteLine(builder.Configuration["Password"]);
// test
```

## A failed start can show the wrong exception

With `VerifyExpressions()` after `Build()`, `CreateClient` throws the `ExpressionException` with all keys.

An application with [`AddConfigurationExpressions`](host.md) has its check later, when the host starts. There `CreateClient` sometimes throws an `ObjectDisposedException` instead: the application ends and disposes its host before the factory asks it for a service. It is a race, so it does not happen every time.

To find the real error:

1. Look in the log of the test. On .NET 10 and .NET 11 the host logs the failed start with the `ExpressionException`.
2. Run the test again.
3. Or start the application itself, with `dotnet run`, and read the message in the console.

## Keep local settings out of the tests

A test project gets a copy of the settings files of the application, and an application that runs in a test is often in the environment `Development` too. Then the test needs the logins of your machine, and a build server has none. When a file is only for the start on your machine, do not copy it. Write this into the project file of the application:

```xml
<ItemGroup>
  <Content Update="appsettings.Development.json" CopyToOutputDirectory="Never" CopyToPublishDirectory="Never" />
</ItemGroup>
```

`dotnet run` reads the file from the folder of the project, so it still works there.

## Test your own functions

Test a function through a small configuration. The key, the expression and the error are then the same as in the application. Such a test starts no application, so this example and the next two use a `ConfigurationBuilder` and [give the mode themselves](builder.md#choose-the-mode-yourself):

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

Console.WriteLine(Read("~{stand(retail)}"));
// retail-50
Console.WriteLine(Read("~{stand('') ?? none}"));
// none

static string? Read(string text) => new ConfigurationBuilder()
    .AddInMemoryCollection([new("Test", text)])
    .AddExpressions(ExpressionMode.Expand, o => o.AddContoso()) // must be last
    .Build()["Test"];

public static class ContosoExpressions
{
    public static ExpressionOptions AddContoso(this ExpressionOptions options) => options
        .AddFunc("stand", (_, team) => team.Length == 0 ? null : $"{team}-50");
}
```

- Two configurations share no result, so tests do not change each other.
- A test of a function that uses `~{branch}` or `~{ticket}` needs no repository: put the key `ConfigurationExpressions:GitBranch` into the values of the test.
- Only `~{worktree}` and `~{port(...)}` need a folder with a repository as `o.ContentRoot`. [Add functions to an extension](extensions.md#add-functions-to-an-extension) shows how to make one.

## Skip a live test without a login

A live test runs against a real account. On a machine without the login it should skip and not fail. Check only its section, so the stores of the other accounts are not asked:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Orders:Password", "~{password(orders)}"),
        new("Retail:Password", "~{config(Retail:Pasword)}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc("password", (ctx, name) => throw ctx.Unavailable("nobody is logged in.", "run 'contoso login'."))) // must be last
    .Build();

Console.WriteLine(Decide("Orders"));
// skip
Console.WriteLine(Decide("Retail"));
// fail

string Decide(string section)
{
    var mistakes = configuration.FindExpressionMistakes(section);
    if (mistakes.Count == 0)
        return "run";
    return mistakes.All(mistake => mistake.Code is "no-value" or "store-unavailable") ? "skip" : "fail";
}
```

- With xUnit v3, skip with `Assert.Skip(mistakes[0].Message)`. The message never has a secret.
- Every other id is a real mistake, such as [`key-not-set`](errors.md#key-not-set) for a typo or [`function-stopped`](errors.md#function-stopped) for a locked store. So the test fails and nobody misses it.
- Your own function around a command-line tool gives `command-not-found` when the tool is not installed. To skip then too, turn it into `store-unavailable`, see [Unavailable](functions.md#unavailable).
- A login that is expired or refused is `function-stopped`, so the test fails. Only a missing login skips it.

## Check the settings files in CI

`VerifyExpressions()` finds a wrong name or a missing value before the application starts. It runs the functions, so give functions with fixed values in place of the stores:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

// Only for this example: a test reads the real file of the project.
File.WriteAllText("appsettings.Development.json", """
    {
      "Main": "Server=db;Password=~{1pass(op://dev/retail/password) | conn}",
      "Cache": "~{env(CACHE)}",
      "Mail": "~{evn(MAIL)}"
    }
    """);

var configuration = new ConfigurationBuilder()
    .SetBasePath(Directory.GetCurrentDirectory())
    .AddJsonFile("appsettings.Development.json")
    .AddExpressions(ExpressionMode.Expand, o => o
        .AddFunc(OnePasswordExtension.Names.OnePass, (ctx, reference) => "fake")
        .AddFunc(EnvironmentExtension.Names.Env, (ctx, name) => "fake")) // must be last
    .Build();

try
{
    configuration.VerifyExpressions();
    Console.WriteLine("all correct");
}
catch (ExpressionException error)
{
    Console.WriteLine(string.Join(", ", error.Keys));
    // Mail
}
```

Do not add the real extension next to a function with the same name: that is a [name conflict](errors.md#name-conflict).
