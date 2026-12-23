# Architecture

```
src/BatteryBar.Core   domain and ports, no Windows dependency (net10.0)
src/BatteryBar        WPF + tray app: Windows adapters and UI (net10.0-windows)
tests/                 xUnit tests for Core
profiles/              built-in HID profiles, embedded in the executable
```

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
- `HeadsetControlOutput`: parser for `headsetcontrol -b -o json`.

## Device ids

Providers that see the same physical device must produce the same id so it is merged instead of shown twice:

- USB / 2.4 GHz: `usb:<vid>:<pid>` (HID profile, HID standard and HeadsetControl).
- Bluetooth: `bt:<container id>`, since one headset exposes several device nodes in one PnP container.

## Windows adapters

| Provider | API |
|---|---|
| `ProfileHidBatteryProvider` | SetupAPI + `hid.dll`, async `FileStream` over an overlapped HID handle |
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
- `TrayIconRenderer`: paints the device glyph and the percentage at the current DPI's small-icon size (manifest is PerMonitorV2) and picks colors from the taskbar theme (`SystemUsesLightTheme`). Where the digits go and how big they are, for each *Percentage size*, is computed by `PercentLayout` in Core.
- `UpdateController`: runs the update checks and installs and tells the tray menu and the settings window what to show.
- `SettingsWindow`: WPF with the built-in Fluent theme (`ThemeMode`), saved on every change.
