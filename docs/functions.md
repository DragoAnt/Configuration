# Functions

This page is about your own functions and the rules for all of them. [Reference](reference.md#functions) lists the functions that the library brings.

## Add a function

A function gives the value for an expression. Add it with a name, and write the name in a setting:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Database", "retail-~{stand}"),
    new("Queue", "~{join(orders, ~{stand})}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("stand", _ => "abc-50")
    .AddFunc("join", (_, left, right) => $"{left}-{right}")); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
Console.WriteLine(builder.Configuration["Queue"]);
// orders-abc-50
```

- `stand` is only a name. In the examples of this documentation it is one of several test environments, and `abc-50` is the one for the ticket `abc-50`.
- The first parameter is the [context](#context). The other parameters are the arguments. All arguments are strings.
- `AddFunc` takes a function with 0 to 3 arguments. `AddFuncAny` takes any number of them as a list.
- A function is not async, because reading configuration is not async.
- The result is never searched for expressions again.

**A function runs once for the same name and arguments.** The result stays as long as the configuration lives, also after a settings file is loaded again. "No value" stays too. A failure stays for the [timeout](#timeout), then the next read calls the function again.

**It can run on several threads at once,** for different arguments. So protect what the calls share, for example a list or a client that is made at the first call.

## Names

A name has only the letters `a` to `z`, digits and single `-` between them: `stand`, `1pass`, `sql-server`. The same rule holds for functions, [formats](formats.md) and [schemas](#schemas). Another name is an error in the call that adds it, and the error suggests a correct one: `short-name` for `short_name` or `shortName`. In a value, `~{Stand}` is a [syntax error](errors.md#syntax).

The names `prefix`, `config`, `var`, `arg` and `preset` are reserved. `arg` does nothing today.

**One name, one function.** A name that is already used is an error in the call that adds it. The error lists all names with a conflict and who uses them. Nothing of this call is added.

For two functions with the same name there are two ways out: a schema or a new name.

## Schemas

`WithSchema` puts a schema before every name that is added inside:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Both", "~{stand} ~{co:stand}")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("stand", _ => "mine")
    .WithSchema("co", x => x.AddFunc("stand", _ => "theirs"))); // must be last

Console.WriteLine(builder.Configuration["Both"]);
// mine theirs
```

- A function inside a schema has only the long name.
- A schema inside a schema is an error.
- An extension inside a schema is an instance of its own, with its own settings.
- A [format](formats.md#formats-of-an-extension) keeps its name, because `| name` has no schema.

## Rename

`Rename` changes one name that is added inside. The other names stay:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Ticket", "~{jira-id} in ~{team}")]);
builder.Configuration.AddExpressions(o => o
    .Rename("ticket-id", "jira-id", x => x
        .AddFunc("ticket-id", _ => "abc-50")
        .AddFunc("team", _ => "retail"))); // must be last

Console.WriteLine(builder.Configuration["Ticket"]);
// abc-50 in retail
```

- `Rename` changes a function with its fallback in code, and also a [format](formats.md#formats-of-an-extension). When a function and a format inside have the same name, both get the new one.
- A name that is not added inside is an error. The error lists the names that are.

## Fallbacks

A fallback is the value for the case that a function gives none. There are two places for it:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("InText", "~{ticket ?? dev}"),
    new("InCode", "~{stand}"),
    new("Both", "~{stand ?? dev}"),
]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("ticket", _ => null)
    .AddFunc("stand", _ => null)
    .AddFallback("stand", _ => "abc-50")); // must be last

Console.WriteLine(builder.Configuration["InText"]);
// dev
Console.WriteLine(builder.Configuration["InCode"]);
// abc-50
Console.WriteLine(builder.Configuration["Both"]);
// abc-50
```

The first of these that gives a value wins:

1. The function.
2. The fallback in code, `AddFallback`. It counts when the function has no value and when it fails. It gets the same arguments.
3. The fallback in the text, after `??`. It counts when the function has no value. After a failure it counts only when the extension has `FallbackOnFailure = true`. A function of `o.AddFunc` has no extension, so there `??` never replaces a failure.
4. An error.

So `??` does not hide a locked store, unless you allow it:

```text
o.AddExtension<OnePasswordExtension>(op => op.FallbackOnFailure = true)
```

Rules for a fallback in code:

- Each function has one. A second one is a conflict.
- Add it where the function comes from. For a function of an extension, that is the callback of `AddExtension`. For a function of `o.AddFunc`, it is `o.AddFallback`.
- It takes the same number of arguments as the function. `AddFallbackAny` fits every function.
- `WithSchema` and `Rename` change the function and its fallback together.

**A fallback after a failure stays as long as the configuration lives.** So a running application does not change to another database when the store answers again. With `??` this is true for expressions that have a `??`. The same expression without `??` works again when the store does. The log has one warning for each key and expression where a fallback replaced a failure.

## No value

`null` means "no value". An empty string is a value:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Empty", "[~{empty ?? dev}]"), new("None", "[~{none ?? dev}]")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("empty", _ => "")
    .AddFunc("none", _ => null)); // must be last

Console.WriteLine(builder.Configuration["Empty"]);
// []
Console.WriteLine(builder.Configuration["None"]);
// [dev]
```

`throw ctx.NoValue()` does the same as `return null`. Use it deep inside a function.

In `vault` and `aws-secret`, a JSON field that is `null` is no value too. It does not become the text `null`.

Without a fallback, no value is an [error](errors.md#no-value).

## Fail

`ctx.Fail(problem, fix)` ends a function with your own error text:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Db", "~{store}")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("store", ctx => throw ctx.Fail("the contoso store is locked.", "unlock it and try again."))); // must be last

try
{
    _ = builder.Configuration["Db"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Message);
    // Db: ~{store} failed: the contoso store is locked. Source: MemoryConfigurationProvider. Fix: unlock it and try again. Docs: https://dragoant.github.io/Configuration/errors/#function-stopped
}
```

**Warning:** both texts are shown, so never put a secret into them. For every other exception the error shows only its type, because its message can contain a secret.

## Unavailable

`ctx.Unavailable(problem, fix)` says that this machine cannot use the store at all: a tool is not installed, or nobody is logged in. It is a failure like `Fail`, with its own id:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Db", "~{store}")]);
builder.Configuration.AddExpressions(o => o
    .AddFunc("store", ctx => throw ctx.Unavailable("nobody is logged in to the contoso store.", "run 'contoso login'."))); // must be last

try
{
    _ = builder.Configuration["Db"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Code);
    // store-unavailable
}
```

Use it only when you are sure. For a store that is locked, or that refuses a login, use `Fail`. A program can then ask for the login, or a live test can skip itself. See [Store unavailable](errors.md#store-unavailable).

**A tool that is not installed** gives [`command-not-found`](errors.md#command-not-found) from `ctx.RunCommand`. The library cannot know that the tool belongs to a store, so catch this id and say it:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Db", "~{store}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("store", ReadStore)); // must be last

try
{
    _ = builder.Configuration["Db"];
}
catch (ExpressionException error)
{
    Console.WriteLine(error.Code);
    // store-unavailable
}

static string? ReadStore(ExpressionContext ctx)
{
    try
    {
        return ctx.RunCommand("contoso-store", "read");
    }
    catch (ExpressionException error) when (error.Code == "command-not-found")
    {
        throw ctx.Unavailable("the command 'contoso-store' is not found.", "install it, then restart the terminal.");
    }
}
```

## Ask for a missing login

A tool with a window or a terminal can ask a person when the store has nothing or cannot be used. Put the question into a fallback in code:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Orders", "User Id=app;Password=~{password(orders) | conn}"),
    new("Retail", "User Id=app;Password=~{password(retail) | conn}"),
]);
builder.Configuration.AddExpressions(o =>
{
    o.FunctionTimeout = Timeout.InfiniteTimeSpan;
    o.AddFunc("password", (ctx, name) => name == "orders" ? "abc-50" : null);
    o.AddFallback("password", (ctx, name) => Ask(name));
}); // must be last

