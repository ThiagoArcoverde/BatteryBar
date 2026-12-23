# Vendor protocols

BatteryBar talks to some vendors' devices directly. Only **read** commands are sent. The protocols are implemented from public open-source projects, not from vendor documentation.

## Logitech: HID++ 2.0

Reference: [Solaar](https://github.com/pwr-Solaar/Solaar) (`lib/logitech_receiver/hidpp20.py`, `common.py`).

- Collections on usage page `FF00`: usage 1 = short reports (ID `0x10`, 7 bytes), usage 2 = long reports (ID `0x11`, 20 bytes). Requests go out as long reports; replies and receiver errors are read from both.
- Request: `11 <device> <feature index> <function << 4 | software id> <params>`. BatteryBar uses software id `0x0A`. The device index is `FF` for a device plugged in directly, and `1..6` for devices paired to a receiver.
- Feature lookup: root feature (index 0), function 0, params = feature id (2 bytes). The reply's first byte is the index, and 0 means unsupported.
- Errors: `xx <device> FF <feature index> <function|sw> <code>` (HID++ 2.0) or `10 <device> 8F ...` (HID++ 1.0, from the receiver when no device answers).
- Battery features, tried in order:
  - `0x1004` UNIFIED_BATTERY, function 1: `[percent, level flags, status]`. When the percentage is 0, the level flags are used instead: 8 = 90%, 4 = 50%, 2 = 20%, 1 = 5%.
  - `0x1000` BATTERY_STATUS, function 0: `[percent, next level, status]`.
  - `0x1001` BATTERY_VOLTAGE, function 0: `[mV high, mV low, flags]`. Flag bit 7 = charging; when charging, low bits `01` = full. The percentage comes from Solaar's discharge curve.
- Status values: 0 discharging, 1 recharging, 2 almost full, 3 full, 4 slow recharge, 5-7 errors (no reading).
- Name and type: feature `0x0005` DEVICE_NAME. Function 0 returns the name length, function 1 returns the name in chunks, and function 2 returns the device type (0 keyboard, 3 mouse, 8 headset, ...).

## Razer

Reference: [OpenRazer](https://github.com/openrazer/openrazer) (`driver/razercommon.*`, `razerchromacommon.c`, `razermouse_driver.*`).

- One 90-byte report, exchanged as feature report 0 (91-byte buffer on Windows). Its fields are: status, transaction id, remaining packets (2), protocol type, data size, command class, command id, 80 arguments, CRC, reserved.
- CRC: XOR of report bytes 2..87.
- Battery level: class `0x07`, command `0x80`, data size 2. The reply has the level 0-255 in `arguments[1]`.
- Charging: class `0x07`, command `0x84`. The reply has 0 or 1 in `arguments[1]`.
- Reply status: 1 busy, 2 success, 3 failure, 4 timeout, 5 not supported. Wireless receivers stay busy while they relay the command, so BatteryBar retries the read after 60, 150 and 400 ms.
- Transaction id depends on the model generation: `0x1F` (most current models), `0x3F` (e.g. DeathAdder V2 Pro, Lancehead Wireless), `0xFF` (e.g. Viper Ultimate, Mamba Wireless). BatteryBar tries them in that order and remembers the one that answers.

## Corsair (not supported yet)

Current Corsair wireless devices (Slipstream, iCUE) use the "Bragi" protocol. In public sources we could confirm the property ids (battery level `0x0F`, battery status `0x10`) and the GET packet (`08 02 <property> 00`). We could not confirm how devices behind a dongle are addressed, the report format on Windows, or the meaning of the status values. Rather than send unverified commands to hardware, Corsair waits for a device to test with. Many Corsair **headsets** already work through [HeadsetControl](https://github.com/Sapd/HeadsetControl).

## Inphic HS6219 receivers (not supported yet)

Many other Inphic mice (A1, A9, the DR series, F8, F9, ...) use an HS6219 receiver (`32C2:0027`), which speaks a different protocol from the `249A:5C2F` one. Third-party projects document a status read and report testing it on hardware:

- Collection on usage page `FF0F`, usage `0x01`, report ID `0x0E`: 16-byte output report, 32-byte input report.
- Request: `0E 20`, zero-padded. The answer starts with `0E 20`, and the receiver also sends it on its own when the link goes up or down.
- Byte 8 (report ID is byte 0): bits 0-6 = level 0-100, bit 7 = charging. Byte 9: bit 7 = mouse online. While the mouse is offline, the level byte can still read 100.

Sources: [open-inphic-driver protocol notes](https://github.com/BruceZhang1993/open-inphic-driver/blob/HEAD/docs/x9-pro-protocol.en.md) (MIT, verified on an X9 PRO), [inphic-mouse-linux-config](https://github.com/helberadrian/inphic-mouse-linux-config) (MIT, tried on a YC-CYBER) and a [DEXP GS Flare capture](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/4205) on the same receiver.

There is no built-in profile because the [profile format](hid-profiles.md) cannot express this answer: it has no bit masks, so it can neither separate the charging bit from the level nor test the online bit while the other bits of byte 9 vary. Support needs masks in the format or a dedicated provider, and an owner to test it.
