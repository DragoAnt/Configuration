# Stores

Each section has the setup, the first value and the errors of one store. The setup steps that need a password are for the user, not for an agent.

What is the same for all of them:

- **No value** means that the store answered and has no such entry. `??` replaces it. **A failure** means that the store did not answer or refused. `??` does not replace it, unless the extension has `FallbackOnFailure = true`.
- **The store cannot be used on this machine** is a failure with the code `store-unavailable`: `op`, `docker`, `kubectl` or `secret-tool` is not installed, the system has no keyring, no keyring service runs on Linux, there is no Vault token, or nobody is logged in to AWS or Azure. A locked store is `function-stopped`.
- A result stays as long as the configuration lives, in an application until it ends. A failure is tried again after the timeout: 30 seconds, or `FunctionTimeout` of the extension.
- A command such as `op` must be in `PATH`. After an installation, restart the terminal and the IDE. A `.cmd` or `.bat` file is not started.
- Errors and logs never have the value.

All extensions are added in the same way. This program has every store of the first package:

<!-- no-run: needs the stores -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<OnePasswordExtension>(op =>
    {
        op.Account = "contoso.1password.com"; // only when you have several accounts
        op.FunctionTimeout = TimeSpan.FromMinutes(1);
    })
    .AddExtension<KeyringExtension>()
    .AddExtension<VaultExtension>(vault => vault.Address = "https://vault.contoso.com:8200")
    .AddExtension<DockerExtension>()
    .AddExtension<KubernetesExtension>()
    .AddExtension<EnvironmentExtension>()
    .AddExtension<GitExtension>()); // must be last: values added below are not replaced

var host = builder.Build();
builder.Configuration.VerifyExpressions();

host.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read. In a web application, write `app.Configuration.VerifyExpressions();`.

## 1Password

**Setup.** The user needs the 1Password app and its command-line tool `op`: `winget install 1password-cli` on Windows, `brew install 1password-cli` on macOS. In the app, turn on **Settings > Developer > Integrate with 1Password CLI**. Check it with `op vault list`. It shows names, not secrets.

**First value.** In the app, open the menu of the field and choose **Copy Secret Reference**.

```jsonc
{
  "Main": "Server=db;Password=~{1pass(op://dev/retail/password) | conn}",
  "Old": "~{1pass('op://dev/Retail, old/password')}" // a comma needs quotes
}
```

| Error | Do |
| --- | --- |
| the command 'op' is not found | install it, then restart the terminal and the IDE |
| the reference does not start with op:// | use **Copy Secret Reference** |
| 1Password did not give the value | the user unlocks 1Password and checks the reference in their own terminal |
| took longer than 30 s | the user looks for the window of 1Password, or set a longer `FunctionTimeout` |

A missing entry is a failure too, never no value, because `op` does not tell the two apart for the package. The tests use a stand-in for `op`, not a real account.

