# Samples

The folder [samples](https://github.com/DragoAnt/Configuration/tree/main/samples) has four small applications. They use the package from nuget.org, so you can copy one as a start.

| Sample | What it shows |
| --- | --- |
| `Web` | ASP.NET Core with a [variable](variables.md), a [preset](presets.md), the [branch](git.md) and the [keyring](keyring.md) |
| `Console` | a `ConfigurationBuilder` without a host that [gives the mode itself](builder.md#choose-the-mode-yourself), with one function of its own |
| `Web.Tests` | xUnit v3 and `WebApplicationFactory`: both presets, and a start in `Production` |
| `Web/Dockerfile` | the published application in a container, in the environment `Production` |

To run a sample you need the .NET SDK 10. With a newer SDK, also install the runtimes of .NET 10 and ASP.NET Core 10: without them the samples build, but they do not start. `Console` and `Web` can be copied alone. `Web.Tests` tests `Web`, so copy both, and `global.json` with them for `dotnet test`.

## Run them

```sh
cd samples
dotnet run --project Console
dotnet run --project Web
dotnet run --project Web --launch-profile "Web (stage)"
dotnet test --solution Samples.slnx
```

`Web` shows its settings at `http://localhost:5000/settings`. The profile `Web (stage)` chooses the preset `stage`.

## Plain values and expressions

`appsettings.json` has only plain values, and they are deployed. `appsettings.Development.json` puts expressions over them:

```jsonc
{
  "Database": "retail-~{branch ?? dev | slug}",
  "Orders": "https://orders.~{var(Domain)}",
  "Login": "~{keyring-user(contoso-samples) ?? app}"
}
```

- **It starts on every computer.** Each value from the branch or the keyring has a [fallback](functions.md#fallbacks). `FallbackOnFailure` in `Program.cs` is for a computer without any keyring. It also hides a locked keyring, so leave it out when a wrong password must stop the start.
- **An expression in production stops the start.** The test and the container show the error [`not-local`](errors.md#not-local).

## Run the container

The image needs only the published files:

```sh
dotnet publish Web -o publish
docker build -t contoso-web -f Web/Dockerfile publish
docker run --rm -p 8080:8080 contoso-web
docker run --rm -e "Database=retail-~{branch | slug}" contoso-web
```

The first container answers at `http://localhost:8080/settings`. The second one ends with the error.

## Check a package

`check.cs` proves that a packed package works in all samples. CI runs it for every change. Packing needs the .NET SDK that [global.json](https://github.com/DragoAnt/Configuration/blob/main/global.json) of the repository names, and the samples need the runtime of .NET 10. From the root of the repository:

```sh
dotnet pack src/DragoAnt.Configuration.Expressions -c Release -p:Version=0.2.0-try.1 -o packages
dotnet run samples/check.cs -- 0.2.0-try.1 packages
```

- Use a new version for each new package, because NuGet keeps the old one in its cache.
- Without Docker the container part is skipped. With `--docker` at the end, a missing Docker is an error.
