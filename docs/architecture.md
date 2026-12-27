# Architecture

```
src/BatteryBar.Core   domain, ports and the portable providers, no Windows dependency (net10.0)
src/BatteryBar        WPF + tray app: Windows adapters and UI (net10.0-windows)
tests/                 xUnit tests for Core, with a fake HID adapter for the providers
profiles/              built-in HID profiles, embedded in the executable
```

CI builds and tests Core on Windows, Linux and macOS, and the whole solution on Windows.

## Platform decisions

- **UI:** WPF stays on Windows, where it needs no dependency and keeps the download at about 0.3 MB. Other platforms get their own app project on top of Core. Its toolkit is chosen with the Linux version ([#10](https://github.com/ThiagoArcoverde/BatteryBar/issues/10)); [Avalonia](https://avaloniaui.net/) is the main candidate.
- **HID library:** none. Each platform implements the HID port with its own API: Win32 today, `hidraw` and IOKit later.
- **Tray, notifications, autostart and theme** have no port yet. With a single implementation its shape would be a guess, so those ports come with the second platform.

## Core

- `BatteryReading`: one level from one device (id, name, percent, source, charging).
- `IBatteryProvider`: port implemented by every source.
- `BatteryMonitor`: reads providers in priority order, merges readings by device id (the first provider wins), isolates a failing provider and evaluates alerts. The UI owns the polling timer.
- `LowBatteryAlerts`: alerts once when a device reaches its threshold, re-arms only after it climbs `RearmMargin` (5) points above it.
- `AppSettings` / `ISettingsStore`: global threshold, per-device overrides, theme, poll interval, autostart.
- `LaunchPolicy`: what a launch shows (nothing, the settings, or the settings with the first-run hint) and the format of the autostart command.
- `UpdateChecker`: the once-a-day update check, with `IReleaseSource` and `IUpdateStateStore` as ports.
- `ExecutableSwap`: replaces the running executable with a new version, or puts it back. See [updates.md](updates.md).
- `HidBatteryProfile`: declarative vendor protocol (request bytes, response match, battery byte) and its decoding.
- `HidProfileFile`: checks a profile file completely and names the first field that cannot work. A profile that failed only when it met its device would take the others down with it.
- `ProfileCatalog`: the profiles in use, user files before the built-in ones, and installing and removing them. Files that did not change keep their profile instances on a reload, so `ProfileHidBatteryProvider` only restarts the devices whose profile is another one.
- `ConnectedDevice`, `ReplugDetector`, `SupportRequest`: the *Add device* flow: one entry per device, which one was unplugged and plugged back in, and the text of the request.
- `DeviceListener`, `CapturedReports`, `LevelSearch`, `BatteryDetection`: the detection step of that flow. `LevelSearch` is a pure function over the captured reports; `BatteryDetection` keeps the candidates between two levels. See [hid-profiles.md](hid-profiles.md#detection).
- `IHidPort`: port to the HID devices of the platform (see below).
- `ProfileHidBatteryProvider`, `LogitechBatteryProvider`, `RazerBatteryProvider`: the providers that need nothing but the HID port.
- `HeadsetControlOutput`: parser for `headsetcontrol -b -o json`.

## HID port

`IHidPort` lists the HID collections (`HidCollection`) and opens one as an `IHidChannel`, which reads and writes reports asynchronously and gets and sets feature reports.

- `HidCollection.Path` is opaque outside the adapter. `InterfaceKey` is equal for the collections of one interface; the Logitech provider uses it to pair the long and short report collections.
- `HidAccess` says what the collection is opened for: `Listen` (input reports only, never asks for write access), `Exchange` (reads stay pending while reports are written) or `Control` (output and feature reports, no input).
- `Open` returns null when the collection cannot be opened, feature calls return false when the device refuses them, and reads and writes throw `IOException` when the device is gone.

Core decides which collections are opened and written to: only those with a matching profile, or that speak the Logitech or Razer protocol. `WriteSafetyTests` covers it.

The one exception is detection, which the user starts for one device: `DeviceListener` opens its collections with `Listen`, so it cannot write, and skips the pointer, mouse, keyboard and keypad ones (`0001/0001`, `0001/0002`, `0001/0006`, `0001/0007`). `DeviceListenerTests` covers it.

## Device ids

Providers that see the same physical device must produce the same id so it is merged instead of shown twice:

- USB / 2.4 GHz: `usb:<vid>:<pid>` (HID profile, HID standard and HeadsetControl).
- Bluetooth: `bt:<container id>`, since one headset exposes several device nodes in one PnP container.

## Windows adapters

| Adapter | API |
|---|---|
| `WindowsHid` (HID port) | SetupAPI + `hid.dll`, async `FileStream` over an overlapped HID handle (`Listen`, `Exchange`) or a synchronous handle (`Control`) |
| `HeadsetControlProvider` | external process, only if `headsetcontrol.exe` is found |
| `StandardHidBatteryProvider` | `HidP_GetValueCaps` / `HidP_GetUsageValue` for usage page 0x06, usage 0x20 |
| `BluetoothBatteryProvider` | SetupAPI device property `{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2` (DEVPKEY_Bluetooth_Battery) |

Windows keeps a paired Bluetooth device and its last battery level after it disconnects, so `BluetoothBatteryProvider` also reads the connection state of each device:

- Classic: `fConnected` from `BluetoothFindFirstDevice` / `BluetoothFindNextDevice` (`bthprops.cpl`), matched by address, without starting an inquiry.
- LE: device property `{83DA6326-97A6-4088-9453-A1923F573B29} 15` of the `BTHLE\DEV_` node. It is not in the SDK headers. The documented alternatives do not fit: the Win32 Bluetooth API ignores LE, an unfiltered association endpoint query blocks for about a minute, and `BluetoothLEDevice` needs WinRT.

`BluetoothConnection.ShouldReport` (Core) decides: any connected node reports the device, otherwise any disconnected node skips it, and a device whose state is unknown is still reported.

Everything uses P/Invoke into Windows DLLs: no NuGet packages and no WinRT projection, which keeps the framework-dependent executable under 1 MB.

## Launching

| Launch | Result |
|---|---|
| Another instance is running | `SingleInstance` signals it to open or focus the settings window, then the new process exits. With `--background` it just exits |
| `--background` (the *Start with Windows* entry) | Tray icons only |
| `--updated <token>` (started by an update) | Tray icons only with `--background`, otherwise the settings window |
| No settings file yet (first run) | Settings window with the hint on keeping the icon visible; the settings file is then created |
| Any other launch | Settings window |

Versions up to 0.3.0 wrote the Run entry without `--background`. When such an entry points to the running executable, `StartupRegistration.MigrateLegacyEntry` rewrites it and that one launch stays silent, because it cannot be told apart from Windows signing in.

The Start menu shortcut (`StartMenuShortcut`, `IShellLinkW`) is not a setting: the switch reflects whether the `.lnk` file exists.

## UI

- `TrayController`: one `NotifyIcon` per device, a placeholder icon when none; balloon tips become Windows notifications.
- `TrayIconRenderer`: paints the device glyph and the percentage at the current DPI's small-icon size (manifest is PerMonitorV2) and picks colors from the taskbar theme (`SystemUsesLightTheme`). Where the digits go and how big they are, for each *Percentage size*, is computed by `PercentLayout` in Core. *Number outline* (none, thin, normal or thick) applies to every size; until the user picks one, only *Number only* is outlined, because in the other sizes the outline hides part of the glyph.
- `UpdateController`: runs the update checks and installs and tells the tray menu and the settings window what to show.
- `SettingsWindow`: WPF with the built-in Fluent theme (`ThemeMode`), saved on every change.
- `AddDeviceWindow`: the *Add device* flow, opened over the settings, and the check of a detected profile. It shows a new profile as working only after a reading made with it.
