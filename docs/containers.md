# Containers and CI

In a container the environment is usually `Production`, there is no `.git` folder, and nobody can unlock a store. This page shows what to do about each of them.

## Run a container on your machine

In bash or zsh:

```sh
docker run --rm \
  -e DOTNET_ENVIRONMENT=Development \
  -e ConfigurationExpressions__GitBranch="$(git branch --show-current)" \
  -e 'ConnectionStrings__Main=Server=db;Database=retail-~{branch | slug}' \
  contoso-orders
```

In PowerShell, where `\` does not continue a line:

```powershell
$branch = git branch --show-current
docker run --rm -e DOTNET_ENVIRONMENT=Development -e "ConfigurationExpressions__GitBranch=$branch" -e 'ConnectionStrings__Main=Server=db;Database=retail-~{branch | slug}' contoso-orders
```

**Put an expression in single quotes.** Without them the shell reads the brackets, the spaces and the `|`. [Shells](syntax.md#shells) says more.

## Turn the expressions on

An expression is replaced only in a local environment. In a container you have two ways:

| You want | Do |
| --- | --- |
| the container to run as `Development` | set `DOTNET_ENVIRONMENT=Development`; for a web application `ASPNETCORE_ENVIRONMENT` works too |
| to keep the environment | call `o.ExpandEverywhere()` |

`ExpandEverywhere` is a decision in the code. It turns expressions on in production too, so read [Security](concepts/security.md) first. You can make it depend on your own variable:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

// Only for this example: docker run sets it with -e CONTOSO_LOCAL_CONTAINER=1.
Environment.SetEnvironmentVariable("CONTOSO_LOCAL_CONTAINER", "1");

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Production" });
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand}")]);
builder.Configuration.AddExpressions(o =>
{
    o.AddFunc("stand", _ => "abc-50");
    if (Environment.GetEnvironmentVariable("CONTOSO_LOCAL_CONTAINER") == "1")
        o.ExpandEverywhere();
}); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

## Read a secret from a file

Docker and Kubernetes can put a secret into a file, for example below `/run/secrets`. The function `file` reads it:

```yaml
services:
  orders:
    image: contoso-orders
    environment:
      DOTNET_ENVIRONMENT: Development
      ConnectionStrings__Main: 'Server=db;User ID=app;Password=~{file(/run/secrets/db-password) | conn}'
    secrets:
      - db-password

secrets:
  db-password:
    file: ./db-password.txt
```

Add `EnvironmentExtension` in the code. One line break at the end of the file is removed. [Environment](environment.md#file) has the rules for a file.

Keep `db-password.txt` out of git.

## Give the branch

A container has no repository, and CI often checks out a commit without a branch. Then `~{branch}` has no value. Set the key `ConfigurationExpressions:GitBranch`, which is `ConfigurationExpressions__GitBranch` as an environment variable. It wins over the repository, and it needs no repository and no content root. An empty value is ignored.

It is a key like any other, so it can come from every source that is added before the expressions. A standard host reads environment variables. Without a host, call `AddEnvironmentVariables()` first. With another [section name](variables.md#the-section-of-the-package), the key is in that section.

The key is only for the branch and the [ticket](git.md#ticket) in it. `~{worktree}` has no value without a repository, and `~{port(5000)}` gives `5000`.

**A mounted folder of a worktree is different.** Its `.git` is a file with a path on your machine, and the container does not have this path. So `~{branch}`, `~{worktree}` and `~{port(5000)}` are the error "the .git file points to a folder that is not a repository", and `git worktree repair` does not help. Do this:

- For the branch, set `ConfigurationExpressions__GitBranch`.
- For the worktree and the port, put a plain value over the key, for example with `-e Urls=http://localhost:5000`.
- Or, on Linux and macOS, also mount the `.git` folder of the main checkout, with the same path as on your machine: `-v /home/me/retail/.git:/home/me/retail/.git:ro`. Then all three work.

## Environment variables that are not yours

A standard host reads the whole environment, and so does `AddEnvironmentVariables()` without a prefix. In CI this can be a commit message with the text `~{...}`. Such a variable is plain text: every read gives the text as it is, no function runs for it, and it is never an error.

An environment variable is not yours when all of this is true:

- Its name has no `__`, so its key has no section.
- No other source and no preset has the key.
- No expression reads it with `config(...)`, and it does not choose the preset. An expression in another variable that is not yours does not count.

**To have such a variable replaced,** make it yours. With `MY_DB=~{keyring(contoso)}`, do one of these:

- Use a key with a section: `Db__Main` for `Db:Main`.
- Use a prefix: `AddEnvironmentVariables("APP_")` reads `APP_MY_DB` as `MY_DB`.
- Put the key into `appsettings.json` too, for example with an empty value.
- Read it in another value: `~{config(MY_DB)}`.

When such a variable has an expression with a function that the application knows, one entry in the [log](logging.md#entries) with the level `Information` names its key, without its value, and says the same.

Variables from `AddEnvironmentVariables("APP_")` are always yours, because the application chose them. The library finds the prefix in the text of the provider of .NET. With a version of `Microsoft.Extensions.Configuration.EnvironmentVariables` before 6 the text never has it. Then every variable counts as yours, also a commit message with `~{...}`: use version 6 or later.

Code that reads all values, such as `AsEnumerable()` or `GetDebugView()`, gets the text of these variables too, and runs nothing for them.

## CI

- **Tests that do not need the real value:** put a plain value over it. The function does not run. [Testing](testing.md) shows how.
- **An expression that must be replaced:** use `env` or `file` with the secrets of your CI, and give the branch as above.
- **A secret store:** the page of the store says what works without a person: [1Password](1password.md#containers-servers-and-ci), [Vault](vault.md#containers-and-ci), [AWS](aws.md#containers-and-ci), [Azure](azure.md#containers-and-ci).

## What does not work in a container

| Function | Why |
| --- | --- |
| `keyring` | a container usually has no keyring |
| `docker` | the image has no `docker` command, and `localhost` in a container is the container itself |
| `kube` | the image has no `kubectl`; use the values that Kubernetes gives |
| `1pass` | the desktop app is not there; use a service account |
