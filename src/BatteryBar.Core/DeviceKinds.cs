namespace BatteryBar.Core;

public enum DeviceKind
{
    Unknown,
    Mouse,
    Keyboard,
    Headset,
    Controller,
    Speaker,
    Pen,
    Phone,
}

/// <summary>Best-effort guesses of what a peripheral is, from the data each source has.</summary>
public static class DeviceKinds
{
    private static readonly (DeviceKind Kind, string[] Words)[] NameHints =
    [
        (DeviceKind.Controller, ["controller", "gamepad", "joystick", "dualsense", "dualshock", "joy-con", "xbox", "controle"]),
        (DeviceKind.Headset, ["headset", "headphone", "earbud", "buds", "airpods", "fone", "earphone", "headphones", "auricular"]),
        (DeviceKind.Keyboard, ["keyboard", "teclado", "keys"]),
        (DeviceKind.Mouse, ["mouse", "trackball", "trackpad", "touchpad"]),
        (DeviceKind.Speaker, ["speaker", "soundbar", "caixa de som", "boombox"]),
        (DeviceKind.Pen, ["pen", "stylus", "caneta"]),
        (DeviceKind.Phone, ["phone", "iphone", "galaxy", "pixel", "celular"]),
    ];

    public static DeviceKind FromName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return DeviceKind.Unknown;
        }

        var words = name.ToLowerInvariant();
        foreach (var (kind, hints) in NameHints)
        {
            if (hints.Any(h => ContainsWord(words, h)))
            {
                return kind;
            }
        }

        return DeviceKind.Unknown;
    }

    /// <summary>From the top-level usage of a HID collection (Generic Desktop page).</summary>
    public static DeviceKind FromHidUsage(int usagePage, int usage) => (usagePage, usage) switch
    {
        (0x01, 0x02) => DeviceKind.Mouse,
        (0x01, 0x06) => DeviceKind.Keyboard,
        (0x01, 0x04) or (0x01, 0x05) => DeviceKind.Controller,
        (0x0D, _) => DeviceKind.Pen,
        _ => DeviceKind.Unknown,
    };

    /// <summary>From a classic Bluetooth Class of Device (major/minor device class).</summary>
    public static DeviceKind FromBluetoothClass(uint classOfDevice)
    {
        var major = (classOfDevice >> 8) & 0x1F;
        var minor = (classOfDevice >> 2) & 0x3F;

        return major switch
        {
            0x02 => DeviceKind.Phone,
            0x04 => minor is 0x05 or 0x0B ? DeviceKind.Speaker : DeviceKind.Headset,
            0x05 => (minor & 0x0F) switch
            {
                0x01 or 0x02 => DeviceKind.Controller,
                0x05 or 0x06 => DeviceKind.Pen,
                _ => (minor >> 4) switch
                {
                    0x01 or 0x03 => DeviceKind.Keyboard,
                    0x02 => DeviceKind.Mouse,
                    _ => DeviceKind.Unknown,
                },
            },
            _ => DeviceKind.Unknown,
        };
    }

    private static bool ContainsWord(string text, string word)
    {
        for (var i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
        {
            var startOk = i == 0 || !char.IsLetter(text[i - 1]);
            var end = i + word.Length;
            var endOk = end == text.Length || !char.IsLetter(text[end]);
            if (startOk && endOk)
            {
                return true;
            }
        }

        return false;
    }
}
