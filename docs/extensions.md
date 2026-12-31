# Your own extension

## Write an extension

An extension is a set of functions and formats that you add with one call. This program has its own extension with one setting:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Queue", "orders-~{stand}"), new("Topic", "~{topic(mail)}")]);
builder.Configuration.AddExpressions(o => o
    .AddExtension<ContosoExtension>(contoso => contoso.Team = "retail")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Queue"]);
// orders-retail-50
Console.WriteLine(builder.Configuration["Topic"]);
// retail/mail

public sealed class ContosoContext(ExpressionContext context, string team) : ExpressionContext(context)
{
    public string Team => team;
}

public sealed class ContosoExtension : ExpressionExtension<ContosoContext>
{
    public string Team { get; set; } = "all";

    protected override ContosoContext CreateContext(ExpressionContext context) => new(context, Team);

    protected override void AddBuiltIns() =>
        AddFunc("stand", ctx => $"{ctx.Team}-50")
            .AddFunc("topic", (ctx, name) => $"{ctx.Team}/{name}");
}
```

You do not need an extension for one function: [`o.AddFunc`](functions.md) is enough. Write an extension when the functions share settings, a context or a timeout.

## Context

`CreateContext` makes the first parameter of every function in the extension. It runs for each call of a function. An exception in it counts as a failure of the function.

- Take a class that extends `ExpressionContext`, as above, to add members to it.
- When you need nothing more, use `ExpressionExtension<ExpressionContext>` and return the context as it is.

## What an extension can change

| Member | What it does |
| --- | --- |
| `AddBuiltIns` | adds the functions and formats that the extension always has; it runs once for each instance, before the callback of `AddExtension` |
| `AddFunc`, `AddFuncAny` | adds a function, inside the extension or in the callback of `AddExtension` |
| `AddFallback`, `AddFallbackAny` | adds a [fallback in code](functions.md#fallbacks) |
| `AddFormat` | adds a [format](formats.md#formats-of-an-extension), which works for all values |
| `AddVar` | [declares a variable](#declare-a-variable), with a description and a default |
| `FunctionTimeout` | the [timeout](functions.md#timeout) of its functions |
| `FallbackOnFailure` | lets `??` replace a failure |
| `ShowsResults` | `true` says that no result is a secret, so [the log shows the results](logging.md#results) |
| `SectionName` | [chooses the section](#choose-the-section) of the package |

- The extension needs a constructor without parameters. A project gives it values with settings, such as `Team` above.
- `AddBuiltIns` does not see these settings yet. Read a setting inside of a function or in `CreateContext`.

## Choose the section

An extension of a company can choose the [section of the package](variables.md#the-section-of-the-package) for all its applications:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("ContosoExpressions:Vars:Domain", "contoso.example"),
    new("Api", "https://api.~{var(Domain)}"),
]);
builder.Configuration.AddExpressions(o => o.AddExtension<ContosoExtension>()); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.contoso.example

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    protected override string? SectionName => "ContosoExpressions";

    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltIns() => AddFunc("stand", ctx => "abc-50");
}
```

- An application that sets `o.SectionName` itself wins, in any order of the lines.
- Two extensions with different names are an [error](errors.md#section-name) that names both, when the application sets none.
- A method such as `AddContoso()` that sets `o.SectionName` counts as the application. Use the member of the extension, so that a conflict is found.

## Declare a variable

An extension can declare the [variables](variables.md#declare-a-variable) that its applications have. An application that sets one of them gets no error, also when no expression uses it:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Api", "https://api.~{var(Domain)}")]);
builder.Configuration.AddExpressions(o => o.AddExtension<ContosoExtension>()); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.contoso.example

public sealed class ContosoExtension : ExpressionExtension<ExpressionContext>
{
    protected override ExpressionContext CreateContext(ExpressionContext context) => context;

    protected override void AddBuiltIns() =>
        AddVar("Domain", "the domain of all services", "contoso.example")
            .AddVar("Region", "the region of the reports");
}
```

An application that declares the same name gets a [name conflict](errors.md#name-conflict). To change the value, it sets the key in a settings file.

## Add functions to an extension

The callback of `AddExtension` can add functions. They get the context of the extension. Here a function uses the branch from the Git extension:

```csharp
using DragoAnt.Configuration.Expressions;

// Only for this example: a small repository. In your application, leave o.ContentRoot out.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/abc-50\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o =>
{
    o.ContentRoot = project;
    o.AddExtension<GitExtension>(git => git
        .AddFunc("stand", ctx => ctx.Branch?.Replace('/', '-')));
}); // must be last

Console.WriteLine(builder.Configuration["Database"]);
// retail-feature-abc-50
```

The callback can also change the settings of the extension and add a [format](formats.md#formats-of-an-extension).

A second `AddExtension<GitExtension>` uses the same instance. It adds functions, and the built-in functions are not added again.

## A company package

Put the functions of your company in one method, and share it as a package. Every project then has the same names:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Url", "https://~{stand}.~{domain}")]);
builder.Configuration.AddExpressions(o => o.AddContoso()); // must be last

Console.WriteLine(builder.Configuration["Url"]);
// https://abc-50.contoso.example

public static class ContosoExpressions
{
    public static ExpressionOptions AddContoso(this ExpressionOptions options) => options
        .AddFunc("stand", _ => "abc-50")
        .AddFunc("domain", _ => "contoso.example");
}
```

- The method can call `AddExtension` too, for example to choose the 1Password account of the company.
- Reference the package `DragoAnt.Configuration.Expressions` from yours. A project that uses your package gets it too.
- Call `AddContoso()` once. A second call is a [name conflict](errors.md#name-conflict).
- A project that already uses one of your names can put the call into [`WithSchema`](functions.md#schemas) or [`Rename`](functions.md#rename).

For a function name, a constant helps the project that adds a fallback. The extensions of this library have them: `OnePasswordExtension.Names.OnePass` is `"1pass"`.

## Rules for a good function

- Return `null` when there is no value. Use [`ctx.Fail`](functions.md#fail) when something is broken, so that `??` does not hide it.
- Never put a secret into the texts of `ctx.Fail`.
- Pass `ctx.CancellationToken` to everything that waits.
- Do not write a function that runs any command from its argument. Everybody who can write a setting could then run a command. [Security](concepts/security.md) says more.
