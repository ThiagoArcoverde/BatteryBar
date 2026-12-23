# Updates

BatteryBar can tell when a newer release is published. This page records how it works and why.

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

## Checking

- `UpdateChecker` (Core) allows one automatic check every 24 hours. The time is saved **before** the request, so a failed check, or closing the app halfway, also waits. *Check now* ignores the wait and works with the switch off.
- The first automatic check comes one polling interval after the start, and is skipped without being counted while Windows reports no network. Otherwise a PC that connects a moment after signing in would spend its daily check offline, every day.
- The latest version seen is saved too, so a known update still shows after a restart without a new request. It stops showing once the running version is not older.
- Drafts and pre-releases are ignored. Only tags in the exact form `v1.2.3` count as versions.
- Offline, rate limited, slow, oversized (more than 1 MB) or malformed answers are one outcome: the check failed. The automatic check says nothing about it; *Check now* shows a short message.
- Addresses the app opens are built from the version number, never taken from the answer.

The state is in `%APPDATA%\BatteryBar\updates.json`, apart from `settings.json`, so a background check never writes over a setting the user is changing. Deleting it is harmless.

## Code

| Piece | Where |
|---|---|
| `ReleaseVersion`, `Release`, `UpdateChecker`, ports `IReleaseSource` and `IUpdateStateStore` | `BatteryBar.Core/Updates` |
| `GitHubReleaseSource` (HTTP), `JsonUpdateStateStore` | `BatteryBar/Infrastructure` |
| `UpdateController` (state shown by the tray menu and the settings) | `BatteryBar/UI` |
