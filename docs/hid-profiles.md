# HID battery profiles

Many 2.4 GHz dongles only report their battery when the vendor software asks with a proprietary command. A profile describes that exchange in JSON so BatteryBar can do the same, with no code change.

BatteryBar only ever **writes** to a device that matches a profile. Devices without a profile are only read.

## Where profiles live

- Built-in: `profiles/*.json` in this repository, embedded into the executable.
- User: `%APPDATA%\BatteryBar\profiles\*.json`. They come first, so a user file overrides a built-in one for the same device.

The easiest way to add one is *Settings → Missing a device? → I have a profile*: choose the file, drop it on the window, or paste its text. BatteryBar checks it, says what is wrong if it cannot be used, and asks before adding a profile that:

- has a `request`, since it sends commands to the device;
- replaces one you added before for the same device (the old file goes to the Recycle Bin);
- overrides a built-in one.

It is used right away. *Added by you* lists the user profiles with their state, and removes them.

You can also edit the files yourself (*open profiles folder*). Click *Refresh now* at the top of the settings to read them again; no restart needed.

A file with any invalid value is not used at all, and *Added by you* names the field.

## Format

A file holds one profile or an array of them. Comments and trailing commas are allowed. Numbers written as strings are hexadecimal (`"0x291D"` or `"291D"`).

```jsonc
{
  "name": "Example Wireless Headset",          // optional, otherwise the USB product string
  "kind": "headset",                           // optional icon: mouse, keyboard, headset, controller, speaker, pen, phone
  "vendorId": "0x1234",
  "productIds": ["0x5678"],                    // dongle PIDs that speak this protocol
  "usagePage": "0xFF00",                       // optional: picks the HID collection (interface)
  "usage": "0x0001",                           // optional
  "request": {                                 // optional: omit for devices that push the battery on their own
    "type": "output",                          // "output" (interrupt OUT) or "feature" (SET_REPORT)
    "data": "06 B0"                            // first byte = report ID (00 if none); zero-padded to the report length
  },
  "response": {
    "type": "input",                           // "input" (interrupt IN) or "feature" (GET_REPORT)
    "match": "06 ?? B0",                       // prefix identifying the answer, from the report ID byte; ?? = any byte
    "batteryOffset": 3,                        // index of the battery byte, 1 or more: index 0 is the report ID
    "batteryMax": 100,                         // raw value meaning 100%, up to 255 (100, 255, 4, ...); values above it are ignored
    "batteryMin": 0,                           // values below it mean "unknown"
    "statusOffset": 4,                         // optional status byte
    "chargingStatus": ["03"],                  // status values meaning charging (level kept from the last report if missing)
    "fullStatus": ["04"],                      // status values meaning plugged in and full: shown as 100%
    "ignoreStatus": ["1A"]                     // status values where the level is meaningless (asleep, off)
  },
  "timeoutMs": 1000,                           // request/response only
  "maxAgeSeconds": 600                         // pushed reports only: after this long without one the device is hidden
}
```

## Detection

*Settings → Missing a device? → Add device* can create a profile for a device that **pushes** its level. The user types the level the vendor software shows, and BatteryBar listens to the device for three minutes. It never sends anything, and it skips the collections with pointer movement and keystrokes.

Then it looks for a byte with that level, on the 0-100 scale first and then on 0-255, 0-10 and 0-4:

- The same report has to arrive at least twice, and every report with the same bytes before the level has to agree. The level may only drop by one point, at the end, or be 0 (unknown).
- Bytes before the level that change, such as a counter, become `??` in `match`, two at most.
- **One match:** the user compares it with the vendor software and adds it. **Several:** nothing is saved, and the search is repeated at another level. Only the candidates are remembered in between, and only while BatteryBar is running. **None:** support request.

Limits of a detected profile: it does not know the charging state, and since `match` has every fixed byte before the level, it may give no reading while a status byte has another value, such as while charging. Add `statusOffset` and `??` by hand if you know them.

