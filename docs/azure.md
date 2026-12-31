# Azure Key Vault

The settings file has the name of a secret, and Key Vault has the password:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{azure-secret(contoso-dev, db-password) | conn}"
  }
}
```

## What you need

- The package `DragoAnt.Configuration.Expressions.Azure`.
- A key vault, and an account that may read its secrets.

```sh
dotnet add package DragoAnt.Configuration.Expressions.Azure
```

## Install

Install the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), or use one of the other tools below.

## Log in

```sh
az login
```

The library asks these tools for a login, in this order, and takes the first that has one:

1. Azure CLI
2. Azure Developer CLI
3. Visual Studio
4. Azure PowerShell

This library is not yet tested with a real account of Azure. The tests use a container and a small server that answers like Key Vault.

## Store a value

```sh
az keyvault secret set --vault-name contoso-dev --name db-password --value abc-50
```

The shell keeps this command in its history. Use the Azure portal for a real password.

## The first value

<!-- no-run: needs a web host and an Azure account -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<AzureExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

## azure-secret

`~{azure-secret(contoso-dev, db-password)}` is the newest version of the secret `db-password` in the vault `contoso-dev`.

- The first argument is the name of the vault or its full address: `~{azure-secret(https://contoso-dev.vault.azure.net, db-password)}`. Use the address for a cloud with another domain.
- A name of a secret has 1 to 127 letters, digits and `-`.
- A secret that does not exist has no value, so `??` works.
- An empty secret is a value.
- A deleted secret that can be recovered is an error.
- A 404 that does not come from Key Vault is an error, for example from a proxy or a wrong address.

## Settings

`Credential` chooses the login. Use it when several tools have a login and the first one is wrong. This asks only the Azure CLI:

<!-- no-run: needs a web host and an Azure account -->
```csharp
using Azure.Identity;
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<AzureExtension>(azure => azure.Credential = new AzureCliCredential())); // must be last

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.Run();
```

The setting is used at the first call. A later change does nothing.

## Errors

| You see | Do |
| --- | --- |
| no login was found | run `az login`; the id is [`store-unavailable`](errors.md#store-unavailable) |
| the login was refused | run `az login` again, with the right account |
| status 403: no access, or the secret is disabled | ask for the right to read secrets, or enable the secret |
| the secret is deleted | run `az keyvault secret recover --vault-name contoso-dev --name db-password` |
| the vault cannot be reached | check the name of the vault and the network |
| the vault is not a name and not an https address | write `contoso-dev` or `https://contoso-dev.vault.azure.net` |
| Key Vault does not allow this name of a secret | use 1 to 127 letters, digits and `-` |
| the vault answered with another status, or the call of the vault failed with the name of a type | check the name of the vault and the network, and try again |
| the vault gave an answer without a value | check the name or the address of the vault: something else may answer there |
| took longer than 30 s | check the network and the login, or set a longer [`FunctionTimeout`](functions.md#timeout) |

`??` hides an error only with [`FallbackOnFailure`](functions.md#fallbacks). A server error is tried one more time.

## Containers and CI

The four tools are usually not in a container. Set `Credential` to another class of [Azure.Identity](https://learn.microsoft.com/dotnet/api/overview/azure/identity-readme), for example `EnvironmentCredential` or `ManagedIdentityCredential`, and [turn the expressions on](containers.md#turn-the-expressions-on). This was not tested.

## Limits

- **A deleted secret can look missing.** To see that a secret is deleted, the login needs the right to see deleted secrets. Without it you get "has no value", or the text after `??`.
- An older version of a secret cannot be chosen.
- Only secrets, not keys or certificates.
- A value is read once and stays as long as the configuration lives, in an application until it ends.
