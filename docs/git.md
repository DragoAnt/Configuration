# Git

`GitExtension` reads the branch and the worktree of the repository that has your project:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

// A small repository, so that the program runs anywhere.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/abc-50\n");

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Database", "Server=db;Database=~{branch | conn}"),
        new("Queue", "orders-~{worktree ?? main}"),
        new("Urls", "http://localhost:~{port(5000)}"),
    ])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.ContentRoot = project;
        o.AddExtension<GitExtension>();
    })
    .Build();

Console.WriteLine(configuration["Database"]);
// Server=db;Database=feature/abc-50
Console.WriteLine(configuration["Queue"]);
// orders-main
Console.WriteLine(configuration["Urls"]);
// http://localhost:5000
```

On a host you do not set `o.ContentRoot`: the host knows it.

The repository is searched from the [content root](environments.md#content-root) upwards, as git does. A worktree and a submodule work too. The files are read directly, and the command `git` is needed only for a repository in the reftable format.

**The folders above the project must be trusted.** Whoever can create a `.git` folder in one of them, for example in `C:\` or `/tmp`, chooses the branch when your project has no repository. Git itself refuses the repository of another user, the library does not. When you expect no repository, give the branch with the variable `DA_EXPRESSIONS_GIT_BRANCH`.

The branch and the worktree are read once. When you switch the branch, restart the application.

The log shows the results of these functions, see [Logging](logging.md#results).

## branch

`~{branch}` is the current branch, for example `feature/abc-50`. A branch without a commit works too.

It has no value when:

- `HEAD` is detached, as after `git checkout --detach` or in many CI jobs,
- there is no repository.

Then give a fallback, `~{branch ?? main}`, or set the variable `DA_EXPRESSIONS_GIT_BRANCH`. The variable wins over the repository, see [Containers and CI](containers.md#give-the-branch).

A branch often has a `/`. When a name must not have one, write a [function](#context) that changes it.

## worktree

`~{worktree}` is the name of the worktree. In the main checkout, in a submodule and without a repository it has no value: `~{worktree ?? main}`.

Git names a worktree after the last folder of its path. When that name is used, git adds a number: a second worktree with the folder `abc-50` is `abc-501`. A worktree that you move later keeps its name.

## port

`~{port(5000)}` gives each worktree another port, so that two of them can run at the same time:

| Checkout | `~{port(5000)}` | `~{port(5001)}` |
| --- | --- | --- |
| the main one, or no repository | 5000 | 5001 |
| worktree `retail` | 6700 | 6701 |
| worktree `abc-50` | 8830 | 8831 |

The port is the base plus 10 times a number from 1 to 500. The number comes from the name of the worktree, so it is always the same.

- Use bases that differ in the last digit: 5000, 5001, 5002.
- Two worktrees can get the same ports. For two of them the chance is 1 of 500. Rename one worktree then.
- A base up to 60535 works in every worktree. A port above 65535 is an error.

**For the address of a web application** put it into a settings file, and remove `applicationUrl` from `launchSettings.json`. The tests of this library do not start a server with it.

```jsonc
{
  "Urls": "http://localhost:~{port(5000)}"
}
```

## Context

Your own function in the Git extension gets a context with the branch:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

// A small repository, so that the program runs anywhere.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/abc-50\n");

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection([new("Database", "retail-~{ticket ?? dev}")])
    .AddExpressions(ExpressionMode.Expand, o =>
    {
        o.ContentRoot = project;
        o.AddExtension<GitExtension>(git => git
            .AddFunc("ticket", ctx => ctx.Branch.StartsWith("feature/", StringComparison.Ordinal)
                ? ctx.Branch["feature/".Length..]
                : null));
    })
    .Build();

Console.WriteLine(configuration["Database"]);
// retail-abc-50
```

| Member | What it is |
| --- | --- |
| `ctx.Branch` | the branch; without one the function ends with no value, so you need no check for `null` |
| `ctx.Expression` | the [context of the engine](functions.md#context), with the content root and `RunCommand` |

## Errors

| You see | Do |
| --- | --- |
| the content root is not set, or is not an existing folder | set `o.ContentRoot`, or add the expressions on the host builder |
| the .git file points to a folder that is not a repository | run `git worktree repair` in the main checkout, or `git submodule update --init` for a submodule |
| the HEAD file has a wrong format, the .git file has a wrong format | run `git status` in the folder of the project and repair the repository |
| a file of the repository cannot be read | give this user the right to read the `.git` folder |
| git cannot read the repository, which uses the reftable format | install git 2.45 or later |
| the base is not a port number | write a whole number: `~{port(5000)}` |

`??` does not hide these errors.