More: [Secrets from 1Password](https://dragoant.github.io/Configuration/1password/).

## Keyring

It reads the Windows Credential Manager, the macOS Keychain or the Linux Secret Service.

**Setup.** The user stores the login and the password one time. Each command asks for the password:

| System | Store it |
| --- | --- |
| Windows | `cmdkey /generic:my-db /user:app /pass` |
| macOS | `security add-generic-password -s my-db -a app -w` |
| Linux | `secret-tool store --label=my-db service my-db username app` |

`app` is the login, which `~{keyring-user(my-db)}` reads. When only the password is read, it can be any text.

Linux needs the command `secret-tool`: the package `libsecret-tools` on Debian and Ubuntu, `libsecret` on Fedora and Alpine.

**First value.** The argument is the name of the entry.

```jsonc
{ "Main": "Server=db;User Id=~{keyring-user(my-db) | conn}; Password=~{keyring(my-db) | conn}" }
```

A missing entry is no value for `keyring` and for `keyring-user`, so `??` works for both. An entry without a login is an error of `keyring-user`, and `??` replaces it only with `FallbackOnFailure = true`.

**Two arguments**, `~{keyring(contoso, Robin Poe)}`, are the service and the user. Use them when one service has several users, or when the Python tool keyring made the entry: `keyring set contoso "Robin Poe"`. With one argument and several users, Linux gives any one of the entries.

| Error | Do |
| --- | --- |
| has no value | the name, or the service or the user, is different: look at the entry, or the user adds it; for `keyring-user` the error has the command |
| it has 3 arguments | write one or two; quote a name that has a comma |
| the entry has no login | the user runs the command in the error, see `no-login` in `errors.md` |
| entries with different logins (Linux) | the user removes the ones that are not used, see `several-logins` in `errors.md` |
| the keyring is locked (Linux) | the user unlocks it, for example with Passwords and Keys |
| the keychain did not give the entry (macOS) | the user runs `security unlock-keychain` and allows the access |
| the command 'secret-tool' is not found | install its package |
| no keyring service runs in this session (Linux) | a server or CI has no desktop session: use `file` or `env` there |

More: [Keyring](https://dragoant.github.io/Configuration/keyring/).

## Vault and OpenBao

It reads the key-value engine of version 2.

**Setup.** The address is `Address` or the variable `VAULT_ADDR`. The token is the variable `VAULT_TOKEN`, or the file that `vault login` writes. The variable wins. `Mount` is `secret` by default, and `Namespace` is for a server that has namespaces.

**First value.** The path has no mount and no `/` at the start.

```jsonc
{ "Main": "Server=db;Password=~{vault(app/db, password) | conn}" }
```

| Error | Do |
| --- | --- |
| has no value | the secret or the field does not exist, the field is `null`, or the newest version is deleted; or the mount has version 1, which looks the same: `vault secrets list -detailed` shows the version |
| there is no Vault token | the user runs `vault login`, or `bao login` for OpenBao |
| refused the token with the status 403 | an old `VAULT_TOKEN` wins over a new login: remove it; or the login may not read the path |
| status 404, but not that the secret is missing | correct `Address`, `Mount` or `Namespace` |
| not from a key-value engine of version 2 | correct `Address` or `Mount`: something else answers there |
| the Vault server cannot be reached | check the address, the network and the certificate |
| the answer of the Vault server is larger than 4 MB | check the address; a secret must have only small values |

More: [Vault](https://dragoant.github.io/Configuration/vault/).

## Docker

It gives the port of the host that leads to a TCP port of a running container, for a container with a random port.

**Setup.** `docker` is in `PATH`, and the container is started with a published port, for example `docker run --name contoso-db -p 5432 ...`.

```jsonc
{ "Main": "Host=localhost;Port=~{docker(contoso-db, 5432)}" }
```

| Error | Do |
| --- | --- |
| docker shows no IPv4 host port for this container and port | start Docker and the container, and publish the port; `docker ps` shows both |
| the container name is not valid, the port is not a number | correct the argument |
| the command 'docker' is not found | install it, then restart the terminal and the IDE |

The port stays until the process ends. After a new start of the container, restart the application. More: [Docker](https://dragoant.github.io/Configuration/docker/).

## Kubernetes

It reads the current context of `kubectl` and its namespace. It does not call the cluster, and it does not read secrets of the cluster.

```jsonc
{ "Api": "http://api.~{kube(namespace)}.svc.cluster.local" }
```

A context without a namespace gives `default`. The other argument is `~{kube(context)}`.

| Error | Do |
| --- | --- |
| kubectl shows no current context | the user chooses one with `kubectl config use-context`, or corrects `KUBECONFIG` |
| kube does not know this argument | write `namespace` or `context` |
| the command 'kubectl' is not found | install it, then restart the terminal and the IDE |

More: [Kubernetes](https://dragoant.github.io/Configuration/kubernetes/).

## AWS

**Setup.** Add the package `DragoAnt.Configuration.Expressions.Aws`. The user logs in with the AWS CLI: `aws login --profile contoso-dev` (AWS CLI 2.32 or newer), or `aws sso login --profile contoso-dev` with IAM Identity Center.

<!-- no-run: needs an account of AWS -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddExpressions(o => o
    .AddExtension<AwsExtension>(aws =>
    {
        aws.Profile = "contoso-dev";
        aws.Region = "eu-west-1"; // without it the region of the profile counts
    })); // must be last

var host = builder.Build();
builder.Configuration.VerifyExpressions();

host.Run();
```

```jsonc
{
  "Whole": "~{aws-secret(contoso/token)}",
  "Field": "Server=db;Password=~{aws-secret(contoso/db, password) | conn}", // a field of a JSON secret
  "Parameter": "~{aws-param(/contoso/db/password)}" // Parameter Store, decrypted
}
```

| Error | Do |
| --- | --- |
| has no value | the secret, the field or the parameter does not exist in this account and region, or the field is `null` |
| no login was found | the user runs `aws login` or `aws sso login`; check the name in `Profile` |
| the call of AWS failed with ... | the login is expired or refused, or the region is missing: the user logs in again; check `Profile` and `Region` |
| the secret is not a JSON object | write `~{aws-secret(name)}` for the whole secret |
| the secret is binary | store it as a text |

`ServiceUrl` is only for a test container. The tests use a container that acts like AWS, not a real account. More: [AWS](https://dragoant.github.io/Configuration/aws/).

## Azure Key Vault

**Setup.** Add the package `DragoAnt.Configuration.Expressions.Azure`. The user logs in with `az login`. Without a setting, these logins are asked in this order: Azure CLI, Azure Developer CLI, Visual Studio, Azure PowerShell.

<!-- no-run: needs an account of Azure -->
```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<AzureExtension>()); // must be last

var host = builder.Build();
builder.Configuration.VerifyExpressions();

host.Run();
```

**First value.** The first argument is the name of the vault or its https address.

```jsonc
{ "Main": "Server=db;Password=~{azure-secret(contoso-dev, db-password) | conn}" }
```

| Error | Do |
| --- | --- |
| has no value | the secret does not exist in this vault |
| no login was found, the login was refused | the user runs `az login` |
| status 403: no access, or the secret is disabled | the account needs the right to read secrets, or the secret must be enabled |
| the secret is deleted | the owner of the vault can recover it |
| the vault cannot be reached | check the name of the vault and the network |

For another login set `Credential`. The tests use a container that acts like Key Vault, not a real account. More: [Azure](https://dragoant.github.io/Configuration/azure/).

## Environment variables and files

No setup. `~{env(NAME)}` reads a variable of the process, `~{file(path)}` a text file. `~{user}` and `~{machine}` give the two names.

```jsonc
{
  "Main": "Server=db;User ID=~{user | conn};Password=~{file(keys/db.txt) | conn}",
  "Stand": "~{env(STAND) ?? dev}"
}
```

| Error | Do |
| --- | --- |
| has no value | the variable or the file does not exist; an IDE that was open before does not see a new variable |
| the content root is not set | call `AddExpressions` without an `ExpressionMode`, or use an absolute path |
| the path is a folder, the file is larger than 1 MB, the file is not text | correct the path or save the file as UTF-8 |
| its path is wrong or cannot be reached | correct the path; for a network path check the server and the share |

Keep a file with a password out of the repository. More: [Environment](https://dragoant.github.io/Configuration/environment/).

## Git

No setup. The repository is found from the content root upwards.

```jsonc
{
  "Main": "Server=db;Database=retail-~{branch ?? main | slug}",
  "Stand": "retail-~{ticket ?? dev | lower}",
  "Queue": "orders-~{worktree ?? main}",
  "Url": "http://localhost:~{port(5000)}"
}
```

- `~{ticket}` is the id of the task in the branch: `feature/ABC-50-login` gives `ABC-50`. Set the projects of the team, `git.TicketProjects = ["ABC"]`. Without them it is the error `ticket-settings`, and `??` does not hide it. For `123-login` or `#123` set `git.TicketStyles = TicketStyle.Number`, for `fix(#123)` `TicketStyle.Scope`, which finds `feat(ABC-50)` only with `ABC` in `TicketProjects`, for anything else `git.TicketPattern = "task_(?<ticket>[0-9]+)"`.
- Do not set `git.TicketFromCommit = true` without being asked: after a merge or on a shared branch the last commit can belong to another ticket.
- `~{worktree}` has no value in the main checkout. `~{port(5000)}` gives 5000 there, and another port in each worktree, always the same one for the same name.
- The key `ConfigurationExpressions:GitBranch` wins over the repository. Use it in a container or in CI, where there is no branch, as the variable `ConfigurationExpressions__GitBranch`. Without a host, add the environment variables as a source before the expressions.
- The branch is read once. After a change of the branch, restart the application.

| Error | Do |
| --- | --- |
| has no value | there is no branch (detached `HEAD`) or no repository: write `??` or set the key |
| the content root is not set | call `AddExpressions` without an `ExpressionMode`, or set `o.ContentRoot` to the folder of the project |
| the .git file points to a folder that is not a repository | `git worktree repair` in the main checkout |

More: [Git](https://dragoant.github.io/Configuration/git/).
