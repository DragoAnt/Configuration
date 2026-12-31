# DragoAnt.Configuration.Expressions.Azure

Write `~{azure-secret(vault, name)}` in a value of `secrets.json` or `appsettings.Development.json`, and .NET configuration replaces it with the secret from Azure Key Vault when the value is read. It uses the login of the Azure CLI, the Azure Developer CLI, Visual Studio or Azure PowerShell.

[Documentation](https://dragoant.github.io/Configuration/azure/) · [Release notes](https://github.com/DragoAnt/Configuration/releases) · [Issues](https://github.com/DragoAnt/Configuration/issues)

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions.Azure
az login
```

`appsettings.Development.json`:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;Password=~{azure-secret(contoso-dev, db-password) | conn}"
  }
}
```

`Program.cs`. `CreateBuilder` has already added the settings files, the user secrets and the environment variables, so only the last call is left:

<!-- no-run: needs an account of Azure -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<AzureExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. In a worker, write `builder.Configuration.VerifyExpressions()` after `Build()`.

A test needs no Azure account. A plain value from a later source wins over the expression, and the vault is not called:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Password", "~{azure-secret(contoso-dev, db-password)}")]);
builder.Configuration.AddExpressions(o => o.AddExtension<AzureExtension>()); // must be last

// added later on purpose: the plain value of the test wins
builder.Configuration.AddInMemoryCollection([new("Password", "test-password")]);

Console.WriteLine(builder.Configuration["Password"]);
// test-password
```

## Good to know

- **The vault.** Write its name, `contoso-dev`, or its full address, `https://contoso-dev.vault.azure.net`.
- **The version.** You always get the newest version of the secret.
- **Settings.** `Credential` chooses the login. [Settings](https://dragoant.github.io/Configuration/azure/#settings)
- **Environments.** Expressions are replaced only in `Development`. [Environments](https://dragoant.github.io/Configuration/environments/)

License: MIT.
