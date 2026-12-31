# Local settings in secrets.json

.NET has a settings file for one developer on one machine: the user secrets file, `secrets.json`. It is outside of the project, so it is never in git.

When every secret in it is an expression, the file holds no secret. Then it is the place for all your local settings, and a tool or an AI agent may read and edit it.

## What belongs where

| Place | For whom | Example |
| --- | --- | --- |
| `appsettings.json`, `appsettings.Development.json` | everybody in the project | a default port, the name of a queue |
| `secrets.json` | you, on this machine | your local database, the address of a service that you started, a reference to a secret |
| a store: [keyring](keyring.md), [1Password](1password.md) | you, or the team | the secret itself |

## Move there in steps

The example uses the keyring of the system. The other stores work the same way.

**1. Store the login and the password** in one entry. `app` is the login. The command asks for the password, so it is in no file and not in the history of the shell:

```powershell
cmdkey /generic:my-db /user:app /pass
```

```sh
# macOS
security add-generic-password -s my-db -a app -w

# Linux
secret-tool store --label=my-db service my-db username app
```

**2. Give the project a user secrets file**, when it has none. This writes a `UserSecretsId` into the project file:

```sh
dotnet user-secrets init
```

The file is here. Create it, when it does not exist:

| System | Path |
| --- | --- |
| Windows | `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` |
| macOS, Linux | `~/.microsoft/usersecrets/<UserSecretsId>/secrets.json` |

**3. Write your local settings.** Each secret is an expression, and the rest is plain:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=~{var(Server)};Database=retail-~{branch ?? main | slug};User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}"
  },
  // the service that runs on this machine
  "Payments": {
    "Url": "http://localhost:5080/payments"
  },
  "Queue": "orders-~{branch ?? main}",
  // one variable of the project, changed for this machine
  "ConfigurationExpressions": {
    "Vars": { "Server": "localhost" }
  }
}
```

`ConfigurationExpressions` is the [section of the package](variables.md#the-section-of-the-package). A [variable](variables.md) or a value of a [preset](presets.md#change-one-value-on-one-machine) that you change here counts only on this machine. A variable with a typo in its name is an [error at the start](errors.md#unused-variable) that shows the right name. When several projects have the same `UserSecretsId`, one of them does not know the variables of the other: set [`o.AllowUnusedVars = true`](variables.md#check-of-the-names) there.

**4. Add the extensions** in `Program.cs`. `CreateBuilder` has already added the settings files, `secrets.json` and the environment variables, so the expressions come after them:

<!-- no-run: needs a web host and an entry in the keyring -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<KeyringExtension>()
    .AddExtension<GitExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

**5. Run the [check](#the-check).** When it says 0, let the agent work with the file.

## The check

`check-secrets.cs` is a program in one file. It is a part of the [agent skill](https://github.com/DragoAnt/Configuration/tree/main/skills/dragoant-configuration-expressions), and it needs the .NET SDK 10 or newer. Take the whole folder: the file `Directory.Build.props` in it keeps the build settings of your repository away.

**Keep the folder out of a project folder**, unless a folder above it starts with a dot, such as `.claude`. Otherwise the project compiles the file too, and its build fails with `CS9298`. The same happens with a NuGet cache inside of a project folder.

```sh
dotnet run --file <folder of the skill>/check-secrets.cs -- .
```

The argument is a folder with one project, a `UserSecretsId`, or the path of a `secrets.json`. Write `--file`: without it, `dotnet run` in the folder of a project starts the project.

It shows each key, but never a value, a part of a value or its length. For the file above:

```text
File: C:\Users\app\AppData\Roaming\Microsoft\UserSecrets\contoso-orders\secrets.json
ConnectionStrings:Main: expression
Payments:Url: plain
Queue: expression
ConfigurationExpressions:Vars:Server: plain
No value looks like a secret.
```

A part of a key can be a secret too. A part that looks like one, or that stands below a name such as `ApiKeys`, is shown as `<name>`: `ApiKeys:<name>: secret?`. Look for it in the file yourself.

| Text | Meaning |
| --- | --- |
| `expression` | every secret part comes from an expression |
| `plain` | it looks harmless: a number, a name, an address without a login |
| `secret?` | plain text that can be a secret, or an expression that is wrong |

| Exit code | Meaning |
| --- | --- |
| 0 | no `secret?`: a tool or an agent may open the file |
| 2 | the file cannot be read, or it does not exist yet |
| 3 | at least one `secret?`: do not open it |

With another exit code the check did not run: 1 is a build that failed. Do not open the file then.

- **It decides on the safe side.** Plain text is `secret?` when the key has a word such as `Password`, `Pin`, `Token`, `Key` or `ConnectionString`, also when it is harmless. A plain connection string without a password belongs in `appsettings.Development.json`.
- **The words are English.** So plain text is `secret?` too when the key has a letter that is not ASCII, such as `пароль` or `größe`, and a part of the key below it is shown as `<name>`.
- **A text after `??` counts too.** `~{keyring(smtp) ?? abc}` has a plain secret.
- **A comment counts too**, because who opens the file reads it.
- **It is a guess.** A short password under a key such as `Note` or `Auth` looks like a name, and so does a secret in the argument of a function. A short secret that is a key itself is shown, unless the name above it says that it is one. Look at your own file once before you give it to an agent.

## Which value wins

- `secrets.json` wins over `appsettings.json` and `appsettings.Development.json`. An environment variable, also from `launchSettings.json`, and the command line win over `secrets.json`.
- A standard host, such as `WebApplication.CreateBuilder` or `Host.CreateApplicationBuilder`, loads the file only in the environment `Development`, and only for a project with a `UserSecretsId`.
- Without a standard host, add the file yourself with `AddUserSecrets<Program>()`, before `AddExpressions`: see [The configuration builder](builder.md).
- With a standard host, do not call `AddUserSecrets` again. A second one would win over the environment variables and the command line.
- `AddExpressions` comes after `secrets.json`. A source with an expression that is added later is an [error](errors.md#later-source).

## What stays forbidden

- **A plain secret in the file**, also for a short time.
- **`dotnet user-secrets list` before the check says 0.** It prints all values. After that it is harmless: it prints the expressions, not the secrets.
- **`dotnet user-secrets set` with a plain secret.** It writes the secret into the file, and the shell keeps the command.

## Old copies

A secret that was in the file before can still be in a backup, in a log or in the history of a chat. When a tool or an agent could read it, change the secret in its system, and store the new one.

An expression protects from a file that somebody reads, not from a program that runs as you: see [Security](concepts/security.md#what-it-does-not-protect-from).
