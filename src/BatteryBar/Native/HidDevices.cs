using System.Runtime.InteropServices;
using BatteryBar.Core.Hid;
using Microsoft.Win32.SafeHandles;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Native;

internal static class HidDevices
{
    public static IReadOnlyList<HidCollection> Enumerate()
    {
        HidD_GetHidGuid(out var hidGuid);
        var set = SetupDiGetClassDevsW(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (set == new IntPtr(-1))
        {
            return [];
        }

        var collections = new List<HidCollection>();
        try
        {
            var data = new SpDeviceInterfaceData { CbSize = Marshal.SizeOf<SpDeviceInterfaceData>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref data); i++)
            {
                if (GetPath(set, ref data) is { } path && Describe(path) is { } collection)
                {
                    collections.Add(collection);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return collections;
    }

    /// <summary>Opens without access rights: enough for attributes and descriptors, even on mice/keyboards the OS holds exclusively.</summary>
    public static SafeFileHandle OpenForQuery(string path) =>
        CreateFileW(path, 0, FileShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);

    public static SafeFileHandle OpenForIo(string path, bool overlapped) =>
        CreateFileW(path, GenericRead | GenericWrite, FileShareReadWrite, IntPtr.Zero, OpenExisting,
            overlapped ? FileFlagOverlapped : 0, IntPtr.Zero);

    /// <summary>Read-only: collections of devices that push reports often have no output report and refuse write access.</summary>
    public static SafeFileHandle OpenForListening(string path) =>
        CreateFileW(path, GenericRead, FileShareReadWrite, IntPtr.Zero, OpenExisting, FileFlagOverlapped, IntPtr.Zero);

    // Collections of one USB interface share the instance path up to the "&col" part.
    private static string InterfaceKey(string path)
    {
        var col = path.IndexOf("&col", StringComparison.OrdinalIgnoreCase);
        return col < 0 ? path : path[..col];
    }

    // HID over Bluetooth is enumerated under the service class: 1124 for classic devices, 1812 for low energy ones.
    private static bool IsBluetooth(string path) =>
        path.Contains("{00001124-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase)
        || path.Contains("{00001812-0000-1000-8000-00805f9b34fb}", StringComparison.OrdinalIgnoreCase);

    private static string? GetPath(IntPtr set, ref SpDeviceInterfaceData data)
    {
        SetupDiGetDeviceInterfaceDetailW(set, ref data, IntPtr.Zero, 0, out var required, IntPtr.Zero);
        if (required <= 0)
        {
            return null;
        }

        var buffer = Marshal.AllocHGlobal(required);
        try
        {
            // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W: 8 on x64/arm64, 6 on x86.
            Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
            return SetupDiGetDeviceInterfaceDetailW(set, ref data, buffer, required, out _, IntPtr.Zero)
                ? Marshal.PtrToStringUni(buffer + 4)
                : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static HidCollection? Describe(string path)
    {
        using var handle = OpenForQuery(path);
        if (handle.IsInvalid)
        {
            return null;
        }

        var attributes = new HiddAttributes { Size = Marshal.SizeOf<HiddAttributes>() };
        if (!HidD_GetAttributes(handle, ref attributes) || !HidD_GetPreparsedData(handle, out var preparsed))
        {
            return null;
        }

        try
        {
            if (HidP_GetCaps(preparsed, out var caps) != HidpStatusSuccess)
            {
                return null;
            }

            var name = new char[127];
            var product = HidD_GetProductString(handle, name, name.Length * 2)
                ? new string(name).TrimEnd('\0').Trim()
                : "";

            return new HidCollection(path, InterfaceKey(path), attributes.VendorId, attributes.ProductId, product,
                caps.UsagePage, caps.Usage, caps.InputReportByteLength, caps.OutputReportByteLength, caps.FeatureReportByteLength,
                IsBluetooth(path));
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }
}
