---
name: dragoant-configuration-expressions
description: Use expressions like ~{branch}, ~{env(NAME)} or ~{1pass(op://vault/item/field)} in .NET configuration values with DragoAnt.Configuration.Expressions. Use it to take a plain password out of appsettings.json, secrets.json or launchSettings.json, to read or change local settings, the local environment or user secrets (secrets.json, dotnet user-secrets) without seeing a secret, to make one launch profile follow the git branch, to read a value from 1Password, the OS keyring, Vault, Docker, kubectl, AWS or Azure Key Vault, to write an own function or a company package, to test such a configuration, or when an error has a link to dragoant.github.io/Configuration/errors.
license: MIT
---

# Expressions in .NET configuration values

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;Database=retail-~{branch | slug};Password=~{1pass(op://dev/retail/password) | conn}"
  }
}
```

The application replaces `~{...}` when it reads the value. The file has no password, and the database name follows the git branch: `retail-feature-abc-50` on `feature/abc-50`. This works only in development: in every other environment an expression is an error.

## When not to use it

Say it to the user, and do not add the package, when the task is only one of these:

- **Secrets in production.** Use the secret store of the team, or a configuration provider for it.
- **One plain local password and nothing else.** `dotnet user-secrets` is enough.
- **Services that are started together.** .NET Aspire starts them and gives them their addresses and connection strings.

This folder has everything for work without web access:

| File | Read it for |
| --- | --- |
| `examples.md` | complete programs with their output |
| `stores.md` | setup, first value and errors of each store |
| `errors.md` | every error, by the last part of its `Docs:` link |
| `testing.md` | tests of a configuration with expressions |
| `check-secrets.cs` | nothing: run it before you open a `secrets.json` |

The same for people: [the documentation](https://dragoant.github.io/Configuration/).

## First steps

1. **Leave the value in its file.** An expression replaces a value where it stands, when the file is local: `secrets.json`, `appsettings.Development.json` or `launchSettings.json`. Only from `appsettings.json` does the value move: every environment reads this file, and outside of development an expression is an error. Move it to `secrets.json`, or to `appsettings.Development.json` when the team shares it or when `dotnet user-secrets init` is not allowed.
2. **Change only what was asked.** When the user names the password, move the password. Leave the login, the server and all other values as they are.
3. **Report each step that did not work,** and what you did in its place. For example: "`dotnet user-secrets init` was not allowed, so the expression is in `appsettings.Development.json`."

## Check the project

1. Search the projects for `DragoAnt.Configuration.Expressions` and the code for `AddExpressions` or `AddConfigurationExpressions`. When one of the calls is there, add to it. Do not write a second one.
2. Read which functions exist: the `AddExtension<...>`, `AddFunc` and `Add<Company>()` calls inside of it. A function that is not added is an error, not a text.
3. Look at the target framework. The package has `netstandard2.0`, `net10.0` and `net11.0`. So .NET Framework 4.8, .NET 8 and .NET 9 work too.
4. Look at the environment of the launch profile, `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT`. Expressions are replaced only in `Development`. An application without this variable runs as `Production`.

## Add the package

```sh
dotnet add package DragoAnt.Configuration.Expressions
```

AWS and Azure have their own packages: `DragoAnt.Configuration.Expressions.Aws` and `DragoAnt.Configuration.Expressions.Azure`.

In a web application:

<!-- no-run: starts a host that waits -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);

// Add your own configuration sources before this call.
builder.Configuration.AddExpressions(o => o
    .AddExtension<EnvironmentExtension>()
    .AddExtension<GitExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

- **Add only the extensions** whose functions the values use. The two here are an example.
- **`CreateBuilder` has already added** the settings files, the user secrets and the environment variables. Do not add `AddUserSecrets` a second time: it would win over the environment variables and the command line.
- **Write `VerifyExpressions()` right after `Build()`.** It finds all wrong expressions at the start, not one by one when they are read. Without it nothing is checked at the start.
- **In a worker** with `Host.CreateApplicationBuilder(args)` the call is the same. Its host has no `Configuration`, so write `builder.Configuration.VerifyExpressions();` after `Build()`. The project may need `using Microsoft.Extensions.Configuration;`.
- **There is no log** without `o.LoggerFactory`.
- **The second way** is `builder.AddConfigurationExpressions(o => ...)` on the host builder. It does the same, and adds the check at the start and the log of the host. Leave it when the project has it, and do not add `VerifyExpressions()` then.

Without a host, the expressions are the last call of the chain:

<!-- no-run: needs the settings files of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json", optional: true)
    .AddUserSecrets<Program>()
    .AddEnvironmentVariables()
    .AddExpressions(o => o.AddExtension<GitExtension>()) // must be last
    .Build();

configuration.VerifyExpressions();
```

- **Packages:** `Microsoft.Extensions.Configuration.Json`, `Microsoft.Extensions.Configuration.UserSecrets` and `Microsoft.Extensions.Configuration.EnvironmentVariables`.
- **User secrets:** `dotnet user-secrets init`, then `dotnet user-secrets set Database 'retail-~{branch | slug}'`.
- **Run it** in sh with `DOTNET_ENVIRONMENT=Development dotnet run`, in PowerShell with `$env:DOTNET_ENVIRONMENT = 'Development'` and then `dotnet run`.
- **An `appsettings.json`** is read from the folder of the built program: set `CopyToOutputDirectory` for it.

The environment comes from the host. Without a host it comes from `DOTNET_ENVIRONMENT` and `ASPNETCORE_ENVIRONMENT`, and from a key `environment` in memory, on the command line or in variables with a prefix. Each that is set must be local, and without any of them it is `Production`. When the code calls `Sources.Clear()`, changes `builder.Environment` or makes an empty host, add `o.EnvironmentName = builder.Environment.EnvironmentName;` to the call. With `SetBasePath` and no host, add `o.EnvironmentName = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") ?? "Production";`.

## The local environment: secrets.json

The user secrets file, `secrets.json`, has the settings of one developer on one machine. It is not in git and wins over `appsettings*.json`. When every secret in it is an expression, you may read and edit it.

**Run the check before you open the file**, each time, because the user can change it. Do not run `dotnet user-secrets list` before it either: it prints all values.

```sh
dotnet run --file <this folder>/check-secrets.cs -- <folder of the project>
```

The argument can also be a `UserSecretsId` or the path of a `secrets.json`. The check needs the .NET SDK 10 or newer. It shows the keys and the path of the file, never a value. A part of a key that can be a secret itself is shown as `<name>`, and plain text under a key with letters that are not ASCII is `secret?`, because the check knows only English words.

| Exit code | Do |
| --- | --- |
| 0 | Read and edit the file freely. The check is a guess: when you see a plain value that looks like a secret, stop and tell the user. Put a new setting of this machine here: the local database, the address of a service on this machine, a value with `~{branch}`. |
| 3 | Do not open the file, not even a part of it. Follow the steps below. |
| 2 | Read the message. When the file does not exist yet, create it at the path of the message. When the project has no `UserSecretsId`, run `dotnet user-secrets init`. When you cannot run it, use `appsettings.Development.json` and tell the user. |

With another exit code the check did not run: 1 is a build that failed. Do not open the file then.

For exit code 3:

1. Name the keys with `secret?` to the user. A `comment in line 3` is an old value in a comment: the user deletes it. For a key with `<name>`, the user looks for the real name. Do not ask for it.
2. For each key give the command that stores the secret, and the expression to write. The user runs the command and edits the file, because it still has the secret. On Windows with the keyring:

    ```text
    cmdkey /generic:contoso-smtp /user:app /pass
    "Smtp:Password": "~{keyring(contoso-smtp)}"
    ```

    In a connection string the login and the password come from one entry, which `cmdkey /generic:my-db /user:<login> /pass` stores: `User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}`. The commands of macOS, Linux and the other stores are in `stores.md`.
3. When a key is `secret?` but harmless, the user moves it to `appsettings.Development.json` or tells you what to do. Do not decide it yourself.
4. Check that the extension is added in the code.
5. Run the check again, and go on when it says 0.
6. Tell the user to change a secret that a tool or an agent could have read before.

**Never write a plain secret into the file**, also not for a test and not after `??`. When the user gives you one in the chat, do not store it: give the command. After each change of the file run the check again.

.NET loads the file only in `Development`, and only for a project with a `UserSecretsId`. `AddExpressions` must come after it, which is so in a standard host.

## Choose the function

| You want | Write | Add |
| --- | --- | --- |
| a password from 1Password | `~{1pass(op://vault/item/field)}` | `OnePasswordExtension` |
| a password from the keyring of the system | `~{keyring(name)}`, `~{keyring(service, user)}` | `KeyringExtension` |
| the login of the same keyring entry | `~{keyring-user(name)}` | `KeyringExtension` |
| a field from Vault or OpenBao | `~{vault(path, field)}` | `VaultExtension` |
| a secret from AWS | `~{aws-secret(name)}`, `~{aws-secret(name, field)}`, `~{aws-param(name)}` | `AwsExtension`, its own package |
| a secret from Azure Key Vault | `~{azure-secret(vault, name)}` | `AzureExtension`, its own package |
| a variable or a file | `~{env(NAME)}`, `~{file(path)}` | `EnvironmentExtension` |
| the user or the machine | `~{user}`, `~{machine}` | `EnvironmentExtension` |
| the branch or the worktree | `~{branch}`, `~{worktree}` | `GitExtension` |
| the id of the task in the branch, `ABC-50` or `123` | `~{ticket}` | `GitExtension`, with `TicketProjects` or `TicketStyles` |
| a port for each worktree | `~{port(5000)}` | `GitExtension` |
| the host port of a container | `~{docker(container, port)}` | `DockerExtension` |
| the namespace or context of kubectl | `~{kube(namespace)}`, `~{kube(context)}` | `KubernetesExtension` |
| the same text in several settings: put it into `ConfigurationExpressions:Vars` | `~{var(Domain)}` reads `ConfigurationExpressions:Vars:Domain` | nothing, it is built in |
| the value of another key | `~{config(Section:Key)}` | nothing, it is built in |
| the name of the chosen preset | `~{preset}` | `o.UsePresets()` |
| anything else | your own name | `o.AddFunc("name", ctx => ...)` |

For a secret, take the store that the team already uses. Ask when you do not know it. Do not choose one yourself.

## Choose the format

A value goes into the text as it is. A special character in it can break the text around it.

- **In a connection string:** `Password=~{env(DB_PWD) | conn}`. Without the format, the password `ab;cd` is cut at `;`.
- **In a string in JSON text:** `"~{env(DB_PWD) | json}"`. Without the format, a `"` in the password ends the string.
- **In an address:** `amqp://app:~{env(DB_PWD) | url}@mq`. Without the format, the password `p@ss/w#1` moves the host.
- **For small or capital letters:** `retail-~{ticket | lower}`, `~{ticket | upper}`. They make nothing safe.
- **For a name in DNS or Kubernetes:** `~{branch | slug}` gives `feature-abc-50` for `feature/ABC-50`, at most 63 characters. A value without an ASCII letter or digit is an error.
- **For the value of a Kubernetes secret:** `~{... | base64}` writes it, `~{... | unbase64}` reads it.
- **For white space at the ends:** `~{file(db.txt) | trim}`.

Up to 8 formats run from left to right, after `??`: `~{ticket | lower | conn}`. Put `conn`, `json` or `url` last. There is no format to replace text: add your own with `o.AddFormat("name", value => ...)`, or in an extension with its `AddFormat`. When the code has `o.UseTextFormats = false` or `o.UseEscapeFormats = false`, the standard formats of this group are missing: do not switch `UseEscapeFormats` off yourself.

`conn` is right only when the expression is the whole value of a pair: `Password=~{... | conn}`. It is wrong in `Database=retail-~{branch | conn}`, because it can put quotes in the middle of the value: write `Database=retail-~{branch | slug}`.

## Several environments, one word

`o.UsePresets()` lays the section `ConfigurationExpressions:Presets:<name>` over the other values. The key `ConfigurationExpressions:Preset` has the name, for example the variable `ConfigurationExpressions__Preset` in the launch profile. `o.UsePresets(key)` takes the name from another key.

```jsonc
{
  "Orders": "https://orders~{var(Suffix)}",
  "ConfigurationExpressions": {
    "Vars": { "Suffix": ".dev.contoso.example" },
    "Presets": {
      "stage": {
        "ConfigurationExpressions": { "Vars": { "Suffix": ".stage.contoso.example" } }
      }
    }
  }
}
```

A preset has keys from the root, so a variable in it needs the full section, as above.

A value of a preset has the place of its source: in one file the preset wins, and a plain value in a later source wins over it. To change one value on one machine, write it into the same preset in `secrets.json`. A preset needs a list that is as long as the one below it.

## The section of the package

Everything that the package reads for itself is in the section `ConfigurationExpressions`: `Vars`, `Presets`, `Preset` and `GitBranch`. Search the code for `SectionName` before you write one of these keys: `o.SectionName = "ContosoExpressions"` in the application, or `SectionName` in an extension of the company, gives the section another name. Do not change the name without being asked, because all keys move.

`VerifyExpressions()` checks the names in this section:

- **A variable in `Vars` needs an expression that uses it.** Without one it is the error `unused-variable`, also inside of a preset. So write the value and `~{var(Name)}` in the same change, and remove the variable with its last use.
- **A variable that code reads**, also with `ctx.ReadVariable`, needs `o.AddVar("Db:Host", "the server of the database", "localhost")`. The default is optional, and a value in a settings file wins over it. An extension has `AddVar` too.
- **No other key directly in the section.** Put settings of the application into their own section.
- `o.AllowUnusedVars = true` is for applications that share one `secrets.json`. Do not set it only to make an error go away: it also hides a typo.

## Rules that matter

1. **Call `AddExpressions` last.** Expressions in a source that is added later are not replaced, and `VerifyExpressions()` reports them as an error. Plain values in a later source are taken as they are, unless the code has `o.MustBeLast = true`.
2. **`??` is for no value.** `~{env(STAND) ?? dev}` gives `dev` when the variable is missing. It does not hide a failure, such as a locked store, unless the extension has `FallbackOnFailure = true`.
3. **Quote special text.** An argument or a fallback with `,` `(` `)` `{` `}` `'` `|` or `??` goes into single quotes, and `'` is written `''`: `~{file('keys/a, b.txt')}`. No expression is allowed inside the quotes. An empty text is `''`.
4. **One name, one function.** A name of a function, a format or a schema has only `a` to `z`, digits and single `-` between them: `sql-server`, not `SqlServer` or `sql_server`. Two packages with the same name need `o.WithSchema("co", x => x.AddContoso())`, then write `~{co:name}`, or `o.Rename("old", "new", x => x.AddContoso())`.
5. **A result stays as long as the configuration lives,** in an application until it ends. After a change of the branch or the secret, restart the application. A failure is tried again after the timeout, 30 seconds by default.
6. **Only configuration.** `applicationUrl`, `ASPNETCORE_ENVIRONMENT`, configuration keys and code that calls `Environment.GetEnvironmentVariable` get no replacement.
7. **`~{{` is the text `~{`.** When a value has many `${...}` or `~{...}` of another tool, see "Escape" in `examples.md`.
8. **Not in production.** Everywhere else than in the local environments an expression is an error, and no function runs. Override the key there with a plain value from the usual source, for example an environment variable.

## Prove it without showing a secret

Start the application in `Development`. `VerifyExpressions()` after `Build()` reads all values, so a wrong expression stops the start with one error that names every wrong key. When the application starts, every expression has a value.

Only with `AddConfigurationExpressions` the log of the host also has a line like this:

```text
Expressions were replaced in 3 values. Functions ran 4 times and took 120 ms.
```

The category is `DragoAnt.Configuration.Expressions`, the level is `Information`. With `Debug` each replaced expression has a line, without the result of a secret store. With `AddExpressions` set `o.LoggerFactory` to see the `Debug` lines.

An environment variable without `__` in its name, such as `MY_DB`, is never replaced when no other source has the key and no expression reads it: every read gives its text. Use a key with a section, `Db__Main`, or put the key into `appsettings.json` too, with a plain value or an empty one.

`configuration.FindExpressionMistakes("Contoso")` returns the mistakes of one section and throws nothing: use it in a tool that asks for a missing login, and in a live test that skips without one.

When it fails, there is one line for each mistake. With `AddConfigurationExpressions` a failed start also writes these lines to the log, in one entry with the level `Critical`. For each line:

1. Take the key at its start and the file after `Source:`. Open a `secrets.json` only after `check-secrets.cs`.
2. Do what the text after `Fix:` says.
3. When this is not enough, take the last part of the `Docs:` link. It is a heading in `errors.md`, and also `ExpressionException.Code`.

## Do not do this without being asked

- **Do not print a secret.** Do not write a resolved value to the console, a log, a test output or your answer. `GetDebugView()`, `AsEnumerable()` and a dump of the options show resolved values too. To prove a value, print only that it is not empty.
- **Do not call `op read`**, `vault kv get`, `bao kv get`, `secret-tool lookup`, `secret-tool search`, `security find-generic-password -w`, `aws secretsmanager get-secret-value`, `aws ssm get-parameter --with-decryption` or `az keyvault secret show`. They print the secret. When the fix of an error tells you to run one, ask the user to do it.
- **Do not change a shared store.** Do not create, edit or delete an entry in 1Password, Vault, AWS or Azure. Tell the user which entry is missing.
- **Do not turn on `ExpandEverywhere()`**, and do not add `Production` to `LocalEnvironments`. Then everybody who can write to a configuration source can run the functions there.
- **Do not hide a failure.** Do not set `FallbackOnFailure = true` and do not add a fallback only to make an error go away: the application then uses another value, for example another database.
- **Do not put a secret into `??`.** `~{1pass(...) ?? hunter2}` is a plain secret in a file again.

When you take a plain password out of a file, say that it is still in the git history, and that the user must change it.