Console.WriteLine(builder.Configuration["Orders"]);
// User Id=app;Password=abc-50
Console.WriteLine(builder.Configuration["Retail"]);
// User Id=app;Password=typed-for-retail

static string? Ask(string name) => $"typed-for-{name}";
```

- The fallback gets the same arguments as the function. It runs when the function has no value and when it fails, so also for a locked store.
- `Timeout.InfiniteTimeSpan` gives the person all the time. With a limit, an answer that comes later is not used.
- When the person closes the question, return `null`. When the function had no value, the text after `??` then counts, or it is an error. When the function failed, its error stays: `??` replaces it only with [`FallbackOnFailure`](#fallbacks).
- The answer stays as long as the configuration lives. The question comes once for each name, also with several threads. Only when the function failed and the person closed the question, a read asks again after the [time that a failure is kept](#timeout).
- For a function of an extension, add the fallback in the callback of `AddExtension`: `keyring.AddFallbackAny(KeyringExtension.Names.Keyring, (ctx, arguments) => Ask(arguments[0]))`. Set `keyring.FunctionTimeout` there, so the other functions keep their limit.
- To know before you ask which values are missing, use [`FindExpressionMistakes`](builder.md#find-the-mistakes). When the person stores the value in the keyring instead, build a new configuration: "no value" is kept as long as the configuration lives.

## Timeout

A function has 30 seconds. Change it for all functions or for one extension:

```text
o.FunctionTimeout = TimeSpan.FromMinutes(1);
o.AddExtension<OnePasswordExtension>(op => op.FunctionTimeout = TimeSpan.FromMinutes(2));
```

- The time must be more than zero and at most 24 days and 20 hours, or `Timeout.InfiniteTimeSpan`, which has no limit.
- The timeout cancels `ctx.CancellationToken`. Pass the token to everything that waits. A function that ignores the token is not stopped.
- **A value that comes after the timeout is not used.** The call is a timeout, also when the function returns later. "No value" after the timeout counts as a timeout too. Only an error of the function itself, such as `ctx.Fail(...)`, keeps its text.
- `ctx.RunCommand` uses the token: at the timeout it stops the command and its child processes. When a command ends but a child process still writes, its output is waited for at most 1 second.
- A fallback in code gets the same time again.
- After a timeout, the other functions of the same extension are not called for as long as the timeout is. So you do not wait 30 seconds for each password. Functions of `o.AddFunc` do not block each other. But one such function blocks itself: after a timeout of `~{slow(a)}`, `~{slow(b)}` is not called for the same time either.
- The timeout is also the time that a failure is kept. After it, the next read tries again.
- When another thread already runs the same call, a read waits for its result: at most the timeout and 5 seconds, or twice the timeout and 5 seconds with a fallback in code. After that it is an [error](errors.md#reads-itself).

**Without a limit,** for a function that waits for a person:

- The token is never cancelled.
- A second thread that reads the same expression waits and gets the same result.
- A failure is kept for 30 seconds.
- A function that reads its own key is still an error. But two functions that read each other on two threads wait for ever, because nothing ends them. So a function without a limit should not read the configuration.

## Commands

`ctx.RunCommand` runs a program and returns its output:

<!-- no-run: needs git and a repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Author", "~{author ?? nobody}")]);
builder.Configuration.AddExpressions(o => o.AddFunc("author", ctx => ctx.RunCommand("git", "config", "user.name"))); // must be last

Console.WriteLine(builder.Configuration["Author"]);
```

