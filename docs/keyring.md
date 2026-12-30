# Keyring

The keyring of your system has the password, and the settings file has only the name of the entry:

```jsonc
{
  "ConnectionStrings": {
    "Main": "Server=db;User ID=app;Password=~{keyring(contoso) | conn}"
  }
}
```

The argument is the name that you choose when you store the password. The user of the entry does not matter. For an entry of one user, see [Two arguments](#two-arguments).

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
cmdkey /generic:contoso /user:app /pass
```

```sh
# macOS
security add-generic-password -s contoso -a app -w

# Linux
secret-tool store --label=contoso service contoso
```

`cmdkey` and `security` want a user. Any text is right, `app` is only an example.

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

An entry that does not exist has no value, so `??` works: `~{keyring(contoso) ?? dev}`. A locked keyring is an error, and `??` does not hide it.

## Two arguments

`~{keyring(contoso, Robin Poe)}` reads the entry of the service `contoso` for the user `Robin Poe`. Use it in two cases:

- **One service has several users.** With one argument, Linux gives one of the entries, and no rule says which one: not always the first, and not always the newest. macOS with several entries was not tested.
- **The entry was made by the Python tool [keyring](https://pypi.org/project/keyring/).** It always stores a service and a user, with the same command on every system: `keyring set contoso "Robin Poe"`.

Store an entry with a user in this way:

```powershell
cmdkey /generic:contoso /user:"Robin Poe" /pass
```

```sh
# macOS
security add-generic-password -s contoso -a "Robin Poe" -w

# Linux
secret-tool store --label=contoso service contoso username "Robin Poe"
```

On Windows an entry is found by its name, `contoso`. When that entry has another user, the entry `Robin Poe@contoso` is tried. The Python tool stores a second user in this way.

## Errors

| You see | Do |
| --- | --- |
| has no value | check the name, or the service and the user; upper and lower case can matter |
| it has 3 arguments | write `~{keyring(name)}` or `~{keyring(service, user)}`; quote a name that has a comma |
| the name is empty, the service or the user is empty | write the missing text |
| the keyring is locked (Linux) | unlock it with Passwords and Keys (seahorse), or log in to the desktop again |
| the keyring did not give the entry (Linux) | run `secret-tool lookup service <name>` in a terminal, for two arguments with `username <user>` after it: it prints the reason, or the password |
| the command 'secret-tool' is not found (Linux) | install the package from the table above |
| the keychain did not give the entry (macOS) | run `security unlock-keychain`, and allow the access |
| Windows did not give the entry | look for it under Windows Credentials, Generic Credentials, as the user who runs the application |
| the entry has no text that can be read (Windows) | store the password again as text |

## Containers and CI

A container usually has no keyring. Use [`file` or `env`](containers.md) there.

## Limits

- **Windows does not say how a text was stored.** The library decides between UTF-8 and UTF-16. A text without ASCII characters, for example Chinese, Japanese or Hindi, may be read wrongly: 你好 in UTF-16 comes back as four other characters. Add an ASCII letter or digit to such a password. A UTF-8 text that a program stored with a final zero byte may also be read wrongly.
- **KeePassXC** can be the Secret Service on Linux. When it is locked, an entry may look missing instead of locked. This was not tested.
- Every program that runs as you can read the keyring when it is open. [Security](concepts/security.md) says more.
