# Presets

Use presets when one application runs against several environments, and one word must choose between them. A preset is a named section that is laid over the other values.

```jsonc
// appsettings.Development.json
{
  "Orders": "https://orders~{var(Suffix)}",
  "ConfigurationExpressions": {
    "Vars": { "Suffix": ".dev.contoso.example" },
    "Presets": {
      "stage": {
        "ConfigurationExpressions": { "Vars": { "Suffix": ".stage.contoso.example" } }
      },
      "feature": {
        "ConfigurationExpressions": { "Vars": { "Suffix": "-~{branch | slug}.contoso.example" } }
      }
    }
  }
}
```

**A preset has keys from the root.** So a variable in a preset is written with its full section, `ConfigurationExpressions`, and any other key as usual: `"Orders": "..."`.

The key `ConfigurationExpressions:Preset` has the name of the preset. This program prints the address of `stage`:

```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(["--environment=Development"]);
builder.Configuration.AddInMemoryCollection(
[
    new("Orders", "https://orders~{var(Suffix)}"),
    new("ConfigurationExpressions:Vars:Suffix", ".dev.contoso.example"),
    new("ConfigurationExpressions:Presets:stage:ConfigurationExpressions:Vars:Suffix", ".stage.contoso.example"),
    new("ConfigurationExpressions:Preset", "stage"),
]);
builder.Configuration.AddExpressions(o => o.UsePresets()); // must be last: values added below are not replaced

Console.WriteLine(builder.Configuration["Orders"]);
// https://orders.stage.contoso.example
```

For the whole file above, write `builder.Configuration.AddExpressions(o => o.UsePresets().AddExtension<GitExtension>())`. The extension is for `~{branch}` in the preset `feature`. `slug` makes the branch right for an address: `feature/abc-50` becomes `feature-abc-50`.

- No value or an empty value for the key chooses no preset. Upper and lower case do not matter.
- One configuration has one preset. For several at the same time, see [Several environments in one process](builder.md#several-environments-in-one-process).
- A key that exists only in the preset appears too, also in a section and in options.
- An empty value or `null` in a preset replaces the value below it.
- Presets with plain values work in every environment. An expression in a preset is replaced only in a [local environment](environments.md).
- The values of the other presets are not checked, and their functions do not run. Only the [names of their variables](variables.md#check-of-the-names) are compared with the known ones. A read of `ConfigurationExpressions:Presets:...` gives the raw text.
- With another [section name](variables.md#the-section-of-the-package), all these keys are in that section.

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
        "ConfigurationExpressions__Preset": "stage"
      }
    }
  }
}
```

The key can come from every source, for example `--ConfigurationExpressions:Preset stage` on the command line. An expression works in a local environment: `~{env(CONTOSO_STAGE) ?? stage}`. It must not read the preset, see [Preset key](errors.md#preset-key).

## Another key

`o.UsePresets("Contoso:Stage")` takes the name from another key, for example one that your application already has. The key can be anywhere, but not inside the section with the presets.

## Change one value on one machine

Write the value into the same preset in `secrets.json`. It counts only when this preset is chosen:

```jsonc
{
  "ConfigurationExpressions": {
    "Presets": {
      "stage": {
        "ConfigurationExpressions": { "Vars": { "Suffix": ".stage-2.contoso.example" } }
      }
    }
  }
}
```

A new preset in `secrets.json` works too.

## The name in a value

`~{preset}` is the name of the chosen preset, as it is written in the section with the presets. Without a preset it has no value, so give it a fallback:

```jsonc
{
  "Queue": "orders-~{preset ?? dev}"
}
```

## Errors

| Mistake | Error |
| --- | --- |
| a key of the presets or `~{preset}`, but no `o.UsePresets()` | [Presets off](errors.md#presets-off) |
| a text on `ConfigurationExpressions:Presets` or on the name of a preset, often a typo for `ConfigurationExpressions:Preset` | [Preset section](errors.md#preset-section) |
| the name does not exist | [Unknown preset](errors.md#unknown-preset), with all names |
| a comma in the choice or in the name of a preset, or a list under the key that chooses | [Several presets](errors.md#several-presets): only one can be chosen |
| a variable in a preset has a typo in its name | [Unused variable](errors.md#unused-variable), also when the preset is not chosen |
| a list over a longer list, or `null` over a section | [Preset list](errors.md#preset-list) |
| the key that chooses reads the preset | [Preset key](errors.md#preset-key) |
| `config(...)` reads an expression inside a preset | [Preset text](errors.md#preset-text) |

An error in a value of a preset has the real key, and its source ends with the name: `Source: ... 'appsettings.json' ..., preset 'stage'`.
