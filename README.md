<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
  <img src="docs/images/banner-light.png" alt="BatteryBar: battery levels of your wireless peripherals, right in the Windows taskbar" width="100%">
</picture>

[![CI](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml/badge.svg)](https://github.com/ThiagoArcoverde/BatteryBar/actions/workflows/ci.yml) [![Latest release](https://img.shields.io/github/v/release/ThiagoArcoverde/BatteryBar?color=2FA36B)](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest) [![Downloads](https://img.shields.io/github/downloads/ThiagoArcoverde/BatteryBar/total?color=2FA36B)](https://github.com/ThiagoArcoverde/BatteryBar/releases) [![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)](#install) [![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0) [![License: MIT](https://img.shields.io/badge/license-MIT-green.svg)](LICENSE)

**[Download](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest)** · [Supported devices](#supported-devices) · [How it works](#how-it-works) · [Leia em português](README.pt-BR.md)

</div>

Your mouse, headset, keyboard and controller each have their own battery, and often their own app just to show it. BatteryBar replaces that with **one small icon per device next to the clock**, and warns you before a battery runs out.

It is a single small executable: no installer, no background service, no account and no telemetry.

## Screenshots

| Your devices | Alerts and settings |
|:---:|:---:|
| <picture>  <source media="(prefers-color-scheme: dark)" srcset="docs/images/devices-dark.png">  <img src="docs/images/devices-light.png" alt="Settings window listing a mouse, a headset, a keyboard and a controller with their battery levels" width="400"></picture> | <picture>  <source media="(prefers-color-scheme: dark)" srcset="docs/images/settings-dark.png">  <img src="docs/images/settings-light.png" alt="Alerts, theme, percentage size, polling interval, startup and update settings" width="400"></picture> |

<sub>The real app with sample devices.</sub>

## Features

- **One icon per device**, drawn like the system's own, with the percentage on it. Hover for the name, the exact level and the time of the last reading.
- **Colors at a glance:** red is low, amber is medium, blue is high and green is charging.
- **Low battery alerts**, with one limit for everything or a limit per device. Each discharge alerts once, so a level hovering around the limit does not spam you.
- **Many sources:** Bluetooth, standard HID, Logitech and Razer protocols, and JSON profiles for other 2.4 GHz dongles.
- **Add a missing device** with [detection or a guided request](#adding-a-device), or teach it a new dongle with a small [JSON profile](docs/hid-profiles.md).
- **Light on your PC:** the main download is about 0.2 MB and has no third-party dependencies. You choose how often it reads the batteries, from 30 seconds to 5 minutes.
- **Updates from the app**, checked against the published hash, with the previous version restored if the new one does not start.
- **Light and dark themes**, in English and Portuguese, following Windows.

Pick the size of the percentage that suits your screen:

<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/percentage-size-dark.png">
  <img src="docs/images/percentage-size-light.png" alt="The three percentage sizes: Small, Large and Number only" width="100%">
</picture>

</div>

## Install

1. **Download** the zip for your PC from the [latest release](https://github.com/ThiagoArcoverde/BatteryBar/releases/latest):

   | File | Size | When to use it |
   |---|---|---|
   | `BatteryBar-win-x64.zip` | 0.2 MB | You have, or can install, the .NET 10 Desktop Runtime |
   | `BatteryBar-win-x64-standalone.zip` | 64 MB | You want it to run with nothing else installed |
   | `BatteryBar-win-arm64*.zip` | | The same two options for ARM64 PCs |

   To install the runtime for the smaller download:

   ```powershell
   winget install Microsoft.DotNet.DesktopRuntime.10
   ```

2. **Extract** it to a folder you will keep, such as `%LOCALAPPDATA%\Programs\BatteryBar`.
3. **Run** `BatteryBar.exe`. The first run opens the settings window. Turn on *Start with Windows* and *Show in Start menu* there if you want them.
4. **Keep the icons visible:** Windows 11 may hide them under the `^` arrow next to the clock. Drag them to the taskbar.

<details>
<summary><b>Verify the download, update or uninstall</b></summary>

**Verify:** compare the result with the line for your file in `SHA256SUMS.txt`, on the release page.

```powershell
Get-FileHash .\BatteryBar-win-x64.zip -Algorithm SHA256
```

**Update:** in *Settings → General*, *Check now* looks for a new version and *Install* downloads it, checks its hash and restarts BatteryBar. Versions before 0.6.0 cannot do that, and neither can a copy in a folder it cannot write to: exit BatteryBar, replace `BatteryBar.exe` with the one from the new zip and start it again. Your settings are kept.

**Move the folder:** turn *Start with Windows* and *Show in Start menu* off and on again, so they point to the new place.

**Uninstall:** turn both options off, exit BatteryBar from its tray menu, and delete its folder and `%APPDATA%\BatteryBar`.

</details>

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
| **HyperX** | Pulsefire Haste Wireless mouse (first version), through the 2.4 GHz receiver (`03F0:028E`) or the cable | An owner confirmed that the mouse shows up; level not yet compared with the vendor software |
| **Headsets via [HeadsetControl](https://github.com/Sapd/HeadsetControl)** | Many SteelSeries, Logitech, HyperX, Corsair, ... headsets | Supported if `headsetcontrol.exe` is next to BatteryBar or on `PATH` |
| **Standard HID** (any brand) | Devices that report the HID *Battery Strength* usage | Supported |
| **Corsair** wireless (Slipstream / iCUE) | | Not yet: the protocol could not be confirmed from public sources (see [docs/vendor-protocols.md](docs/vendor-protocols.md#corsair-not-supported-yet)) |

**Is yours missing?** Most 2.4 GHz dongles use a protocol of their own. See [Adding a device](#adding-a-device).

## Usage

| To | Do this |
|---|---|
| Open the settings | Left-click a battery icon, or open BatteryBar again |
| Read the batteries now, or exit | Right-click a battery icon |
| Hide a device, or change its icon or alert limit | *Settings → Peripherals* |
| Change the default limit, or turn all alerts off | *Settings → Alerts* |
| Add a device, or remove a profile you added | *Settings → Missing a device?* |
| Change the theme, the percentage size, the number outline or the polling interval | *Settings → General* |

<details>
<summary><b>Where BatteryBar keeps its files</b></summary>

| File | What it holds |
|---|---|
| `%APPDATA%\BatteryBar\settings.json` | All settings |
| `%APPDATA%\BatteryBar\updates.json` | When updates were last checked and the latest version seen |
| `%APPDATA%\BatteryBar\profiles\*.json` | Profiles you added (used before the built-in ones) |
| `%APPDATA%\BatteryBar\hid-devices.txt` | Written by *Export HID report*, for bug reports |

</details>

## Troubleshooting

<details>
<summary><b>I can't see any icon</b></summary>

Look under the `^` arrow next to the clock and drag the icon to the taskbar, or turn it on in *Settings → Personalization → Taskbar → Other system tray icons*. An icon with a "?" means that BatteryBar is running but found no device.

</details>

<details>
<summary><b>My device does not show up</b></summary>

- **Bluetooth:** if Windows shows the battery in *Settings → Bluetooth & devices*, BatteryBar does too. If Windows does not show it, the device does not report it over Bluetooth.
- **2.4 GHz dongle:** check the table above. Wake the device up and choose *Refresh now*, because many dongles only answer while the device is on.
- Still nothing? See [Adding a device](#adding-a-device).

</details>

<details>
<summary><b>The level differs from the vendor's app</b></summary>

Some devices only report in coarse steps. If the difference is large, [open an issue](https://github.com/ThiagoArcoverde/BatteryBar/issues) with both values. For Attack Shark mice stuck at 10% or less, see [level scale](docs/hid-profiles.md#attack-shark-level-scale).

</details>

<details>
<summary><b>Windows warns about an unknown publisher</b></summary>

The executable is not code-signed, so SmartScreen may warn you on the first run. You can [verify the download](#install) against the published hash, or [build it yourself](#build-from-source).

</details>

## Adding a device

Open *Settings → Missing a device? → Add device*. No file to write and no protocol to know:

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/add-device-dark.png">
  <img src="docs/images/add-device-light.png" alt="Add device: choose the device from a list, check and send the support request, and see the battery level once the profile is added" width="100%">
</picture>

1. **Choose your device.** Not sure which one it is? Unplug it, plug it back in, and BatteryBar finds it.
2. **Try to detect it.** Type the battery level that the vendor's software shows. BatteryBar listens to the device for three minutes and looks for that level. It never sends anything to it. This only works for devices that report their level on their own.
3. **Not found? Ask for support.** BatteryBar writes the request and shows it before anything is sent: only the chosen device, no serial numbers. What the device sent is only included if you choose so. You send the request from your browser, or copy it.
4. **Add the profile you receive.** Drop the file on the window or paste its text. It works right away. If the profile sends commands to the device, BatteryBar asks you first.

A detected profile starts as *being tested*, because an equal number can be a coincidence. Once the level changes, choose *Check* next to it in the settings: confirm it if it still matches, or discard it. You can share a confirmed profile so that others get it too.

Some devices do not report their battery at all, so not every request ends in a profile.

### Writing a profile

A **profile** is a small JSON file that says which device to talk to, what to ask and where the battery is in the answer:

```json
{
  "name": "Example Wireless Headset",
  "kind": "headset",
  "vendorId": "0x1234",
  "productIds": ["0x5678"],
  "request": { "type": "output", "data": "06 B0" },
  "response": { "type": "input", "match": "06 ?? B0", "batteryOffset": 3 }
}
```

[docs/hid-profiles.md](docs/hid-profiles.md) documents the format and how to find a device's protocol. Only send commands you know to be read commands.

## How it works

BatteryBar asks several **providers** for readings and merges them by device. The most specific one wins, because it knows the most:

```mermaid
flowchart LR
    P["HID profiles (JSON)"] --> M
    L["Logitech HID++ 2.0"] --> M
    R["Razer"] --> M
    H["HeadsetControl (optional)"] --> M
    S["Standard HID"] --> M
    B["Bluetooth"] --> M
    M["Battery monitor: merges by device"] --> T["Tray icons"]
    M --> A["Low battery alerts"]
    M --> W["Settings window"]
```

Some decisions behind the code:

- **Ports and adapters.** The rules, the protocols and the HID providers live in a portable core with no Windows APIs. Windows is an adapter, and CI builds and tests the core on Linux and macOS too.
- **Careful with your hardware.** BatteryBar only writes to a device when it knows the protocol: a matching profile, or the Logitech and Razer read commands. Everything else is only read.
- **Protocols are data.** A new dongle is usually a JSON file, tested against reports captured from a real device or built from the documented protocol.
- **Updates that can go back.** The new version has to report that it is running before the old one exits; otherwise the old one is put back.
- **No NuGet packages in the app.** HID, SetupAPI and Bluetooth are called directly.

```
src/
  BatteryBar.Core/   portable: readings, alerts, protocols, HID providers, updates
  BatteryBar/        Windows app: tray icons, settings window, Win32 adapters
tests/               xUnit tests for the core
profiles/            built-in device profiles (embedded in the executable)
docs/                architecture, updates, profile format, vendor protocols
```

Read more: [architecture](docs/architecture.md) · [updates](docs/updates.md) · [HID profiles](docs/hid-profiles.md) · [vendor protocols](docs/vendor-protocols.md)

## Build from source

Requires Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/ThiagoArcoverde/BatteryBar.git
cd BatteryBar
dotnet test
dotnet run --project src/BatteryBar
```

<details>
<summary><b>Publish the same way the releases do</b></summary>

```powershell
dotnet publish src/BatteryBar -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o artifacts/win-x64
```

GitHub Actions builds the releases when a `v*` tag is pushed ([release.yml](.github/workflows/release.yml)).

</details>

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

Planned: [Linux](https://github.com/ThiagoArcoverde/BatteryBar/issues/10) and [macOS](https://github.com/ThiagoArcoverde/BatteryBar/issues/11) support.

**If BatteryBar is useful to you, a star helps other people find it.**

## Credits

The vendor protocols are implemented from the documentation and source of these open-source projects:

- [Solaar](https://github.com/pwr-Solaar/Solaar) (Logitech HID++)
- [OpenRazer](https://github.com/openrazer/openrazer) (Razer)
- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (headsets, used as an optional external tool)

## License

[MIT](LICENSE) © 2026 [Thiago Arcoverde](https://github.com/ThiagoArcoverde)
