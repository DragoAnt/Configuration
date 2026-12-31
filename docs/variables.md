# Variables

`~{var(Domain)}` is the short form of `~{config(ConfigurationExpressions:Vars:Domain)}`. Put a value that many settings need into the section `ConfigurationExpressions:Vars`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("ConfigurationExpressions:Vars:Domain", "~{stand}.contoso.example"),
    new("ConfigurationExpressions:Vars:Db:Host", "db.~{var(Domain)}"),
    new("Api", "https://api.~{var(Domain)}"),
    new("Main", "Server=~{var(Db:Host)};Database=~{var(Db:Name) ?? retail}"),
]);
builder.Configuration.AddExpressions(o => o.AddFunc("stand", _ => "abc-50")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Api"]);
// https://api.abc-50.contoso.example
Console.WriteLine(builder.Configuration["Main"]);
// Server=db.abc-50.contoso.example;Database=retail
```

- All rules of [`config`](syntax.md#read-another-key) count for `var` too.
- An empty name is an [error](errors.md#empty-variable-name).
- A variable is a normal key, so `VerifyExpressions()` checks its value too.
- A variable that nobody uses is an error, see [Check of the names](#check-of-the-names).

[Write a value once](quickstart.md#write-a-value-once) shows it with a password and a change for one machine.

## Declare a variable

When your code reads a variable, or when it needs a default, declare it with `AddVar`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Main", "Server=~{var(Db:Host)};Database=retail")]);
builder.Configuration.AddExpressions(o => o
    .AddVar("Db:Host", "the server of the database", "localhost")
    .AddVar("Region", "the region of the reports")); // must be last

Console.WriteLine(builder.Configuration["Main"]);
// Server=localhost;Database=retail
Console.WriteLine(builder.Configuration["ConfigurationExpressions:Vars:Db:Host"]);
// localhost
```

- The default counts when no source has the variable. Every source and every chosen preset wins over it. A default can have an expression.
- Without a default the variable has no value until a source sets it. This is an error only when an expression uses it, and the error shows the description.
- The description must not be empty: `AddVar` throws an `ArgumentException` then.
- The name is a configuration key without the section, so `Db:Host` is allowed. `WithSchema` and `Rename` do not change it.
- Declare a variable that a function reads with [`ctx.ReadVariable`](functions.md#context) too. Without that it counts as used only when the function runs.
- Two declarations of the same name are a [name conflict](errors.md#name-conflict).
- An [extension](extensions.md#declare-a-variable) can declare variables too.

## Check of the names

.NET ignores a key with a typo. So [`VerifyExpressions()`](builder.md#verify) compares the names in the [section of the package](#the-section-of-the-package) with the known ones:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Api", "https://api.~{var(Domain)}"),
    new("ConfigurationExpressions:Vars:Domain", "contoso.example"),
    new("ConfigurationExpressions:Vars:Domian", "localhost"),
]);
builder.Configuration.AddExpressions(_ => { }); // must be last

try
{
    builder.Configuration.VerifyExpressions();
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message);
    // ConfigurationExpressions:Vars:Domian: no expression uses this variable. Did you mean Domain? Known: Domain. Source: MemoryConfigurationProvider. Fix: correct the name or remove the line. Declare every variable that code reads with o.AddVar, because this check sees such a read only when the function runs. When the settings of another environment use it, declare it too or set o.AllowUnusedVars = true. Docs: https://dragoant.github.io/Configuration/errors/#unused-variable
}
```

| Name | Error |
| --- | --- |
| a variable that an expression uses, but nobody sets | [Key not set](errors.md#key-not-set) |
| a variable that is set, but no expression uses it and nobody declared it | [Unused variable](errors.md#unused-variable) |
| a key directly in the section that the package does not know, such as `Var` | [Unknown setting](errors.md#unknown-setting) |

- **What counts as used:** every expression in every source, on both sides of `??`, and in all presets, also in those that are not chosen.
- **A computed name,** such as `~{var(~{branch})}`, can be any variable. Then unused variables are not looked for, and the [log](logging.md#entries) says so once. The keys directly in the section are still checked.
- **In an environment that is not local** unused variables are not looked for, because the files with the expressions are often not there. The keys directly in the section are checked everywhere.
- **For applications that share one `secrets.json`,** set `o.AllowUnusedVars = true`. Then a variable of another application is no error, but a typo is not found either.

## The section of the package

Everything that the package reads for itself is in one section, `ConfigurationExpressions`:

| Key | What it is |
| --- | --- |
| `ConfigurationExpressions:Vars` | the [variables](#variables) |
| `ConfigurationExpressions:Presets` | the [presets](presets.md), by name |
| `ConfigurationExpressions:Preset` | the name of the chosen preset, with `o.UsePresets()` |
| `ConfigurationExpressions:GitBranch` | the [branch](containers.md#give-the-branch), where there is no repository |

As an environment variable, write `__` for `:`, for example `ConfigurationExpressions__GitBranch`.

An application can give the section another name. It is set only in the code, because it decides where the configuration is read:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("ContosoExpressions:Vars:Domain", "contoso.example"),
    new("Api", "https://api.~{var(Domain)}"),
]);
builder.Configuration.AddExpressions(o => o.SectionName = "ContosoExpressions"); // must be last

Console.WriteLine(builder.Configuration["Api"]);
// https://api.contoso.example
```

- All keys of the table move together. The old section is then a section of your application like any other.
- A name with `:` is a section inside of another one, such as `Contoso:Expressions`. An empty name, or one with an empty part, is an [error](errors.md#section-name).
- An [extension](extensions.md#choose-the-section) can choose the name for its applications.
