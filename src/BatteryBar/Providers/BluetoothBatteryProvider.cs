using BatteryBar.Core;
using BatteryBar.Native;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Providers;

/// <summary>
/// Reads the battery level Windows itself collects from Bluetooth devices (the value shown in
/// Settings &gt; Bluetooth). Works for any classic or LE device that reports it, with no vendor code.
/// </summary>
internal sealed class BluetoothBatteryProvider : IBatteryProvider
{
    private static readonly DevPropKey BatteryKey = new(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);
    private static readonly DevPropKey ContainerIdKey = new(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);
    private static readonly DevPropKey FriendlyNameKey = new(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly DevPropKey NameKey = new(new Guid("B725F130-47EF-101A-A5F1-02608C9EEBAC"), 10);
    private static readonly DevPropKey ClassOfDeviceKey = new(new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"), 10);

    // Not in the SDK headers, but used by other projects as the connection state (true = connected).
    // Used only for LE, which the documented Win32 Bluetooth API does not cover.
    private static readonly DevPropKey IsConnectedKey = new(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);

    private const uint DevPropTypeByte = 0x03;
    private const uint DevPropTypeUInt32 = 0x07;
    private const uint DevPropTypeGuid = 0x0D;
    private const uint DevPropTypeBoolean = 0x11;
    private const uint DevPropTypeString = 0x12;

    public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private static IReadOnlyList<BatteryReading> Read(CancellationToken cancellationToken)
    {
        var set = SetupDiGetClassDevsW(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfAllClasses);
        if (set == new IntPtr(-1))
        {
            return [];
        }

        // A headset shows up as several device nodes (hands-free, audio sink, ...) sharing a container.
        var containers = new Dictionary<Guid, (int? Battery, string? DeviceName, string? AnyName, DeviceKind Kind)>();
        var leStates = new List<(Guid Container, ConnectionState State)>();
        var classicAddresses = new List<(Guid Container, ulong Address)>();
        try
        {
            var info = new SpDevInfoData { CbSize = System.Runtime.InteropServices.Marshal.SizeOf<SpDevInfoData>() };
            var idBuffer = new char[512];

            for (uint i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!SetupDiGetDeviceInstanceIdW(set, ref info, idBuffer, idBuffer.Length, out var length))
                {
                    continue;
                }

                var instanceId = new string(idBuffer, 0, Math.Max(0, length - 1));
                if (!instanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                    || GetGuid(set, ref info, ContainerIdKey) is not { } container)
                {
                    continue;
                }

                containers.TryGetValue(container, out var entry);
                var name = GetString(set, ref info, FriendlyNameKey) ?? GetString(set, ref info, NameKey);

                // The BTHENUM\DEV_ / BTHLE\DEV_ node carries the name the user gave the device.
                var isDeviceNode = instanceId.Contains(@"\DEV_", StringComparison.OrdinalIgnoreCase);
                entry.DeviceName ??= isDeviceNode ? name : null;
                entry.AnyName ??= name;

                if (entry.Kind == DeviceKind.Unknown && GetUInt32(set, ref info, ClassOfDeviceKey) is { } classOfDevice)
                {
                    entry.Kind = DeviceKinds.FromBluetoothClass(classOfDevice);
                }

                if (GetByte(set, ref info, BatteryKey) is { } battery)
                {
                    entry.Battery = Math.Max(entry.Battery ?? 0, battery);
                }

                if (BluetoothConnection.ClassicAddress(instanceId) is { } address)
                {
                    classicAddresses.Add((container, address));
                }
                else if (instanceId.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase))
                {
                    leStates.Add((container, GetBoolean(set, ref info, IsConnectedKey) switch
                    {
                        true => ConnectionState.Connected,
                        false => ConnectionState.Disconnected,
                        null => ConnectionState.Unknown,
                    }));
                }

                containers[container] = entry;
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        var withBattery = containers.Where(c => c.Value.Battery is not null).ToArray();
        if (withBattery.Length == 0)
        {
            return [];
        }

        var classicStates = BluetoothDevices.ClassicConnectionStates();
        var states = classicAddresses
            .Select(c => (c.Container, State: classicStates.GetValueOrDefault(c.Address, ConnectionState.Unknown)))
            .Concat(leStates)
            .ToLookup(s => s.Container, s => s.State);

        var now = DateTimeOffset.Now;
        return withBattery
            .Where(c => BluetoothConnection.ShouldReport(states[c.Key]))
            .Select(c => new BatteryReading(
                DeviceIds.Bluetooth(c.Key),
                c.Value.DeviceName ?? c.Value.AnyName ?? "Bluetooth device",
                c.Value.Battery!.Value,
                "Bluetooth",
                now,
                Kind: c.Value.Kind))
            .ToArray();
    }

    private static byte[]? GetProperty(IntPtr set, ref SpDevInfoData info, DevPropKey key, uint expectedType)
    {
        SetupDiGetDevicePropertyW(set, ref info, ref key, out var type, null, 0, out var required, 0);
        if (required <= 0 || type != expectedType)
        {
            return null;
        }

        var buffer = new byte[required];
        return SetupDiGetDevicePropertyW(set, ref info, ref key, out _, buffer, buffer.Length, out _, 0) ? buffer : null;
    }

    private static int? GetByte(IntPtr set, ref SpDevInfoData info, DevPropKey key) =>
        GetProperty(set, ref info, key, DevPropTypeByte) is [var value, ..] ? value : null;

    private static bool? GetBoolean(IntPtr set, ref SpDevInfoData info, DevPropKey key) =>
        GetProperty(set, ref info, key, DevPropTypeBoolean) is [var value, ..] ? value != 0 : null;

    private static uint? GetUInt32(IntPtr set, ref SpDevInfoData info, DevPropKey key) =>
        GetProperty(set, ref info, key, DevPropTypeUInt32) is { Length: >= 4 } bytes ? BitConverter.ToUInt32(bytes) : null;

    private static Guid? GetGuid(IntPtr set, ref SpDevInfoData info, DevPropKey key) =>
        GetProperty(set, ref info, key, DevPropTypeGuid) is { Length: 16 } bytes ? new Guid(bytes) : null;

    private static string? GetString(IntPtr set, ref SpDevInfoData info, DevPropKey key) =>
        GetProperty(set, ref info, key, DevPropTypeString) is { } bytes
            ? System.Text.Encoding.Unicode.GetString(bytes).TrimEnd('\0') is { Length: > 0 } s ? s : null
            : null;
}
