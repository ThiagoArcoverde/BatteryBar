# BatteryBar

**Battery levels of your wireless peripherals, right in the Windows taskbar.**

BatteryBar puts one small icon per peripheral in the notification area. Each icon shows the device type and its battery percentage, and BatteryBar warns you when a battery drops to the level you choose. It is a single small executable: no installer, no background service, no account and no telemetry.

[![CI](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml/badge.svg)](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

## Contents

- [Features](#features)
- [Supported devices](#supported-devices)
- [Install](#install)
- [Usage](#usage)
- [Adding a device](#adding-a-device)
- [Build from source](#build-from-source)
- [How it works](#how-it-works)
- [Privacy](#privacy)
- [Contributing](#contributing)
- [Credits](#credits)
- [License](#license)

## Features

- **One tray icon per device.** Each icon shows the device type (mouse, headset, keyboard, controller, ...) drawn like the system's own icons, with a crisp percentage badge in the corner.
- **Readable percentage.** *Percentage size* in *Settings → General* keeps the small badge, draws bigger digits over part of the glyph, or shows the number only.
- **Colors at a glance.** The percentage is red when the battery is low, amber when it is medium, blue when it is high and green while it charges.
- **Low battery alerts.** Set one threshold for all devices or a threshold per device, and turn alerts off for everything with a single switch. Each discharge alerts once, so a level hovering around the limit does not spam you.
- **Many sources.** BatteryBar reads Bluetooth, standard HID and vendor protocols (Logitech, Razer, plus JSON profiles for other 2.4 GHz dongles).
- **Modern settings window.** Fluent design in light and dark themes, following Windows or forced.
- **Lightweight.** The executable is about 0.4 MB, there are no dependencies beyond .NET, and you choose the polling interval (30 s to 5 min). Devices that push their battery level update the tray immediately.
- **Starts with Windows** and shows up in the **Start menu** if you want it to, per user, with no admin rights.
- **Updates, if you want them.** BatteryBar can ask GitHub once a day whether there is a new version, and installs it with one click. The daily check is off until you turn it on.
- **English and Portuguese** UI, following the Windows language.

## Supported devices

| Brand / connection | Devices | Status |
|---|---|---|
| **Bluetooth** (any brand) | Any Bluetooth device whose battery Windows shows in *Settings → Bluetooth & devices*, while it is connected | Supported |
| **Logitech** | Unifying, Lightspeed and Bolt receivers (up to 6 devices each), and Logitech devices plugged in directly. Support depends on the device speaking HID++ 2.0, so not every Lightspeed device works. **Not supported:** G435 headset over its LIGHTSPEED dongle ([why, and Bluetooth](docs/vendor-protocols.md#g435-not-supported-over-the-lightspeed-dongle)) | Experimental: not yet tested on hardware |
| **Razer** | Wireless mice and other Razer devices that answer the Razer battery command, through the dongle or the cable | Experimental: not yet tested on hardware |
| **MCHOSE** | Headsets on the "BLK" dongles: V9 PRO (verified); V9, S9 PRO, G9 PRO, X9, G9 (same protocol, untested) | Supported (built-in profile) |
| **DELUX** | Mice on the "2.4G 8K HS Receiver" | Supported (built-in profile) |
| **Attack Shark** | Mice on the "2.4G Wireless Device" receiver (`1D57:FA60`) | Supported (built-in profile). If yours always shows 10% or less, see [level scale](docs/hid-profiles.md#attack-shark-level-scale) |
| **Ajazz** | AJ139 V2 / V2 MC mouse, through the 2.4 GHz receiver or the cable (not over Bluetooth: the mouse does not report its battery there) | Experimental: not yet tested on hardware |
| **Ajazz / Inphic** | Mice on the "Wireless-Receiver" 2.4 GHz receiver (`249A:5C2F`), including the Inphic IN9 series (not over the cable) | An Ajazz owner confirmed that the mouse shows up; exact model and level not yet compared with the vendor software. Inphic not tested with BatteryBar |
| **Headsets via [HeadsetControl](https://github.com/Sapd/HeadsetControl)** | Many SteelSeries, Logitech, HyperX, Corsair, ... headsets | Supported if `headsetcontrol.exe` is next to BatteryBar or on `PATH` |
| **Standard HID** (any brand) | Devices that report the HID *Battery Strength* usage | Supported |
| **Corsair** wireless (Slipstream / iCUE) | | Not yet: the protocol could not be confirmed from public sources (see [docs/vendor-protocols.md](docs/vendor-protocols.md#corsair-not-supported-yet)) |

**Missing a device?** Most 2.4 GHz dongles use a proprietary protocol that differs from vendor to vendor. If yours is missing, see [Adding a device](#adding-a-device).

## Install

1. Download the latest release from [Releases](https://github.com/ThiagoArcoverde/BatteryBar/releases):
   - `BatteryBar-win-x64.zip` (about 0.3 MB) needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0):

     ```powershell
     winget install Microsoft.DotNet.DesktopRuntime.10
     ```

   - `BatteryBar-win-x64-standalone.zip` (about 65 MB) runs with nothing else installed.
   - ARM64 builds (`win-arm64`) are also available.
   - `SHA256SUMS.txt` lets you verify the downloads.
2. Extract the zip to a folder you will keep and run `BatteryBar.exe`. The first run opens the settings window.
3. Optional, in the settings:
   - *Start with Windows* starts BatteryBar when you sign in, without opening the window;
   - *Show in Start menu* adds a shortcut, so you can find BatteryBar in Windows search and pin it.

If you move the folder later, turn both options off and on again so they point to the new place.

**Updating:** *Check now* in the settings tells you whether there is a new version, and *Install* downloads it, checks it against `SHA256SUMS.txt`, replaces `BatteryBar.exe` and restarts it. If the new version does not start, the current one is put back. Turn on *Check for updates automatically* to have BatteryBar look once a day; it never installs anything by itself.

When BatteryBar cannot write to its own folder, the settings link to the release instead. To update by hand, exit BatteryBar, replace `BatteryBar.exe` with the one from the new zip and start it again. Either way your settings, *Start with Windows* and the Start menu shortcut are kept.

**Uninstall:** turn off *Start with Windows* and *Show in Start menu*, exit BatteryBar from its tray menu and delete its folder and `%APPDATA%\BatteryBar`.

## Usage

- **Open BatteryBar again** (from the Start menu or `BatteryBar.exe`) to show the settings window. Only one copy keeps running.
- **Can't see the icon?** Windows 11 may hide it under the `^` arrow next to the clock. Drag it to the taskbar, or turn it on in *Settings → Personalization → Taskbar → Other system tray icons*.
- **Left-click** a battery icon to open the settings. **Right-click** it for the menu: *Refresh now*, *Settings*, *Exit*. When a new version is known, the menu also says so.
- **Hover** over an icon to see the device name, its exact level and when it was last read.
- In **Settings** you can:
  - choose for each device whether it shows in the taskbar, whether it alerts, its own threshold and its type (icon);
  - turn all alerts on or off and set the default threshold;
  - pick the theme, the percentage size on the tray icons (*Small*, *Large* or *Number only*), the polling interval, whether BatteryBar starts with Windows and whether it shows in the Start menu;
  - check for a new version, now or automatically once a day, and install it.

| File | What it holds |
|---|---|
| `%APPDATA%\BatteryBar\settings.json` | All settings |
| `%APPDATA%\BatteryBar\updates.json` | When updates were last checked and the latest version seen |
| `%APPDATA%\BatteryBar\profiles\*.json` | Your own HID profiles (loaded before the built-in ones) |
| `%APPDATA%\BatteryBar\hid-devices.txt` | Written by *Export HID report*, for bug reports |

## Adding a device

1. **Bluetooth:** if Windows shows the battery, BatteryBar does too. If Windows doesn't show it, the device does not report its battery over Bluetooth.
2. **A 2.4 GHz dongle from another brand:** BatteryBar can learn it from a small JSON **profile**, with no code change. A profile can either send a request and read the answer, or listen for reports the device sends on its own. [docs/hid-profiles.md](docs/hid-profiles.md) documents the format and how to find a device's protocol.
3. If you can't find the protocol, [open an issue](https://github.com/ThiagoArcoverde/BatteryBar/issues) and attach the report from *Settings → Missing a device? → Export HID report*.

## Build from source

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
dotnet test
dotnet run --project src/BatteryBar
```

To publish the same way the release workflow does:

```powershell
dotnet publish src/BatteryBar -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o artifacts/win-x64
```

Releases are built by GitHub Actions when a `v*` tag is pushed (`.github/workflows/release.yml`).

## How it works

BatteryBar asks several **providers** for readings and merges them by device. The most specific provider wins:

1. **HID profiles**: vendor protocols described in JSON (`profiles/`).
2. **Logitech HID++ 2.0** and **Razer**: native implementations of those protocols.
3. **HeadsetControl**: an optional external CLI.
4. **Standard HID**: the *Battery Strength* usage.
5. **Bluetooth**: the battery level Windows already keeps for connected Bluetooth devices.

BatteryBar only **writes** to a device when it knows the protocol: a matching profile, or the Logitech and Razer read commands. Everything else is only read.

```
src/
  BatteryBar.Core/   domain: readings, settings, alerts, device types, HID protocols and their providers (no Windows APIs)
  BatteryBar/        WPF app: tray icons, settings window, Windows-only providers, Win32 HID/SetupAPI interop
tests/
  BatteryBar.Core.Tests/   xUnit tests, including decoding of reports captured from real devices
profiles/            built-in device profiles (embedded in the executable)
docs/                architecture, updates, profile format, vendor protocols
```

More: [docs/architecture.md](docs/architecture.md) · [docs/updates.md](docs/updates.md) · [docs/hid-profiles.md](docs/hid-profiles.md) · [docs/vendor-protocols.md](docs/vendor-protocols.md)

## Privacy

BatteryBar reads your devices locally. It has no telemetry and no account, and it stores only its settings and the state of the update check in `%APPDATA%\BatteryBar`.

As installed, it makes no network request on its own. It contacts GitHub, and only GitHub, in three cases:

- when you click *Check now*;
- when you click *Install*, to download the new version;
- at most once a day, if you turn on *Check for updates automatically* (off by default).

Those requests carry only the app name and version. GitHub sees your IP address, as with any request. Details: [docs/updates.md](docs/updates.md).

## Contributing

Issues and pull requests are welcome. Profiles for new devices are the most valuable contribution: a single JSON file, no code. Please include:

- the device name and its `VID:PID`;
- how you found the protocol;
- a short test: what the vendor software showed compared with what BatteryBar showed.

Reports from Logitech, Razer and Ajazz AJ139 V2 owners are especially useful while that support is experimental.

## Credits

The vendor protocols are implemented from the documentation and source of these open-source projects:

- [Solaar](https://github.com/pwr-Solaar/Solaar) (Logitech HID++)
- [OpenRazer](https://github.com/openrazer/openrazer) (Razer)
- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (headsets, used as an optional external tool)

## License

[MIT](LICENSE) © 2026 Thiago Arcoverde
