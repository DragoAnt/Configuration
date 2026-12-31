# Git

`GitExtension` reads the branch, the ticket and the worktree of the repository that has your project:

```csharp
using DragoAnt.Configuration.Expressions;

// A small repository, so that the program runs anywhere.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/abc-50\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Database", "Server=db;Database=retail-~{branch | slug}"),
    new("Queue", "orders-~{worktree ?? main}"),
    new("Urls", "http://localhost:~{port(5000)}"),
]);
builder.Configuration.AddExpressions(o =>
{
    o.ContentRoot = project;
    o.AddExtension<GitExtension>();
}); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Database"]);
// Server=db;Database=retail-feature-abc-50
Console.WriteLine(builder.Configuration["Queue"]);
// orders-main
Console.WriteLine(builder.Configuration["Urls"]);
// http://localhost:5000
```

In your application, leave `o.ContentRoot` out: `AddExpressions` finds the folder of the project, with and without a host. Only when you pass an [`ExpressionMode`](builder.md#choose-the-mode-yourself), set it yourself. The examples on this page set it only because their repository is in another folder.

The repository is searched from the [content root](environments.md#content-root) upwards, as git does. A worktree and a submodule work too. When the path has a symbolic link or a junction, the real folder counts first, also as in git. A drive made with `subst` is not followed, and on .NET Framework no link is: a repository above the real folder is then not found. The files are read directly, and the command `git` is needed only for a repository in the reftable format and for a [ticket from the last commit](#ticket-from-the-last-commit).

**The folders above the project must be trusted.** Whoever can create a `.git` folder in one of them, for example in `C:\` or `/tmp`, chooses the branch when your project has no repository. Git itself refuses the repository of another user, the library does not. When you expect no repository, give the branch with the key `ConfigurationExpressions:GitBranch`.

The branch and the worktree are read once. When you switch the branch, restart the application.

The log shows the results of these functions, see [Logging](logging.md#results).

## branch

`~{branch}` is the current branch, for example `feature/abc-50`. A branch without a commit works too.

It has no value when:

- `HEAD` is detached, as after `git checkout --detach` or in many CI jobs,
- there is no repository.

Then give a fallback, `~{branch ?? main}`, or set the key `ConfigurationExpressions:GitBranch`, for example with the variable `ConfigurationExpressions__GitBranch`. The key wins over the repository, see [Containers and CI](containers.md#give-the-branch).

A branch often has a `/`. When a name must not have one, use the format [`slug`](formats.md#the-formats): `~{branch | slug}` gives `feature-abc-50`. For another rule, write a [function](#context).

## Ticket

`~{ticket}` is the id of the task in the name of the branch, as it is written there. For lower case, use a [format](formats.md):

```csharp
using DragoAnt.Configuration.Expressions;

// A small repository, so that the program runs anywhere.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/ABC-50-login\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Id", "~{ticket}"), new("Database", "retail-~{ticket ?? dev | lower}")]);
builder.Configuration.AddExpressions(o =>
{
    o.ContentRoot = project;
    o.AddExtension<GitExtension>(git => git.TicketProjects = ["ABC", "OPS"]);
}); // must be last

Console.WriteLine(builder.Configuration["Id"]);
// ABC-50
Console.WriteLine(builder.Configuration["Database"]);
// retail-abc-50
```

It has no value when the name has no ticket, and in the same cases as [`~{branch}`](#branch). The key `ConfigurationExpressions:GitBranch` works too.

| Setting | What it does |
| --- | --- |
| `TicketStyles` | how your team writes an id: `Key` (the default), `Number` or `Scope` |
| `TicketProjects` | the projects whose keys are tickets, in any letter case; `Key` needs at least one |
| `TicketPattern` | [your own regular expression](#ticket-pattern) in place of the two above |
| `TicketFromCommit` | also reads the [last commit](#ticket-from-the-last-commit); off by default |

**Set `TicketProjects`.** Without it `~{ticket}` is an [error](errors.md#ticket-settings), because `release/beta-1` would have the ticket `beta-1`. `??` does not hide it. `Number`, `Scope` and `TicketPattern` work without it, but then `Scope` finds only numbers.

`TicketStyle.Key`, for Jira, YouTrack and Linear. The id is at the start of the name or after a `/`, and no letter or digit follows it:

| Branch | `~{ticket}` |
| --- | --- |
| `ABC-50`, `feature/ABC-50`, `feature/ABC-50-login`, `feature/ABC-50_x` | `ABC-50` |
| `feature/abc-50` | `abc-50` |
| `feature/ABC-50abc`, `feature/my-ABC-50`, `main` | no value |
| `fix/utf-8`, `release/beta-1` | no value |

`TicketStyle.Number`, for GitHub and GitLab. The number is in the same places, with `#` or `gh-` before it, or with `-` and a letter after it:

| Branch | `~{ticket}` |
| --- | --- |
| `123-login`, `feature/123-login`, `#123`, `gh-123` | `123` |
| `feature/123`, `release/1.2`, `release/2026-12`, `main` | no value |

`TicketStyle.Scope`, for Conventional Commits. The id is a number in the brackets, or a key of one of the `TicketProjects`:

| Branch or commit | `~{ticket}` |
| --- | --- |
| `fix(#123)`, `fix(123)` | `123` |
| `feat(ABC-50)`, `feat(ABC-50): add the login` | `ABC-50`, and no value without the project `ABC` |
| `fix(utf-8)`, `feat(login): add the page` | no value |

Several styles are allowed: `git.TicketStyles = TicketStyle.Key | TicketStyle.Number`. The first one in the order `Key`, `Number`, `Scope` wins, not the first one in the name.

### Ticket pattern

`TicketPattern` is for a team that writes the id in another way. The id is what the group `ticket` finds:

```text
o.AddExtension<GitExtension>(git => git.TicketPattern = "task_(?<ticket>[0-9]+)")
```

- The branch `task_50_login` gives `50`. `TicketStyles` and `TicketProjects` do not count then.
- The pattern can match anywhere in the name. Upper and lower case are different, unless it starts with `(?i)`.
- A pattern without this group is an [error](errors.md#ticket-settings) when you add the extension.
- A match that takes longer than 1 second is an error.

### Ticket from the last commit

With `git.TicketFromCommit = true`, the subject of the last commit is read when the branch has no ticket. The rules are the same, but the id must be at the start of the subject. Only [`TicketPattern`](#ticket-pattern) can match anywhere in it:

| Style | Subject | `~{ticket}` |
| --- | --- | --- |
| `Key` | `ABC-50 Add the login`, `ABC-50: add the login`, `[ABC-50] Add the login` | `ABC-50` |
| `Number` | `#123 Add the login`, `gh-123: add the login` | `123` |
| `Scope` | `feat(ABC-50): add the login` | `ABC-50` |
| any | `Merge branch 'feature/ABC-50'`, `Add the login (#123)` | no value |

**The last commit can belong to another ticket.** This happens after a merge, and on a branch that several people use, such as `main`. Your application then uses the database of that ticket, and no error tells you. So use it only when each branch has the commits of one ticket.

- It runs `git log`, so the command `git` must be installed, and the content root must be set.
- The commit is read once, as the branch. After a new commit, restart the application.
- Your git settings for signatures and encodings do not change the result. Neither does a variable such as `GIT_DIR`, which git sets for a hook.
- A repository without a commit has no value. When git refuses to read it, for example because it belongs to another user, it is an error.
- On a detached `HEAD` the commit is not read: there is no value.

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

Your own function in the Git extension gets a context with the branch and the ticket:

```csharp
using DragoAnt.Configuration.Expressions;

// A small repository, so that the program runs anywhere.
var project = Directory.CreateTempSubdirectory("contoso-").FullName;
Directory.CreateDirectory(Path.Combine(project, ".git"));
File.WriteAllText(Path.Combine(project, ".git", "HEAD"), "ref: refs/heads/feature/ABC-50-login\n");

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection([new("Database", "retail-~{stand ?? dev}")]);
builder.Configuration.AddExpressions(o =>
{
    o.ContentRoot = project;
    o.AddExtension<GitExtension>(git =>
    {
        git.TicketProjects = ["ABC"];
        git.AddFunc("stand", ctx => ctx.Ticket is { } id ? $"feature-{id.ToLowerInvariant()}" : null);
    });
}); // must be last

Console.WriteLine(builder.Configuration["Database"]);
// retail-feature-abc-50
```

| Member | What it is |
| --- | --- |
| `ctx.Branch` | the [branch](#branch), or `null` when there is none |
| `ctx.Ticket` | the [ticket](#ticket), or `null` when there is no ticket or no branch |
| `ctx.Worktree` | the name of the [worktree](#worktree), or `null` in the main checkout and without a repository |
| all others | the members of the [context of the engine](functions.md#context), such as the content root and `RunCommand` |

## Errors

| You see | Do |
| --- | --- |
| the content root is not set | set `o.ContentRoot` to the folder of the project, or call `AddExpressions` without a mode, which finds it |
| the content root is not an existing folder | correct `o.ContentRoot`, or the content root of the host |
| the .git file points to a folder that is not a repository | run `git worktree repair` in the main checkout, or `git submodule update --init` for a submodule |
| the HEAD file has a wrong format, the .git file has a wrong format | run `git status` in the folder of the project and repair the repository |
| a file of the repository cannot be read | give this user the right to read the `.git` folder |
| git cannot read the repository, which uses the reftable format | install git 2.45 or later |
| git cannot read the last commit | run `git log -1` in the folder of the project: it prints the reason |
| the base is not a port number | write a whole number: `~{port(5000)}` |
| the match of TicketPattern took longer than 1 s | write a simpler pattern, without a repetition inside a repetition such as `(a+)+` |
| TicketProjects of the git extension is empty | set [`git.TicketProjects = ["ABC"]`](#ticket) with the projects of your team |

`??` never hides the last one. It hides the others only with [`FallbackOnFailure`](functions.md#fallbacks), then also a wrong base of `port`.
