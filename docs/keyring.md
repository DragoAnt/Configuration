# Keyring

The keyring of your system has the password, and the settings file has only the name of the entry:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{keyring(contoso, Robin Poe) | conn}"
  }
}
```

The first argument is the service, the second is the user. Both are names that you choose when you store the password.

| System | Keyring |
| --- | --- |
| Windows | Credential Manager, a generic credential |
| macOS | Keychain, a generic password |
| Linux | Secret Service, for example GNOME Keyring |

## What you need

Windows and macOS need nothing to install.

Linux needs the command `secret-tool` and a running keyring:

| System | Install |
| --- | --- |
| Debian, Ubuntu | `sudo apt install libsecret-tools` |
| Fedora | `sudo dnf install libsecret` |
| Alpine | `apk add libsecret` |

## Log in

The keyring is normally open when you are logged in to the desktop. When it is locked, you get an error:

- macOS: run `security unlock-keychain` in a terminal.
- Linux: unlock it in Passwords and Keys (seahorse), or log in to the desktop again.

macOS can ask if the application may read the entry. Allow it.

## Store a value

With the command of the system. Each one asks for the password, so it does not stay in the history of the shell:

```powershell
cmdkey /generic:contoso /user:"Robin Poe" /pass
```

```sh
# macOS
security add-generic-password -s contoso -a "Robin Poe" -w

# Linux
secret-tool store --label=contoso service contoso username "Robin Poe"
```

The Python tool [keyring](https://pypi.org/project/keyring/) works too, with the same command on every system: `keyring set contoso "Robin Poe"`.

The tests of this library write entries with the interface of Windows, with `security` and with `secret-tool`. `cmdkey` and the Python tool were not tested.

## The first value

<!-- no-run: needs a web host and an entry in the keyring -->
```csharp
using DragoAnt.Configuration.Expressions;

var builder = WebApplication.CreateBuilder(args);
builder.AddConfigurationExpressions(o => o.AddExtension<KeyringExtension>());

var app = builder.Build();
app.MapGet("/", () => "ok");
app.Run();
```

An entry that does not exist has no value, so `??` works: `~{keyring(contoso, Robin Poe) ?? dev}`. A locked keyring is an error, and `??` does not hide it.

On Windows an entry is found by its name, `contoso`. When that entry has another user, the entry `Robin Poe@contoso` is tried. The Python tool stores a second user in this way.

## Errors

| You see | Do |
| --- | --- |
| has no value | check the service and the user; upper and lower case can matter |
| the service or the user is empty | write both arguments |
| the keyring is locked (Linux) | unlock it with Passwords and Keys (seahorse), or log in to the desktop again |
| the keyring did not give the entry (Linux) | run `secret-tool lookup service <service> username <user>` in a terminal: it prints the reason, or the password |
| the command 'secret-tool' is not found (Linux) | install the package from the table above |
| the keychain did not give the entry (macOS) | run `security unlock-keychain`, and allow the access |
| Windows did not give the entry | look for it under Windows Credentials, Generic Credentials, as the user who runs the application |
| the entry has no text that can be read (Windows) | store the password again as text |

## Containers and CI

A container usually has no keyring. Use [`file` or `env`](containers.md) there.

## Limits

- **Windows does not say how a text was stored.** The library decides between UTF-8 and UTF-16. An entry with only Chinese characters may be read wrongly: 你好 in UTF-16 comes back as four other characters. Add an ASCII letter or digit to such a password.
- **KeePassXC** can be the Secret Service on Linux. When it is locked, an entry may look missing instead of locked. This was not tested.
- Every program that runs as you can read the keyring when it is open. [Security](concepts/security.md) says more.
