namespace BatteryBar.Core.Hid;

/// <summary>One HID top-level collection. A physical dongle usually exposes several.</summary>
/// <param name="Path">Identifies the collection to the adapter that listed it; its format belongs to the platform.</param>
/// <param name="InterfaceKey">Same value for the collections that belong to one interface of one device.</param>
/// <param name="InputReportLength">In bytes, counting the report ID byte, as the other lengths. 0 when the collection has no such report.</param>
/// <param name="IsBluetooth">Connected over Bluetooth instead of a cable or a receiver.</param>
public sealed record HidCollection(
    string Path,
    string InterfaceKey,
    int VendorId,
    int ProductId,
    string Product,
    int UsagePage,
    int Usage,
    int InputReportLength,
    int OutputReportLength,
    int FeatureReportLength,
    bool IsBluetooth = false);

/// <summary>What a collection is opened for.</summary>
public enum HidAccess
{
    /// <summary>Only read input reports. Never asks for write access, which some collections refuse.</summary>
    Listen,

    /// <summary>Any report. A read can stay pending while reports are written.</summary>
    Exchange,

    /// <summary>Output and feature reports, one at a time; no input reports.</summary>
    Control,
}

/// <summary>Port: access to the HID devices of the platform.</summary>
public interface IHidPort
{
    IReadOnlyList<HidCollection> Enumerate();

    /// <returns>Null when the collection cannot be opened (gone, or refused by the system).</returns>
    IHidChannel? Open(HidCollection collection, HidAccess access);
}

/// <summary>
/// An open collection. The first byte of every buffer is the report ID, 0 when the device uses none.
/// Disposing it ends a pending read, which then fails.
/// </summary>
public interface IHidChannel : IDisposable
{
    /// <summary>Waits for the next input report.</summary>
    /// <returns>The number of bytes read.</returns>
    /// <exception cref="IOException">The device is gone.</exception>
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);

    /// <summary>Sends an output report.</summary>
    /// <exception cref="IOException">The device is gone or refused the report.</exception>
    ValueTask WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellationToken);

    /// <returns>False when the device refused the report.</returns>
    bool SetFeature(byte[] report);

    /// <summary>Fills <paramref name="report"/>, whose first byte selects the report ID.</summary>
    /// <returns>False when the device gave no report.</returns>
    bool GetFeature(byte[] report);
}
