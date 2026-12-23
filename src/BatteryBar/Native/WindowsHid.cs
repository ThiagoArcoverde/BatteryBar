using BatteryBar.Core.Hid;
using Microsoft.Win32.SafeHandles;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Native;

/// <summary>Windows adapter of the HID port: SetupAPI, <c>hid.dll</c> and a <see cref="FileStream"/> over the device handle.</summary>
internal sealed class WindowsHid : IHidPort
{
    public IReadOnlyList<HidCollection> Enumerate() => HidDevices.Enumerate();

    public IHidChannel? Open(HidCollection collection, HidAccess access)
    {
        var handle = access == HidAccess.Listen
            ? HidDevices.OpenForListening(collection.Path)
            : HidDevices.OpenForIo(collection.Path, overlapped: access == HidAccess.Exchange);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return null;
        }

        return new Channel(handle, access);
    }

    private sealed class Channel : IHidChannel
    {
        private readonly SafeFileHandle _handle;
        private FileStream? _stream;

        public Channel(SafeFileHandle handle, HidAccess access)
        {
            _handle = handle;
            if (access != HidAccess.Control)
            {
                _stream = new FileStream(handle, access == HidAccess.Listen ? FileAccess.Read : FileAccess.ReadWrite, 0, isAsync: true);
            }
        }

        // Feature reports do not go through a stream, so a control channel only gets one if it writes an output report.
        private FileStream Stream => _stream ??= new FileStream(_handle, FileAccess.ReadWrite, 0, isAsync: false);

        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
            Stream.ReadAsync(buffer, cancellationToken);

        public ValueTask WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellationToken) =>
            Stream.WriteAsync(report, cancellationToken);

        public bool SetFeature(byte[] report) => HidD_SetFeature(_handle, report, report.Length);

        public bool GetFeature(byte[] report) => HidD_GetFeature(_handle, report, report.Length);

        public void Dispose()
        {
            _stream?.Dispose();
            _handle.Dispose();
        }
    }
}
