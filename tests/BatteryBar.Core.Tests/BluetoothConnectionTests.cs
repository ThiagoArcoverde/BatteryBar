namespace BatteryBar.Core.Tests;

public class BluetoothConnectionTests
{
    private const ConnectionState Unknown = ConnectionState.Unknown;
    private const ConnectionState Connected = ConnectionState.Connected;
    private const ConnectionState Disconnected = ConnectionState.Disconnected;

    [Theory]
    [InlineData(true)]
    [InlineData(true, Unknown)]
    [InlineData(true, Unknown, Unknown)]
    [InlineData(true, Connected)]
    [InlineData(true, Disconnected, Connected)]
    [InlineData(true, Connected, Disconnected)]
    [InlineData(true, Unknown, Connected)]
    [InlineData(false, Disconnected)]
    [InlineData(false, Disconnected, Disconnected)]
    [InlineData(false, Unknown, Disconnected)]
    [InlineData(false, Disconnected, Unknown)]
    public void Skips_only_devices_known_to_be_disconnected(bool expected, params ConnectionState[] nodes)
    {
        Assert.Equal(expected, BluetoothConnection.ShouldReport(nodes));
    }

    [Theory]
    [InlineData(@"BTHENUM\DEV_00112233AABB\7&1A2B3C&0&BLUETOOTHDEVICE_00112233AABB")]
    [InlineData(@"bthenum\dev_00112233aabb\7&1a2b3c&0&bluetoothdevice_00112233aabb")]
    [InlineData(@"BTHENUM\DEV_00112233AABB")]
    public void Reads_address_from_classic_device_node(string instanceId)
    {
        Assert.Equal(0x00112233AABBUL, BluetoothConnection.ClassicAddress(instanceId));
    }

    [Theory]
    [InlineData(@"BTHLE\DEV_00112233AABB\7&1A2B3C&0&00112233AABB")]
    [InlineData(@"BTHENUM\{0000111E-0000-1000-8000-00805F9B34FB}_LOCALMFG&0000\7&1A2B3C&0&00112233AABB_C00000000")]
    [InlineData(@"BTHENUM\DEV_0011\7&1A2B3C")]
    [InlineData(@"BTHENUM\DEV_00112233AABBCC\7&1A2B3C")]
    [InlineData(@"BTHENUM\DEV_00112233AAZZ\7&1A2B3C")]
    [InlineData("")]
    public void Other_nodes_have_no_classic_address(string instanceId)
    {
        Assert.Null(BluetoothConnection.ClassicAddress(instanceId));
    }
}
