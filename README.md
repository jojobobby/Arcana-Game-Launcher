# Arcana Launcher

The launcher for **Arcana** on Windows, macOS and Linux, and the only way to get the game: it installs the native
client, keeps it in step with the server, and starts it. It keeps itself up to date too. One app (.NET 9, Avalonia)
looks and works the same on all three; only the platform layer (`GameLauncher/Platform/`) differs.

## Download

Every release carries all of these; the website's buttons redirect to them on this repo's latest release.

| System | Download | File |
|---|---|---|
| Windows 10 or 11, 64-bit | [tidangames.com/download/windows](https://tidangames.com/download/windows) | `ArcanaLauncherSetup.exe` |
| macOS 12 or newer, Apple silicon | [tidangames.com/download/mac](https://tidangames.com/download/mac) | `ArcanaLauncher-mac-arm64.dmg` |
| macOS 12 or newer, Intel | [tidangames.com/download/mac-intel](https://tidangames.com/download/mac-intel) | `ArcanaLauncher-mac-x64.dmg` |
| Linux, 64-bit (x86_64) | [tidangames.com/download/linux](https://tidangames.com/download/linux) | `ArcanaLauncher-linux-x64.tar.gz` |

### Windows

Run `ArcanaLauncherSetup.exe`. It installs Arcana Launcher for your Windows account, with no admin rights, into
`%LocalAppData%\Programs\Arcana Launcher`, adds a Start menu shortcut (and a desktop one, unless you untick it) and an
entry in Windows' Apps list. Then open Arcana Launcher and click **Install**.

The launcher is not code-signed yet, so on first run Windows may say it protected your PC: click **More info**, then
**Run anyway**.

### macOS

Open the `.dmg` and drag **Arcana Launcher** into **Applications**, then open it from Applications and click
**Install**.

The app is not notarized yet, so the first time macOS says it cannot check it: open **System Settings**, then
**Privacy & Security**, and click **Open Anyway** beside Arcana Launcher. macOS asks once. The game the launcher
installs, and the new versions of itself it downloads, carry no quarantine flag (files an app writes get none, because
`installer/mac/Info.plist` leaves `LSFileQuarantineEnabled` unset on purpose), so they open without that question.

Opened straight from the disk image or from Downloads, macOS runs the app from a read-only copy (App Translocation),
where it cannot update itself. The window then asks you to move it to Applications. Installing and playing still work
meanwhile, because the game lives in Application Support.

### Linux

In a terminal, in your downloads folder:

```bash
tar -xzf ArcanaLauncher-linux-x64.tar.gz
./ArcanaLauncher
```

It offers to install itself: it copies itself into `~/.local/share/Arcana Launcher/` and adds an Arcana Launcher entry
(with its icon) to your applications menu. Then click **Install**. No .NET or ICU package is needed; the desktop's
usual X11 and fontconfig libraries are.

## Where things go

### Windows

| What | Where |
|---|---|
| The launcher | `%LocalAppData%\Programs\Arcana Launcher\ArcanaLauncher.exe` |
| The game | `%LocalAppData%\Programs\Arcana Launcher\Arcana\` (Live) and `Arcana-development\` (Development) |
| Settings | `%LocalAppData%\Arcana Launcher\settings.json` (Live or Development; the access code encrypted with DPAPI) |
| Launcher log | `%LocalAppData%\Arcana Launcher\logs\launcher.log` (the **Open logs** link) |
| Downloads | `%LocalAppData%\Arcana Launcher\downloads\` (game packages by SHA-256; the last two are kept) |
| The game's own settings and data | `%LocalAppData%\Arcana\` and `%AppData%\Arcana\Arcana\` |

Uninstall from Windows' Apps list. It removes the launcher, the game files and the launcher's data, then asks whether
to remove the game's own settings and data too (default: keep them).

### macOS

| What | Where |
|---|---|
| The launcher | `/Applications/Arcana Launcher.app` |
| The game | `~/Library/Application Support/Arcana Launcher/Arcana/Arcana.app` (Live) and `Arcana-development/` (Development), each with `client-version.json` beside `Arcana.app` |
| Settings | `~/Library/Application Support/Arcana Launcher/settings.json` (readable by your user only, 0600) |
| Launcher log | `~/Library/Application Support/Arcana Launcher/logs/launcher.log` |
| Downloads | `~/Library/Caches/Arcana Launcher/downloads/` |

The launcher keeps its own files outside both bundles (a file added inside a bundle breaks its signature).
To remove everything, move Arcana Launcher from Applications to the Bin, then delete
`~/Library/Application Support/Arcana Launcher` and `~/Library/Caches/Arcana Launcher`.

### Linux

`$XDG_DATA_HOME` and `$XDG_CACHE_HOME` are used when set; the defaults are `~/.local/share` and `~/.cache`.

| What | Where |
|---|---|
| The launcher | `~/.local/share/Arcana Launcher/ArcanaLauncher` |
| Menu entry and icon | `~/.local/share/applications/arcana-launcher.desktop`, `~/.local/share/icons/hicolor/256x256/apps/arcana-launcher.png` |
| The game | `~/.local/share/Arcana Launcher/Arcana/` (Live) and `Arcana-development/` (Development) |
| Settings | `~/.local/share/Arcana Launcher/settings.json` (readable by your user only, 0600) |
| Launcher log | `~/.local/share/Arcana Launcher/logs/launcher.log` |
| Downloads | `~/.cache/Arcana Launcher/downloads/` |

To remove everything, delete `~/.local/share/Arcana Launcher`, `~/.cache/Arcana Launcher` and the menu entry and icon
above.

## What it does

- **Play** checks the server's build, installs, updates or repairs the game when needed, starts it and closes. The
  game server admits only the client build it serves, so an outdated client is never played.
- **Update** does the same without starting the game. **Verify Files** hashes every game file against the release's
  file list and repairs what differs. **Uninstall** removes the game files (the launcher stays).
- Downloads resume where they stopped (a cut connection, Cancel, closing the launcher), retry a busy or unreachable
  server, give up on a stall after 30 s and try again, and are checked file by file before anything is replaced: a bad
  download never touches a working install.
- It waits for a running game to close before updating it, checks free disk space first, and puts the game back exactly
  as it was if anything fails.
- It updates itself on every start, from this repo's latest release (Windows: `ArcanaLauncher.exe`; macOS: the whole
  `Arcana Launcher.app`; Linux: the one `ArcanaLauncher` file). If the new version does not start, it puts the old one
  back and carries on.
- One launcher runs at a time; starting it again brings the open one forward.
- On Windows and Linux, a copy run from Downloads (or anywhere outside its install) offers to install itself, and takes
  the game it already downloaded along.

### How the game is served

Nothing in this repo builds the game. The Arcana repo's deploy workflows compile the client, bake the packages and
their metadata into the server image, and the server serves them per platform (resumable downloads):

| System | Metadata | Download | Package | The launcher starts |
|---|---|---|---|---|
| Windows | `/client/metadata` | `/client/download` | `Arcana-client.zip` | `Arcana.exe` |
| Linux | `/client/linux/metadata` | `/client/linux/download` | `Arcana-linux.tar.gz` | `Arcana` (mode 0755) |
| macOS | `/client/mac/metadata` | `/client/mac/download` | `Arcana-mac.tar.gz` | `Arcana.app` |

On macOS and Linux the game starts with its game folder as the working directory. The tar.gz packages may hold only
regular files and folders; anything else (links, devices, setuid bits) is refused. The build id is the git tree of the
client source, so a server deploy that did not change the client costs players nothing. `GameLauncher/ClientMetadata.cs`
and `GameLauncher/Platform/IGameClientFormat.cs` are this side of that contract.

### Live and Development

The two buttons under the logo pick the servers: **Live** (`app.tidansrealm.com`) or **Development**
(`devapp.tidansrealm.com`). Each has its own game folder (`Arcana` and `Arcana-development`) and its own build
check, and the launcher refuses a client marked for the other one. The launcher opens on the one picked last
time (Live the first time). Switching is off while an install, update or repair runs; a game already running keeps
running.

Development is behind an access code. The development server checks it (Arcana repo,
`Networking/ClientReleaseStore.cs`, header `X-Arcana-Access-Code`): without the right code it gives out no client.
The launcher asks for the code the first time Development is picked, or when the server stops taking the one it
has, and keeps it in `settings.json`: on Windows encrypted for the Windows user (DPAPI), so the file opens nothing on
another PC or account; on macOS and Linux in a file only your user can read (0600), the way ssh keys are kept. The code
is sent only to that server's `/client/` routes. Cancel goes back to Live. The code itself lives in the cluster
(`arcana-client-access` Secret).

The launcher also knows the code, as a SHA-256 (`AccessCodes.DevelopmentCodeHash`), so the word itself is not in
this repo or the app. A typed code that does not match is refused in the launcher and never sent. The Secret must
hold the same code: to change it, change the Secret, put the new code's SHA-256 in the launcher and release it.

For one run on Windows, without changing the saved choice:

```powershell
& "$env:LOCALAPPDATA\Programs\Arcana Launcher\ArcanaLauncher.exe" --channel development
```

## Building

.NET 9 SDK on any system. Inno Setup 6.3 or newer for the Windows installer.

```powershell
dotnet test GameLauncher.Tests
```

Windows (the same flags CI uses):

```powershell
dotnet publish GameLauncher/GameLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish\win-x64
```

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" "/DSourceExe=$PWD\publish\win-x64\ArcanaLauncher.exe" "/O$PWD\publish\win-x64" installer\ArcanaLauncher.iss
```

Linux (one file, everything inside):

```powershell
dotnet publish GameLauncher/GameLauncher.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish\linux-x64
```

macOS (`osx-arm64` or `osx-x64`; the `.dylib` files stay beside the executable and go into the bundle with it):

```powershell
dotnet publish GameLauncher/GameLauncher.csproj -c Release -r osx-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=false -p:EnableCompressionInSingleFile=true -o publish\osx-arm64
```

The publish works from Windows for every system. Making `Arcana Launcher.app`, signing it and the disk image need a
Mac: the `mac` job in `.github/workflows/build-launcher.yml` is the recipe (`installer/mac/` holds `Info.plist`, the
icon and the entitlements). The Linux `.tar.gz` must keep the executable's 0755 mode, so it is made on Linux (the
`linux` job).

A local build never updates itself from GitHub (only CI's `-p:ArcanaReleaseBuild=true` builds do), and keeps its own
data folder (`Arcana Launcher (local build)`) and single-instance lock, so it never touches an installed launcher. To
try it against a local server, set `ARCANA_LAUNCHER_SERVER_URL` (a game server) and `ARCANA_LAUNCHER_RELEASES_URL`
(where releases come from); release builds ignore both. A debug build also takes `--preview <state>` to show the window
in one state with no network.

## Releasing

Pushing to `main` (or running the `build-launcher` workflow) tests on all three systems, builds every file and creates
release `v1.0.<run>.0` marked Latest, with:

| File | What |
|---|---|
| `ArcanaLauncherSetup.exe` | Windows installer |
| `ArcanaLauncher.exe` | Windows launcher; installed Windows launchers update from it |
| `ArcanaLauncher-mac-arm64.dmg`, `ArcanaLauncher-mac-x64.dmg` | macOS downloads |
| `ArcanaLauncher-mac-arm64.app.tar.gz`, `ArcanaLauncher-mac-x64.app.tar.gz` | what installed Mac launchers update from |
| `ArcanaLauncher-linux-x64.tar.gz` | Linux download, and what installed Linux launchers update from |
| `launcher-metadata.json` | version, sizes and SHA-256 of every file |

`launcher-metadata.json` keeps the top-level fields every Windows launcher since 1.0.10 reads, and adds the other
systems under `platforms` (keys `linux-x64`, `osx-arm64`, `osx-x64`, each with `file_name`, `file_size`, `sha256`,
`launcher_sha256`, plus `download_file_name`, `download_size`, `download_sha256` and `signed`). The workflow also
updates the old `latest` tag in place for Windows launchers up to 1.0.9, which update from there.

Checklist for a release players will see:

1. CI green, and the release has all eight files.
2. Every `https://tidangames.com/download/...` button hands out the new file.
3. While unsigned: submit the new `ArcanaLauncherSetup.exe` and `ArcanaLauncher.exe` to Microsoft's file submission
   portal (as a software developer) so Defender learns them sooner.
4. Remove the `YamanoRealmsLauncher.exe` copy from the workflow once its download count on the `latest` tag stops
   rising.

## Signing

Everything ships unsigned (macOS: ad-hoc signed, which Apple silicon needs to run at all) until these repository
secrets exist. Each step switches on by itself when its secrets are set; nothing else changes.

| Secret | Used for |
|---|---|
| `CODE_SIGN_CERT_BASE64`, `CODE_SIGN_PASSWORD` | Windows: the code signing certificate (.pfx, base64) and its password |
| `MACOS_CERTIFICATE_P12_BASE64`, `MACOS_CERTIFICATE_PASSWORD` | macOS: the Developer ID Application certificate with its key (.p12, base64) and its password |
| `MACOS_SIGNING_IDENTITY` | macOS: the identity's name, e.g. `Developer ID Application: Tidan Games LLC (TEAMID)` |
| `APPLE_ID`, `APPLE_TEAM_ID`, `APPLE_APP_SPECIFIC_PASSWORD` | macOS notarization: the Apple ID, its team, and an app-specific password made at appleid.apple.com |

With the Developer ID secrets the app is signed with the hardened runtime (`installer/mac/entitlements.plist`) and a
timestamp, and the disk image is signed; with the notarization secrets too, both are notarized and stapled, so macOS
opens them without Open Anyway.

To turn a certificate file into the base64 text a secret holds (it lands on the clipboard):

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\DeveloperID.p12")) | Set-Clipboard
```

## Reporting "the launcher won't open"

- Send `launcher.log` (Windows: `%LocalAppData%\Arcana Launcher\logs\`; macOS:
  `~/Library/Application Support/Arcana Launcher/logs/`; Linux: `~/.local/share/Arcana Launcher/logs/`). User names
  and home folders are already replaced by `%USERNAME%`, `~` and the like.
- An antivirus may quarantine an unsigned file silently. Arcana Launcher says so when it finds the game's executable
  missing.
- Windows: run the launcher from its install, not from Downloads. Windows loads some DLLs from the folder an exe runs
  in, and a stray one there (Lovely's `version.dll` did this) can crash it before any of its own code runs. The
  installer is safe to run from Downloads.
