# Quickstart

In five steps you make a web application with a value that follows the git branch. After that you read a password from 1Password. You need the .NET SDK 10 or newer and git.

The package also works in applications on .NET 8 and 9 and on .NET Framework 4.8. [Supported targets](README.md#supported-targets) says more.

## 1. Make a project on a branch

```sh
dotnet new web -o Contoso.Orders
cd Contoso.Orders
git init -b feature/abc-50
```

## 2. Add the package

```sh
dotnet add package DragoAnt.Configuration.Expressions
```

## 3. Write an expression

Replace the content of `appsettings.Development.json`:

```jsonc
{
  "Database": "retail-~{branch | slug}"
}
```

`slug` makes a name from the branch: small letters, digits and `-`. So the `/` of the branch becomes a `-`.

## 4. Add the expressions to the application

Replace the content of `Program.cs`. `CreateBuilder` has already added the settings files, the user secrets and the environment variables:

<!-- no-run: needs a web host and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<GitExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
app.Run();
```

A program without a host adds the sources itself, and the expressions come last in the chain. It needs the packages of these sources, and here `Database` is in the user secrets:

<!-- no-run: needs the settings files of a project and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddJsonFile("appsettings.json")
    .AddUserSecrets<Program>()
    .AddEnvironmentVariables()
    .AddExpressions(o => o.AddExtension<GitExtension>()) // must be last: values added below are not replaced
    .Build();

configuration.VerifyExpressions();

Console.WriteLine(configuration["Database"]);
// retail-feature-abc-50
```

Set `DOTNET_ENVIRONMENT=Development` before you run this one: a console program without this variable runs as `Production`.

- `VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.
- When you add a source of your own, add it before `AddExpressions`. With `CreateBuilder`, do not call `AddUserSecrets` again: a second one would win over the environment variables and the command line.

[The configuration builder](builder.md) says more about both.

## 5. Run it

```sh
dotnet run
```

Open the address that the console shows. The page has this text:

```text
retail-feature-abc-50
```

Stop the application, change the branch with `git checkout -b feature/abc-51`, and start it again. The text is now `retail-feature-abc-51`. The branch is read once, so a running application keeps the old one.

**It works only in development.** `dotnet run` uses the launch profile, which sets the environment `Development`. In every other environment this value is an error. [Environments and modes](environments.md) says why, and how to change it.

## The first secret from 1Password

You need the 1Password app and its command-line tool `op`. [1Password](1password.md) shows how to connect them.

1. In 1Password, open the menu of the password field and choose **Copy Secret Reference**.
2. Use the reference in `appsettings.Development.json`:

    ```jsonc
    {
      "Database": "retail-~{branch | slug}",
      "ConnectionStrings": {
        "Main": "Server=localhost;User ID=app;Password=~{1pass(op://dev/retail/password) | conn}"
      }
    }
    ```

3. Add the extension. `Program.cs` is now:

    <!-- no-run: needs a web host, a git repository and a 1Password account -->
    ```csharp
    using DragoAnt.Configuration.Expressions;

    var builder = WebApplication.CreateBuilder(args);
    builder.Configuration.AddExpressions(o => o
        .AddExtension<GitExtension>()
        .AddExtension<OnePasswordExtension>()); // must be last

    var app = builder.Build();
    app.Configuration.VerifyExpressions();

    app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
    app.Run();
    ```

4. Run the application and approve the request of 1Password.

`| conn` puts quotes around a password with a special character such as `;`, so that it does not break the connection string. [Formats](formats.md) shows more.

## Write a value once

Two connection strings often have the same server, database and password. Put these values into the section `ConfigurationExpressions:Vars` of `appsettings.Development.json`, and use them with `~{var(...)}`:

```jsonc
// appsettings.Development.json
{
  "ConfigurationExpressions": {
    "Vars": {
      "Server": "db.contoso.example",
      "Database": "retail-~{branch | slug}",
      "Password": "~{keyring(contoso)}"
    }
  },
  "ConnectionStrings": {
    "Main": "Server=~{var(Server)};Database=~{var(Database) | conn};User ID=app;Password=~{var(Password) | conn}",
    "Reports": "Server=~{var(Server)};Database=~{var(Database) | conn};User ID=app;Password=~{var(Password) | conn};ApplicationIntent=ReadOnly"
  }
}
```

The password comes from the [keyring](keyring.md) of the system. Store it there first, or the application does not start. The command asks for the password. On Windows:

```powershell
cmdkey /generic:contoso /user:app /pass
```

[Store a value](keyring.md#store-a-value) has the commands for macOS and Linux. `Program.cs` needs the extension too:

<!-- no-run: needs a web host, a git repository and an entry in the keyring -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<GitExtension>()
    .AddExtension<KeyringExtension>()); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", (IConfiguration configuration) => configuration["ConfigurationExpressions:Vars:Database"]);
app.Run();
```

To use another server on one machine only, write it into the user secrets file of the project:

```sh
dotnet user-secrets init
dotnet user-secrets set "ConfigurationExpressions:Vars:Server" localhost
```

The file `secrets.json` then has this line:

```jsonc
{
  "ConfigurationExpressions:Vars:Server": "localhost"
}
```

Both connection strings now use `localhost`. [Variables](variables.md) has the rules.

## Next steps

- [Local settings in secrets.json](secrets-json.md): keep the settings of your own machine out of the project, in a file that an agent may read.
- [Functions](functions.md): add your own function, for example a test environment from the branch name.
- [Containers and CI](containers.md): run the same application in a container.
- [How it works](concepts/how-it-works.md): who answers when a value is read.
