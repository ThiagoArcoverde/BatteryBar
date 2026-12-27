# Updates

BatteryBar can tell when a newer release is published and install it. This page records how it works and why.

## Decisions

- **Opt-in.** BatteryBar used to make no network request at all, so the automatic check is off by default. The user turns it on in *Settings → General → Check for updates automatically*.
- **Only GitHub, and nothing personal.** Requests go to the release feed of this repository. They carry a `User-Agent: BatteryBar/<version>` header and nothing else about the user or the PC. Like any request, they show GitHub the IP address.
- **The feed address is a constant** (`ReleaseFeed`). There is no setting, file or environment variable to redirect it.
- **No update framework.** Velopack or similar would be the first NuGet dependency and would replace the plain zip with an installer. Revisit if an installer is ever needed.
- **Consent.** Nothing is downloaded or installed without a click.

## Requests

| Request | When |
|---|---|
| `GET https://api.github.com/repos/ThiagoArcoverde/BatteryBar/releases/latest` | *Check now*, or the automatic check when it is on |
| `GET https://api.github.com/repos/ThiagoArcoverde/BatteryBar/releases/tags/v<version>` | *Install*, for the version shown |
| `GET https://github.com/ThiagoArcoverde/BatteryBar/releases/download/v<version>/<file>` | *Install*, for `SHA256SUMS.txt` and the zip. GitHub redirects these to its file host |

## Checking

- `UpdateChecker` (Core) allows one automatic check every 24 hours. The time is saved **before** the request, so a failed check, or closing the app halfway, also waits. *Check now* ignores the wait and works with the switch off.
- The first automatic check comes one polling interval after the start, and is skipped without being counted while Windows reports no network. Otherwise a PC that connects a moment after signing in would spend its daily check offline, every day.
- The latest version seen is saved too, so a known update still shows after a restart without a new request. It stops showing once the running version is not older.
- Drafts and pre-releases are ignored. Only tags in the exact form `v1.2.3` count as versions.
- Offline, rate limited, slow, oversized (more than 1 MB) or malformed answers are one outcome: the check failed. The automatic check says nothing about it; *Check now* shows a short message.
- Addresses the app opens are built from the version number. Download addresses in the answer are used only if they are exactly the expected ones for this repository, release and file.

The state is in `%APPDATA%\BatteryBar\updates.json`, apart from `settings.json`, so a background check never writes over a setting the user is changing. Deleting it is harmless.

## Installing

*Install* is offered when BatteryBar runs from a published executable and can write to its folder. Otherwise (a build output, a protected folder) the settings link to the release page. It never asks for elevation.

1. Pick the zip with the architecture of the running process (`win-x64`, `win-arm64`) and its flavor: `-standalone` when the .NET runtime is inside the executable.
2. Download `SHA256SUMS.txt` and the zip to a new `%TEMP%\BatteryBar-update-*` folder, compare the hash and extract only the `BatteryBar.exe` entry.
3. Copy it beside the current executable as `BatteryBar.exe.update-new`.
4. Rename `BatteryBar.exe` to `BatteryBar.exe.update-backup`, and `BatteryBar.exe.update-new` to `BatteryBar.exe`. Windows does not let a running executable be overwritten, but it can be renamed.
5. Hand over to the new version (below).

The hash comes from the same release as the zip. It detects a damaged download, not a compromised release: that needs code signing or build attestations, which are a separate step.

`ExecutableSwap` (Core) owns steps 3 to 5 and the way back. If any step fails, the previous executable returns to its path and the running version carries on as the single instance.

| Interrupted (crash, power cut) | What is left |
|---|---|
| During download or copy | The current version, plus files the next start removes |
| Between the two renames of step 4 (or of the way back) | No `BatteryBar.exe`, for the instant between two renames. Rename `BatteryBar.exe.update-backup` back by hand |
| After step 4 | The new version, plus the backup, which it removes |

Leftovers are removed one polling interval after a start, and again on each interval until it works. By then the previous version has exited and its file is free.

### Self-contained executables

A self-contained single-file executable opens itself **by path** each time it needs an assembly for the first time. After step 4 that path holds another version and those loads fail with `FileNotFoundException`. `PublishedApp.LoadBundledAssemblies` therefore loads everything before the renames (a fraction of a second and some 60 MB of memory, freed when the process exits). The framework-dependent executable is not affected: its framework is elsewhere on the disk.

## Handshake

The version that installs an update is one already published, so this is a **contract with every future version**. Changing any part of it breaks updates from the versions in use:

1. The old version creates the event `Local\BatteryBar.Updated.<token>`, where the token is a new GUID as 32 hexadecimal digits.
2. It closes its single-instance mutex and starts `BatteryBar.exe --updated <token>`, adding `--background` when the settings window was closed.
3. The new version becomes the single instance, shows its tray icon (and the settings, without `--background`) and sets the event.
4. The old version exits when the event is set. If the new process exits first, or 60 seconds pass, it stops that process, restores the backup and becomes the single instance again.

So a future version must keep accepting `--updated <token>` and `--background`, set that event once it is running, and keep the asset names, the `BatteryBar.exe` entry in the zip and the `SHA256SUMS.txt` format. A version that needs a newer .NET runtime than the one installed exits at once, so the framework-dependent update goes back to the previous version.

If the user opens the new version by hand between steps 2 and 3, the process started with `--updated` finds it running, sets the event for it and exits.

After its first reading, a version started with `--updated` shows a notification with its version number. Replacing the executable by hand shows none.

## Code

| Piece | Where |
|---|---|
| `ReleaseVersion`, `Release`, `UpdateChecker`, ports `IReleaseSource` and `IUpdateStateStore` | `BatteryBar.Core/Updates` |
| `UpdatePackage` (asset names, hash, zip), `UpdateDownloader`, `ExecutableSwap`, ports `IUpdateFiles` and `IUpdateHandoff` | `BatteryBar.Core/Updates` |
| `LaunchPolicy` (arguments of the handshake) | `BatteryBar.Core` |
| `GitHubReleaseSource` (HTTP), `JsonUpdateStateStore`, `UpdateFiles`, `UpdateHandoff`, `PublishedApp` | `BatteryBar/Infrastructure` |
| `UpdateController` (state shown by the tray menu and the settings) | `BatteryBar/UI` |
