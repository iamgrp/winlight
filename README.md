# Winlight

A Spotlight-style launcher for Windows. Press `Alt+Space`, type a few letters, hit `Enter`.

It finds apps, files and folders by name. Everything runs on your PC and nothing gets sent anywhere.

![Winlight showing apps and files that match "ca"](.github/screenshot.png)

## Using it

| Key | What it does |
| --- | --- |
| `Alt+Space` | Open Winlight |
| `Up` / `Down` | Move through the results |
| `Enter` | Open the selected result |
| `Ctrl+Shift+Enter` | Run it as administrator, if it's an app that can |
| `Ctrl+Enter` | Show it in its folder |
| `Ctrl+C` | Copy its path |
| `Tab` | Switch between all results, apps, files and folders, images, and videos |
| `Esc` | Close |

You can also right-click a result, or click the round buttons instead of pressing `Tab`.

Initials work too, so `vsc` finds Visual Studio Code. Things you open often move up the list.

Winlight sits in the system tray. Click the icon to open it, or right-click for the settings. That's where you pick a different shortcut if something else already uses `Alt+Space`, make it run at startup, or rebuild the index.

## Install

You need Windows 10 (version 1809) or later. Everything else is included.

Downloads are on the [releases page](https://github.com/iamgrp/winlight/releases). Get the file ending in `setup.exe` unless you have a reason not to. If you'd rather not install anything, or your PC isn't x64, there are zips for x64, x86 and ARM64. The ARM64 one hasn't been tested on a real device yet.

The files aren't signed, so Windows will probably warn you the first time. Each one comes with a `.sha256` file if you want to check your download.

### Setup

Run it and follow the steps. It doesn't need admin rights.

To update, exit Winlight from the tray and run the new setup file.

To uninstall, search for "Uninstall Winlight" in the Start menu, or remove it from the installed apps list in Windows Settings. It asks whether you want to delete your settings and search index as well.

### Zip

Extract it anywhere and run `Winlight.exe`.

To update, exit Winlight from the tray, delete the old folder and extract the new zip. Your settings and index are stored elsewhere, so you keep them.

To uninstall:

1. Turn off "Run at startup" in the tray settings if you had it on.
2. Exit Winlight from the tray.
3. To delete your settings and search index too, right-click `Remove-WinlightUserData.ps1` in the Winlight folder and choose "Run with PowerShell".
4. Delete the folder.

## What it indexes

The first time you run it, Winlight asks before it indexes anything. If you say yes, it looks at:

- apps in the Start menu, including Microsoft Store apps, and installed programs that have no Start menu shortcut
- files and folders in Desktop, Documents, Downloads, Pictures, Videos, Music and OneDrive

It only stores names, locations and dates. It never reads what's inside your files.

"Index all drives" in the tray settings covers every fixed drive on your PC, but not USB sticks or network drives. Hidden folders, `AppData`, `node_modules`, `.git` folders, `Windows` and `Program Files` are always skipped.

Winlight keeps its data here:

- `%LOCALAPPDATA%\Winlight`: the search index, plus how often and when you last opened things
- `%APPDATA%\Winlight`: settings and logs

## Build it yourself

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), version 10.0.201 or newer.

To build Winlight and install it in one go, open PowerShell in the project folder and run:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build-and-install.ps1
```

It picks the right build for your PC (x64, x86 or ARM64) and asks if it can't tell. It also needs [Inno Setup 6](https://jrsoftware.org/isinfo.php), and offers to install that or the .NET SDK if they're missing. You can update and uninstall this Winlight like a downloaded one.

To only build it and run the tests:

```powershell
dotnet restore Winlight.sln
dotnet build Winlight.sln -c Release --no-restore
dotnet test Winlight.sln -c Release --no-restore --no-build
```

To make the same files as on the releases page:

```powershell
./scripts/package-release.ps1 -Version dev -BuildInstaller
```

They end up in `artifacts/release`. Leave out `-BuildInstaller` if you only want the zips.

Don't build the setup file by opening `installer/Winlight.iss` in Inno Setup. That packs whatever was published last, which can be an old version.

There are also tests that open the real app and check how it looks and behaves. [CONTRIBUTING.md](CONTRIBUTING.md) explains how to run them.

## Not there yet

- Signed downloads
- Filters for music, documents, archives and code (they do show up in normal search)
- Languages other than English

## License

[MIT](LICENSE)
