# Vault and OpenBao

`~{vault(app/db, password)}` reads the field `password` of the secret `app/db`:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{vault(app/db, password) | conn}"
  }
}
```

The path has no mount and no `/` at the start or the end.

## What you need

- A Vault or OpenBao server with a key-value engine of **version 2**.
- A token that may read the secret.

The library calls the server itself. You need the command, `vault` or `bao`, only to log in.

## Install

Install the command for [Vault](https://developer.hashicorp.com/vault/install) or [OpenBao](https://openbao.org/docs/install/). The library was tested with a server of OpenBao 2.7.4, not with a server of Vault.

**The command of OpenBao is `bao`.** Write `bao` in place of `vault` in every command on this page, for example `bao login`. The names `VAULT_ADDR`, `VAULT_TOKEN` and `.vault-token` stay. The library does not read `BAO_ADDR` and `BAO_TOKEN`.

## Log in

In bash or zsh:

```sh
export VAULT_ADDR=https://vault.contoso.example:8200
vault login
```

In PowerShell:

```powershell
$env:VAULT_ADDR = 'https://vault.contoso.example:8200'
vault login
```

`vault login` writes the token to the file `.vault-token` in your home folder. The library takes the token from the first of these:

1. The variable `VAULT_TOKEN`.
2. The file `.vault-token` in the folder of the variable `HOME`, or in your home folder when `HOME` is not set.

**An old `VAULT_TOKEN` wins over a new `vault login`.** Remove the variable when the server refuses the token.

## Store a value

```sh
vault kv put -mount=secret app/db password=abc-50
```

The shell keeps this command in its history. Use the web page of the server for a real password.

## The first value

<!-- no-run: needs a web host and a Vault server -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<VaultExtension>(vault => vault.Address = "https://vault.contoso.example:8200")); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

| Setting | What it is | Default |
| --- | --- | --- |
| `Address` | the address of the server | the variable `VAULT_ADDR` |
| `Mount` | the path of the key-value engine | `secret` |
| `Namespace` | the namespace of the secrets, for a server that has them | none; the variable `VAULT_NAMESPACE` is not read |

- The newest version of the secret is read.
- A field that is not a text comes as JSON: `5432`, `true`.
- A secret, a deleted version or a field that does not exist has no value, so `??` works. A field that is `null` has no value too.
- Every other problem is an error, and `??` hides it only with [`FallbackOnFailure`](functions.md#fallbacks).

## Errors

| You see | Do |
| --- | --- |
| there is no Vault token | run `vault login`, or set `VAULT_TOKEN`; the id is [`store-unavailable`](errors.md#store-unavailable) |
| the server refused the token with the status 403 | correct or remove `VAULT_TOKEN`, log in again, check `Namespace`, and check that you may read the path |
| the status 404, but not that the secret is missing | check `Address`, `Mount` and `Namespace` |
| the address is not set, or is not an http or https address | set `Address` or `VAULT_ADDR`, with `https://` at the start |
| the server cannot be reached | check the address, the network and the certificate of the server |
| the server answered with a redirect | set the address of the server that has the secrets; the token is not sent to another address |
| the answer is not from a key-value engine of version 2 | check `Address` and `Mount`; `vault secrets list -detailed` shows the version |
| the answer is larger than 4 MB | check the address, and store only small values in the secret |
| the server answered with another status | check the server with `vault status`, and check `Address` and `Mount` |
| the path has an empty part, '.' or '..' | write it like `app/db` |
| the mount has an empty part, '.' or '..' | write `Mount` like `secret` or `team/kv` |
| the namespace or the token has a character that is not allowed | correct `Namespace`; log in again, or correct `VAULT_TOKEN` |
| the file `.vault-token` was not read, because HOME is not set to an absolute path | correct `HOME`, or set `VAULT_TOKEN` |
| the file `.vault-token` cannot be read | give this user the right to read it, or set `VAULT_TOKEN` |

## Containers and CI

Give `VAULT_ADDR` and `VAULT_TOKEN` as variables, and [turn the expressions on](containers.md#turn-the-expressions-on). The library does not log in with a role or a certificate: another tool must get the token.

## Limits

- **A mount of version 1 looks like a missing secret.** The server answers that there is nothing, so you get "has no value", or the text after `??`. Check the version with `vault secrets list -detailed`.
- Only the key-value engine is supported, not other engines of Vault.
- An older version of a secret cannot be chosen.
- The largest answer of the server is 4 MB. A larger one is an error.