| Case | Result |
| --- | --- |
| exit code 0 | the output without its last line break |
| another exit code | `null`, so the function has no value |
| the command is not found | an [error](errors.md#command-not-found) |
| the command is found but cannot be started, for example because this user may not execute it | an error with the command and its file; the next folder in `PATH` is not tried |
| the arguments are too long for the system: 32,767 characters together on Windows, usually 128 KB for one on Linux | an error that says so |
| on Windows, the path of the content root is longer than 258 characters | an error that says so: Windows starts no program there |
| the command writes more than 16 MB, as its output or as its error text | an error for every exit code, and the command is stopped |
| the content root does not exist, or is not an absolute path | an [error](errors.md#content-root) |

- There is no shell. Each argument reaches the program as it is, and `|` or `%PATH%` has no special meaning.
- The program cannot ask in the terminal: its input is closed. On .NET Framework with a UTF-8 console, the program first gets a byte order mark, 3 bytes, as its input.
- It runs in the [content root](environments.md#content-root). Without one, it runs in the folder of the program file, such as the folder of `git`.
- It gets the environment variables of your application. So in a git hook, `RunCommand("git", ...)` gets the `GIT_DIR` of the hook and reads that repository, which can be another one than the one of your project.
- Only absolute folders in `PATH` are searched, not the current folder and not the folder of the application. You can also give an absolute path.
- A `.cmd` or `.bat` file is not started. On Windows, use the `.exe` or `.com` file.
- The output is read as UTF-8. A command whose output is not UTF-8 is an error. On Windows this can be your own .NET program: it writes other letters than ASCII in the encoding of the console, until it sets `Console.OutputEncoding = Encoding.UTF8`.

`null` for a failed command can hide a problem behind `??`. To make it an error, write `ctx.RunCommand(...) ?? throw ctx.Fail(...)`.

## Context

The first parameter of a function has these members:

| Member | What it is |
| --- | --- |
| `ContentRoot` | the folder of the application, or `null` |
| `RequireContentRoot()` | the same, but an error with the fix when it is not set |
| `CancellationToken` | cancelled at the [timeout](#timeout) |
| `RunCommand(file, arguments)` | runs a [command](#commands) |
| `ReadVariable(name)` | the value of a [variable](variables.md) with its expressions replaced, or its default, or `null`; [declare](variables.md#declare-a-variable) the variable |
| `NoValue()` | an exception that means [no value](#no-value) |
| `Fail(problem, fix)` | an exception with [your text](#fail) |
| `Unavailable(problem, fix)` | the same for a store that this machine [cannot use](#unavailable) |

**Declare every variable that a function reads** with `o.AddVar`. [`VerifyExpressions()`](builder.md#verify) sees a read only when the function runs. When a plain value is over the expression, for example in `secrets.json` or in a test, the function does not run. A variable that is not declared is then the error [`unused-variable`](errors.md#unused-variable).

The context does not say which key is read, because the same result is used for all keys.

A function may read the configuration that it belongs to, for example `builder.Configuration["Region"]`. The context does not have it, so the function takes it from the code around it. A function that reads a key that needs the same call is an [error](errors.md#reads-itself).

A function of an extension can have a context with more members. The Git extension has [the branch](git.md#context), and you can write [your own](extensions.md#context).
