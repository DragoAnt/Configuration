# DragoAnt.Configuration.Expressions.Azure

Write `~{azure-secret(vault, name)}` in a value of `appsettings.json`, and .NET configuration replaces it with the secret from Azure Key Vault when the value is read. It uses the login of the Azure CLI, the Azure Developer CLI, Visual Studio or Azure PowerShell.

[Documentation](https://dragoant.github.io/Configuration/azure/) · [Release notes](https://github.com/DragoAnt/Configuration/releases) · [Issues](https://github.com/DragoAnt/Configuration/issues)

## Use it

```sh
dotnet add package DragoAnt.Configuration.Expressions.Azure --prerelease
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

In a web application or a worker, call `builder.AddConfigurationExpressions(o => o.AddExtension<AzureExtension>())` after the last configuration source.

A test needs no Azure account. A plain value from a later source replaces the expression, and the vault is not called:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Password", "~{azure-secret(contoso-dev, db-password)}")])
    .AddExpressions(ExpressionMode.Expand, o => o.AddExtension<AzureExtension>())
    .AddInMemoryCollection([new("Password", "test-password")])
    .Build();

Console.WriteLine(configuration["Password"]);
// test-password
```

## Good to know

- **The vault.** Write its name, `contoso-dev`, or its full address, `https://contoso-dev.vault.azure.net`.
- **The version.** You always get the newest version of the secret.
- **Settings.** `Credential` chooses the login. [Settings](https://dragoant.github.io/Configuration/azure/#settings)
- **Environments.** On a host, expressions are replaced only in `Development`. [Environments](https://dragoant.github.io/Configuration/environments/)

License: MIT.
