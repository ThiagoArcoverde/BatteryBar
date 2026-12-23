namespace BatteryBar.Core.Hid;

/// <summary>What the user calls one device: every HID collection with the same vendor and product.</summary>
public sealed record ConnectedDevice(int VendorId, int ProductId, string Name, DeviceKind Kind, IReadOnlyList<HidCollection> Collections)
{
    public string Id => DeviceIds.Usb(VendorId, ProductId);

    /// <summary>As people write it, e.g. 249A:5C2F.</summary>
    public string UsbId => $"{VendorId:X4}:{ProductId:X4}";

    /// <summary>Bluetooth devices are left out: Windows reports their battery, and a profile does not apply to them.</summary>
    public static IReadOnlyList<ConnectedDevice> From(IEnumerable<HidCollection> collections) =>
        collections
            .Where(c => !c.IsBluetooth)
            .GroupBy(c => (c.VendorId, c.ProductId))
            .Select(g => Describe(g.Key.VendorId, g.Key.ProductId, [.. g]))
            .OrderBy(d => d.Kind == DeviceKind.Unknown)
            .ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    public bool HasReading(IEnumerable<BatteryReading> readings) =>
        // A receiver with several devices numbers them after its own id.
        readings.Any(r => r.DeviceId == Id || r.DeviceId.StartsWith(Id + ":", StringComparison.Ordinal));

    public bool Matches(HidBatteryProfile profile) =>
        Collections.Any(c => profile.Matches(c.VendorId, c.ProductId, c.UsagePage, c.Usage));

    private static ConnectedDevice Describe(int vendorId, int productId, HidCollection[] collections)
    {
        var name = collections.Select(c => PlainText.OneLine(c.Product)).FirstOrDefault(p => p.Length > 0)
            ?? $"USB {vendorId:X4}:{productId:X4}";
        return new ConnectedDevice(vendorId, productId, name, GuessKind(name, collections), collections);
    }

    private static DeviceKind GuessKind(string name, HidCollection[] collections)
    {
        if (DeviceKinds.FromName(name) is var named and not DeviceKind.Unknown)
        {
            return named;
        }

        // Receivers and gaming mice show a keyboard next to the mouse, so two different answers say nothing.
        var kinds = collections.Select(c => DeviceKinds.FromHidUsage(c.UsagePage, c.Usage))
            .Where(k => k != DeviceKind.Unknown).Distinct().ToArray();
        return kinds is [var only] ? only : DeviceKind.Unknown;
    }
}
