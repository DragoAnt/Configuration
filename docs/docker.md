# Docker

Docker can choose a free port on your machine. `~{docker(contoso-db, 5432)}` finds it:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Host=localhost;Port=~{docker(contoso-db, 5432)};Database=retail"
  }
}
```

The first argument is the name of the container, the second is the TCP port inside it. You start the container without a fixed port, so two databases for two branches do not need the same one.

## What you need

The command [docker](https://docs.docker.com/get-started/get-docker/) in `PATH`, and a running container that publishes the port:

```sh
docker run -d --name contoso-db -e POSTGRES_PASSWORD=dev -p 5432 postgres
```

## The first value

<!-- no-run: needs a web host and a container -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddExpressions(o => o.AddExtension<DockerExtension>()); // must be last: values added below are not replaced

var app = builder.Build();
app.Configuration.VerifyExpressions();

app.MapGet("/", () => "ok");
app.Run();
```

`VerifyExpressions()` finds all wrong expressions at the start, not one by one when they are read.

For a container of each branch, put the branch into the name: `~{docker(contoso-db-~{branch | slug}, 5432)}`. This needs the [`GitExtension`](git.md) too. `slug` is needed, because the name of a container cannot have a `/`.

## Errors

| You see | Do |
| --- | --- |
| docker shows no IPv4 host port for this container and port | start Docker and the container, and publish the port; `docker ps` shows both |
| the container name is not valid | use letters, digits, `_`, `.` and `-`, and start with a letter or a digit |
| the port is not a number from 1 to 65535 | write the port inside the container: `5432` |
| the command 'docker' is not found | install Docker and restart the terminal and the IDE; the id is [`store-unavailable`](errors.md#store-unavailable) |

A stopped or missing container is an error, not "no value". `??` hides it only with [`FallbackOnFailure`](functions.md#fallbacks).

## Containers and CI

Inside a container this does not work: the image has no `docker` command, and `localhost` is the container itself. Use the name of the other container and its own port there.

## Limits

- Only TCP ports, and only IPv4 addresses of the host. With several addresses the first one counts.
- The port is read once. When you start the container again it can get a new port. Restart the application then.
- The library does not start a container.
