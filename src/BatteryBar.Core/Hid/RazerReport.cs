namespace BatteryBar.Core.Hid;

public enum RazerStatus : byte
{
    New = 0x00,
    Busy = 0x01,
    Successful = 0x02,
    Failure = 0x03,
    Timeout = 0x04,
    NotSupported = 0x05,
}

/// <summary>
/// Razer's 90-byte control report, sent as feature report 0. Layout, CRC and battery commands follow the
/// public OpenRazer driver: status, transaction id, remaining packets (2), protocol type, data size,
/// command class, command id, 80 argument bytes, CRC (XOR of bytes 2..87), reserved.
/// </summary>
public static class RazerReport
{
    public const int Length = 90;

    /// <summary>Feature buffer length on Windows: the report plus the report id byte.</summary>
    public const int FeatureLength = Length + 1;

    public const byte BatteryClass = 0x07;
    public const byte BatteryLevelCommand = 0x80;
    public const byte ChargingStatusCommand = 0x84;

    /// <summary>Each device generation answers only to its own; newest first, the largest group.</summary>
    public static IReadOnlyList<byte> TransactionIds { get; } = [0x1F, 0x3F, 0xFF];

    public static byte[] Build(byte transactionId, byte commandClass, byte commandId, byte dataSize)
    {
        var buffer = new byte[FeatureLength];
        var report = buffer.AsSpan(1);
        report[1] = transactionId;
        report[5] = dataSize;
        report[6] = commandClass;
        report[7] = commandId;
        report[88] = Crc(report);
        return buffer;
    }

    public static byte Crc(ReadOnlySpan<byte> report)
    {
        byte crc = 0;
        for (var i = 2; i < 88; i++)
        {
            crc ^= report[i];
        }

        return crc;
    }

    /// <summary>Reads a reply buffer (report id first); <paramref name="argument"/> is arguments[1].</summary>
    public static bool TryParse(ReadOnlySpan<byte> buffer, byte commandClass, byte commandId, out RazerStatus status, out byte argument)
    {
        status = RazerStatus.Failure;
        argument = 0;
        if (buffer.Length < FeatureLength)
        {
            return false;
        }

        var report = buffer[1..];
        if (report[6] != commandClass || report[7] != commandId)
        {
            return false;
        }

        status = (RazerStatus)report[0];
        argument = report[9];
        return true;
    }

    /// <summary>The level comes as 0-255.</summary>
    public static int LevelToPercent(byte level) => (int)Math.Round(level * 100 / 255.0, MidpointRounding.AwayFromZero);
}
