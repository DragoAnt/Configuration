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
dotnet add package DragoAnt.Configuration.Expressions --prerelease
```

`--prerelease` is needed while there is only a beta.

## 3. Write an expression

Replace the content of `appsettings.Development.json`:

```jsonc
{
  "Database": "retail-~{branch}"
}
```

## 4. Add the expressions to the application

Replace the content of `Program.cs`:

<!-- no-run: needs a web host and a git repository -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.AddConfigurationExpressions(o => o.AddExtension<GitExtension>());

var app = builder.Build();
app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
app.Run();
```

Call `AddConfigurationExpressions` after your last configuration source.

## 5. Run it

```sh
dotnet run
```

Open the address that the console shows. The page has this text:

```text
retail-feature/abc-50
```

Stop the application, change the branch with `git checkout -b feature/abc-51`, and start it again. The text is now `retail-feature/abc-51`. The branch is read once, so a running application keeps the old one.

**It works only in development.** `dotnet run` uses the launch profile, which sets the environment `Development`. In every other environment the application does not start with this value. [Environments and modes](environments.md) says why, and how to change it.

## The first secret from 1Password

You need the 1Password app and its command-line tool `op`. [1Password](1password.md) shows how to connect them.

1. In 1Password, open the menu of the password field and choose **Copy Secret Reference**.
2. Use the reference in `appsettings.Development.json`:

    ```jsonc
    {
      "Database": "retail-~{branch}",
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
    builder.AddConfigurationExpressions(o => o
        .AddExtension<GitExtension>()
        .AddExtension<OnePasswordExtension>());

    var app = builder.Build();
    app.MapGet("/", (IConfiguration configuration) => configuration["Database"]);
    app.Run();
    ```

4. Run the application and approve the request of 1Password.

`| conn` makes the password safe for a connection string. Without it, a password with `;` breaks the string. [Formats](formats.md) shows more.

## Write a value once

Two connection strings often have the same server, database and password. Put these values into the section `ConfigurationExpressions:Vars`, and use them with `~{var(...)}`:

```jsonc
{
  "ConfigurationExpressions": {
    "Vars": {
      "Server": "db.contoso.example",
      "Database": "retail-~{branch}",
      "Password": "~{keyring(contoso)}"
    }
  },
  "ConnectionStrings": {
    "Main": "Server=~{var(Server)};Database=~{var(Database) | conn};User ID=app;Password=~{var(Password) | conn}",
    "Reports": "Server=~{var(Server)};Database=~{var(Database) | conn};User ID=app;Password=~{var(Password) | conn};ApplicationIntent=ReadOnly"
  }
}
```

The password comes from the [keyring](keyring.md) of the system, so `Program.cs` needs that extension too:

<!-- no-run: needs a web host, a git repository and an entry in the keyring -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.AddConfigurationExpressions(o => o
    .AddExtension<GitExtension>()
    .AddExtension<KeyringExtension>());

var app = builder.Build();
app.MapGet("/", (IConfiguration configuration) => configuration["ConfigurationExpressions:Vars:Database"]);
app.Run();
```

To use another server on one machine only, run `dotnet user-secrets init` once and add one line to the `secrets.json` of the project:

```jsonc
{
  "ConfigurationExpressions:Vars:Server": "localhost"
}
```

Both connection strings now use `localhost`. [Variables](syntax.md#variables) has the rules.

## Next steps

- [Local settings in secrets.json](secrets-json.md): keep the settings of your own machine out of the project, in a file that an agent may read.
- [Functions](functions.md): add your own function, for example a test environment from the branch name.
- [Containers and CI](containers.md): run the same application in a container.
- [How it works](concepts/how-it-works.md): who answers when a value is read.
