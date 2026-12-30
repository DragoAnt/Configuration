# Presets

Use presets when one application runs against several environments, and one word must choose between them. A preset is a named section that is laid over the other values.

```jsonc
// appsettings.json
{
  "Vars": { "Suffix": ".dev.contoso.example" },
  "Orders": "https://orders~{config(Vars:Suffix)}",
  "Presets": {
    "stage":   { "Vars": { "Suffix": ".stage.contoso.example" } },
    "feature": { "Vars": { "Suffix": "-~{branch}.contoso.example" } }
  }
}
```

Give the key that holds the name of the preset. This program prints the address of `stage`:

```csharp
using DragoAnt.Configuration.Expressions;
using Microsoft.Extensions.Configuration;

var configuration = new ConfigurationBuilder()
    .AddInMemoryCollection(
    [
        new("Vars:Suffix", ".dev.contoso.example"),
        new("Orders", "https://orders~{config(Vars:Suffix)}"),
        new("Presets:stage:Vars:Suffix", ".stage.contoso.example"),
        new("Preset", "stage"),
    ])
    .AddExpressions(ExpressionMode.Expand, o => o.UsePresets("Preset"))
    .Build();

Console.WriteLine(configuration["Orders"]);
// https://orders.stage.contoso.example
```

On a host, write `builder.AddConfigurationExpressions(o => o.UsePresets("Preset"))`.

- No value or an empty value for the key chooses no preset. Upper and lower case do not matter.
- A key that exists only in the preset appears too, also in a section and in options.
- An empty value or `null` in a preset replaces the value below it.
- Presets with plain values work in every environment. An expression in a preset is replaced only in a [local environment](environments.md).
- The other presets are not checked, and their functions do not run. A read of `Presets:...` gives the raw text.

## Who wins

**A value of a preset has the place of the source it is written in.** The sources are asked from the last to the first. In each source the preset comes first, then the plain value.

The table shows the usual sources, the winner at the top:

| Source | In this source |
| --- | --- |
| command line | preset, then plain value |
| environment variables | preset, then plain value |
| `secrets.json` | preset, then plain value |
| `appsettings.Development.json` | preset, then plain value |
| `appsettings.json` | preset, then plain value |

So a preset in `appsettings.json` wins over the plain values there. A plain value in `appsettings.Development.json` or in `secrets.json` wins over that preset.

Add every source with presets before the expressions. A later source can have plain values, but a value of the chosen preset there is an [error](errors.md#later-source).

## Choose it in launchSettings.json

```jsonc
{
  "profiles": {
    "Contoso.Orders (stage)": {
      "commandName": "Project",
      "environmentVariables": {
        "ASPNETCORE_ENVIRONMENT": "Development",
        "Preset": "stage"
      }
    }
  }
}
```

The key can come from every source, for example `--Preset stage` on the command line. An expression works in a local environment: `~{env(CONTOSO_STAGE) ?? stage}`. It must not read the preset, see [Preset key](errors.md#preset-key).

## Change one value on one machine

Write the value into the same preset in `secrets.json`. It counts only when this preset is chosen:

```jsonc
{
  "Presets": {
    "stage": { "Vars": { "Suffix": ".stage-2.contoso.example" } }
  }
}
```

A new preset in `secrets.json` works too.

## The name in a value

`~{preset}` is the name of the chosen preset, as it is written in `Presets`. Without a preset it has no value, so give it a fallback:

```jsonc
{
  "Queue": "orders-~{preset ?? dev}"
}
```

## Errors

| Mistake | Error |
| --- | --- |
| the name does not exist | [Unknown preset](errors.md#unknown-preset), with all names |
| a list over a longer list, or `null` over a section | [Preset list](errors.md#preset-list) |
| the key that chooses reads the preset | [Preset key](errors.md#preset-key) |
| `config(...)` reads an expression inside `Presets` | [Preset text](errors.md#preset-text) |

An error in a value of a preset has the real key, and its source ends with the name: `Source: ... 'appsettings.json' ..., preset 'stage'`.
