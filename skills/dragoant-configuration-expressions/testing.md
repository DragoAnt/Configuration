# Testing

A test must not ask a real store, and it must not depend on the branch of the developer. Three ways, from the simplest one:

| You test | Do |
| --- | --- |
| an application with its settings | override the keys with plain values |
| your own function or company package | build a small configuration with `ExpressionMode.Expand` |
| the settings files | replace the functions with fakes and call `VerifyExpressions()` |

## Override a key with a plain value

A plain value in a later source wins, and the function never runs:

```csharp
using DragoAnt.Configuration.Expressions;

var runs = 0;
var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Main", "Password=~{password}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("password", ctx => $"{++runs}")); // must be last: values added below are not replaced

// added later on purpose: the plain value of the test wins
builder.Configuration.AddInMemoryCollection([new("Main", "Password=test")]);

Console.WriteLine(builder.Configuration["Main"]);
// Password=test
Console.WriteLine(runs);
// 0
```

The same with `WebApplicationFactory`:

<!-- no-run: needs a web host and a test runner -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<OnePasswordExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/health", () => "ok");
app.Run();

public sealed class ApplicationTests
{
    [Fact]
    public async Task The_application_starts_without_1Password()
    {
        // added later on purpose: the plain value of the test wins
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
            web.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                [new("ConnectionStrings:Main", "Server=localhost;Database=test")])));
        using var client = factory.CreateClient();

        Assert.Equal("ok", await client.GetStringAsync("/health", TestContext.Current.CancellationToken));
    }
}
```

- Override every key that has an expression with a store. For a key that you forget, `VerifyExpressions()` runs its function at the start.
- The override must be plain. An expression in a later source is the error `later-source`.
- When the application has `o.MustBeLast = true`, the source of the test is the error `must-be-last`, also with plain values. Leave the option off in the environment of the tests, or call `AddExpressions(_ => { })` on the configuration builder after the values of the test: it keeps the mode and the settings of the application.
- With `Host.CreateDefaultBuilder` or a plain `ConfigurationBuilder`, a key that `config(...)` reads cannot be overridden later: it is the error `later-override` at the check. Override the key that has the expression instead.

## Test your own function

This test and the next two start no application, so they use a `ConfigurationBuilder` and give the mode themselves:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

static string? Read(string value) => new ConfigurationBuilder()
    .AddInMemoryCollection([new("Key", value)])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("ticket", (ctx, branch) =>
        branch.StartsWith("feature/", StringComparison.Ordinal) ? branch["feature/".Length..] : null)) // must be last
    .Build()["Key"];

Console.WriteLine(Read("~{ticket(feature/abc-50)}"));
// abc-50
Console.WriteLine(Read("~{ticket(main) ?? dev}"));
// dev
```

- Build a new configuration for each test: a result is kept as long as the configuration lives. Two configurations share nothing.
- Test no value and the failure too. Catch `ExpressionException` and compare `Keys` or a part of `Message`.
- For a function that uses the branch, add the key `ConfigurationExpressions:GitBranch` to the values of the test. It needs no repository, and each test can have its own branch, also in parallel. Do not use the environment variable for this: it belongs to the whole process.

## Skip a live test without a login

A live test checks only its own section and skips when every mistake there has the code `no-value` or `store-unavailable`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Orders:Password", "~{password(orders)}"), new("Retail:Password", "~{password(retail)}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddFunc("password", (ctx, name) => name == "orders" ? "test" : null)) // must be last
    .Build();

foreach (var section in new[] { "Orders", "Retail" })
{
    var mistakes = configuration.FindExpressionMistakes(section);
    var skips = mistakes.Count > 0 && mistakes.All(mistake => mistake.Code is "no-value" or "store-unavailable");
    Console.WriteLine($"{section}: {(skips ? "skip" : "run")}");
    // Orders: run
    // Retail: skip
}
```

Do not skip on another code: `key-not-set` is a typo, and `function-stopped` is a locked store or a refused login. An own function around a command-line tool gives `command-not-found` without the tool: catch this code in the function and throw `ctx.Unavailable(problem, fix)`.

## Check the settings files

This finds a wrong name, a wrong number of arguments and a syntax error, without a store:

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

Do not add the real extension next to a fake with the same name: that is the error `name-conflict`.

To check that no expression reaches production, load the files of production and use `ExpressionMode.Reject`: then every expression that no later value overrides is an error.