### Profiles being tested

A detected profile is saved as `<name>.testing-<level>.json`, where `<level>` is the one it was found at. BatteryBar uses it like any other, and marks it as being tested. *Check* in *Added by you* confirms it, only when the level is another one, or discards it. Confirming removes `.testing-<level>` from the file name. The content does not change.

## Finding the protocol

1. *Settings → Missing a device? → export HID report* lists every HID collection with its VID:PID, usage page and report sizes. Vendor protocols live on usage pages `FF00`–`FFFF`.
2. Capture what the vendor software sends while it shows the battery:
   - [USBPcap](https://desowin.org/usbpcap/) + [Wireshark](https://www.wireshark.org/) on Windows, filter `usbhid` or `usb.transfer_type == 0x01`; or
   - if the vendor has a web configurator (WebHID), the browser DevTools (`navigator.hid` calls) show the exact reports.
3. Look for a short OUT/SET_REPORT followed by an IN/GET_REPORT where one byte tracks the battery (compare at two different charge levels and while charging).
   If the device pushes its level, [detection](#detection) does this for you.
4. Write the profile, add it and compare with the vendor software.

Only send commands you saw the vendor software send: unknown commands can change device settings or firmware state.

Without `request`, BatteryBar keeps the collection open read-only and decodes every input report it pushes; the tray updates as soon as the level changes.

## Built-in profiles

| File | Devices | Mode | Status |
|---|---|---|---|
| `mchose-blk-headsets.json` | MCHOSE V9 PRO (291D:385D); V9, S9 PRO, G9 PRO, X9 (3837:6045), G9 (3837:8080) | request `55 65 01` on FF90 | V9 PRO verified; others share the protocol in the vendor software, untested |
| `delux-8k-receiver.json` | DELUX mice on the "2.4G 8K HS Receiver" (1D57:FA65) | pushed `03 30 40 <status> <level>` on page 000A | verified |
| `attack-shark.json` | Attack Shark mice on the "2.4G Wireless Device" receiver (1D57:FA60) | pushed `03 ?? 40 <status> <level>` on page 000A | confirmed by a mouse owner; see [level scale](#attack-shark-level-scale) |
| `ajazz-aj139-v2.json` | Ajazz AJ139 V2 / V2 MC: 2.4 GHz receiver (A8A5:2255), USB cable (A8A4:2255) | request `55 30 A5 0B 2E 01 01` on FF01 | from third-party protocol notes, not yet tested with BatteryBar |
| `wireless-receiver-249a.json` | Ajazz and Inphic (IN9) mice on the "Wireless-Receiver" (249A:5C2F) | request `00 10 00 01` on 0001/0000 | an Ajazz owner confirmed that the mouse shows up; model and level not yet compared with the vendor software; Inphic not tested with BatteryBar |
| `hyperx-pulsefire-haste-wireless.json` | HyperX Pulsefire Haste Wireless, first version: 2.4 GHz receiver (03F0:028E), USB cable (03F0:048E) | request `51` on FF00/0001; no answer while the mouse sleeps | an owner confirmed that the mouse shows up; level and charging state not yet compared with the vendor software |

### Attack Shark level scale

The built-in profile reads the level as 0-100, which a mouse owner confirmed. Some models on the same receiver are reported to use 0-10 instead, and would always show 10% or less. If yours does:

1. download `profiles/attack-shark.json` from this repository;
2. add `"batteryMax": 10` to its `response`;
3. add it in *Settings → Missing a device? → I have a profile*, and [tell us the model](https://github.com/ThiagoArcoverde/BatteryBar/issues/4).

## Device icons

Each device gets an icon by type: the profile's `kind`, the HID top-level usage (mouse, keyboard, gamepad), the Bluetooth class of device, or words in its name. When the guess is wrong, pick the type in *Settings*.

