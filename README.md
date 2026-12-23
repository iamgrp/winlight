# Winlight

Winlight is a lightweight Windows launcher and local search overlay inspired by Spotlight. Press `Alt+Space`, type, and open matching apps, files, folders, images, or videos from a local index.

## Features

- Global `Alt+Space` launcher window.
- Local app indexing from Start Menu shortcuts and Microsoft Store apps.
- Local file and folder indexing for common user folders, or for all fixed drives if you turn that on.
- File classification for common images, videos, audio, documents, archives, executables, code files, and unknown files.
- Suggestions of recently opened items before you type, and the icon Windows shows for each result.
- Result filters for apps, files and folders, images, and videos. Press `Tab` to switch between them.
- Right-click menu to open a result, show it in its folder (`Ctrl+Enter`), or copy its path (`Ctrl+C`).
- Configurable launcher hotkey from preset global shortcuts.
- Ranking based on exact matches, prefixes, acronyms, recency, and usage.
- Tray icon that opens Winlight with a click, with a menu for startup, indexing, index rebuilds, and logs.

## Privacy

Winlight does not index file contents and does not send search data over the network.

The app stores local data in these locations:

- Index database, including when and how often you opened each item from Winlight: `%LOCALAPPDATA%\Winlight\index.db`
- Settings: `%APPDATA%\Winlight\config.json`
- Logs: `%APPDATA%\Winlight\Logs`

On first launch, Winlight asks whether to start local indexing. If enabled, file indexing uses common user folders by default: Desktop, Documents, Downloads, Pictures, Videos, and Music. To index every fixed drive instead, turn on `Index all drives` in the tray settings menu. Hidden and system folders, `AppData`, `node_modules` and version control folders are never indexed. Run at startup is opt-in.

Published builds include `Remove-WinlightUserData.ps1` for users who want a full reset. The script removes the Winlight startup entry, closes Winlight if it is running, and deletes `%LOCALAPPDATA%\Winlight` plus `%APPDATA%\Winlight`. It does not delete files that were indexed.

## Requirements

To run a release:

- Windows 10 version 1809 or later. Releases include .NET and the Windows App Runtime.

To build from source:

- .NET SDK `10.0.201` or later in the .NET 10 line.
- Visual Studio with .NET 10 support or the .NET CLI on Windows.

The repository includes `global.json` to pin the SDK feature band while allowing newer compatible .NET 10 SDKs.

## Build

From the repository root:

```powershell
dotnet restore Winlight.sln
dotnet build Winlight.sln -c Release --no-restore
dotnet test Winlight.sln -c Release --no-restore --no-build
```

To publish an x64 self-contained folder:

```powershell
dotnet publish Winlight/Winlight.csproj -c Release -r win-x64 -p:Platform=x64
```

The published app is written to:

```text
Winlight/bin/Release/net10.0-windows10.0.26100.0/win-x64/publish/
```

To create portable zip artifacts for supported architectures:

```powershell
./scripts/package-release.ps1 -Version dev
```

Artifacts and SHA-256 checksums are written to `artifacts/release/`.

To also create the unsigned x64 setup executable, install Inno Setup 6 and run:

```powershell
./scripts/package-release.ps1 -Version dev -BuildInstaller
```

### Portable Releases

Portable zip releases do not install system services or write machine-wide files.

Winlight portable releases are currently unsigned. Windows SmartScreen may warn on first launch. SHA-256 checksums are published with release artifacts, and users who prefer full verification can build from source.

For non-technical users, prefer the `Winlight-<version>-win-x64-setup.exe` artifact when available. It installs per-user, creates Start Menu entries, and adds an uninstaller entry without requiring administrator privileges.

The setup executable is also currently unsigned, so Windows SmartScreen may still warn on first launch. During uninstall, setup users are asked whether to remove Winlight user data. Choosing yes deletes settings, logs, and the local search index for the current Windows user.

Install:

1. Download the zip for your architecture.
2. Verify the `.sha256` checksum if desired.
3. Extract the zip to a folder you control.
4. Run `Winlight.exe`.

Update:

1. Exit Winlight from the tray menu.
2. Extract the new zip over the old folder, or extract to a new folder.
3. Run `Winlight.exe` again.

Uninstall:

1. Turn off `Run at startup` from the tray settings menu if it was enabled.
2. Exit Winlight.
3. Delete the extracted app folder.
4. To remove settings, logs, and the local search index, run `Remove-WinlightUserData.ps1` before deleting the extracted app folder, or manually delete `%LOCALAPPDATA%\Winlight` and `%APPDATA%\Winlight`.

## Development

Useful commands:

```powershell
dotnet build Winlight.sln -c Debug
dotnet test Winlight.sln -c Debug --no-restore
dotnet list Winlight.sln package --vulnerable --include-transitive
```

Use `-p:Platform=x64`, `-p:Platform=x86`, or `-p:Platform=ARM64` when you need to force a specific architecture.

## Current Limitations

- Public release artifacts are unsigned.
- Dedicated filters for audio, documents, archives, executables, and code are not implemented yet.
- Portable zip and unsigned x64 setup artifacts are supported. Signed installer/MSIX packages are not implemented yet.
- Localization resources are not implemented yet.

## Release Process

- Release checklist: `docs/RELEASE_CHECKLIST.md`
- Clean-machine smoke test: `docs/SMOKE_TEST.md`
