using BatteryBar.Core.Hid;
using BatteryBar.Core.Providers;

namespace BatteryBar.Core.Tests.Providers;

public class RazerBatteryProviderTests
{
    private const int Pid = 0x007D;

    private readonly ManualTime _time = new();
    private readonly List<int> _sleeps = [];
    private readonly FakeHidDevice _control = FakeHidDevice.Create(
        0x1532, Pid, 0x0001, usage: 0, product: "Razer DeathAdder", feature: RazerReport.FeatureLength);

    private byte[] _request = [];

    private RazerBatteryProvider Provider(params FakeHidDevice[] others) =>
        new(new FakeHid([.. others, _control]), _time, _sleeps.Add);

    private static Task<IReadOnlyList<BatteryReading>> Read(RazerBatteryProvider provider) =>
        provider.ReadAsync(CancellationToken.None);

    /// <summary>The device answers each request with what <paramref name="answer"/> gives for (transaction id, command, attempt).</summary>
    private void Answer(Func<byte, byte, int, (RazerStatus Status, byte Value)> answer)
    {
        var attempt = 0;
        _control.OnSetFeature = request =>
        {
            _request = request;
            attempt = 0;
            return true;
        };
        _control.OnGetFeature = response =>
        {
            var (status, value) = answer(_request[2], _request[8], attempt++);
            _request.CopyTo(response, 0);
            response[1] = (byte)status;
            response[10] = value;
            return true;
        };
    }

    private static (RazerStatus, byte) Failed(RazerStatus status) => (status, 0);

    private static (RazerStatus, byte) Success(byte command) =>
        (RazerStatus.Successful, command == RazerReport.BatteryLevelCommand ? (byte)128 : (byte)1);

    [Fact]
    public async Task Reads_level_charging_name_and_kind()
    {
        Answer((_, command, _) => Success(command));
        var mouse = FakeHidDevice.Create(0x1532, Pid, 0x0001, usage: 2, feature: 0);

        var reading = Assert.Single(await Read(Provider(mouse)));

        Assert.Equal(new BatteryReading("usb:1532:007d", "Razer DeathAdder", 50, "Razer", _time.GetLocalNow(), true, DeviceKind.Mouse), reading);
        Assert.Equal([HidAccess.Control], _control.Opened);
        Assert.Equal(0, _control.OpenChannels);
        Assert.Empty(mouse.Opened);
    }

    [Fact]
    public async Task Waits_while_the_receiver_is_busy()
    {
        Answer((_, command, attempt) => attempt switch
        {
            0 => (RazerStatus.Busy, 0),
            1 => (RazerStatus.New, 0),
            _ => Success(command),
        });

        Assert.Equal(50, Assert.Single(await Read(Provider())).Percent);
        Assert.Equal([60, 150, 400, 60, 150, 400], _sleeps);
        Assert.Equal(2, _control.FeaturesSet.Count);
    }

    [Fact]
    public async Task Skips_the_answer_to_another_command()
    {
        Answer((_, command, _) => Success(command));
        var answer = _control.OnGetFeature!;
        var first = true;
        _control.OnGetFeature = response =>
        {
            var ok = answer(response);
            if (first)
            {
                first = false;
                response[8] = 0x01;
            }

            return ok;
        };

        Assert.Equal(50, Assert.Single(await Read(Provider())).Percent);
        Assert.Equal([60, 150, 60], _sleeps);
    }

    [Fact]
    public async Task Tries_the_transaction_ids_in_order_and_remembers_the_one_that_answers()
    {
        Answer((id, command, _) => id == 0xFF ? Success(command) : Failed(RazerStatus.NotSupported));
        var provider = Provider();

        Assert.Single(await Read(provider));
        Assert.Equal(new byte[] { 0x1F, 0x3F, 0xFF, 0xFF }, _control.FeaturesSet.Select(r => r[2]));

        Assert.Single(await Read(provider));
        Assert.Equal(new byte[] { 0xFF, 0xFF }, _control.FeaturesSet.Skip(4).Select(r => r[2]));
    }

    [Fact]
    public async Task Failed_charging_query_leaves_the_state_unknown()
    {
        Answer((_, command, _) => command == RazerReport.BatteryLevelCommand ? Success(command) : Failed(RazerStatus.Failure));

        Assert.Null(Assert.Single(await Read(Provider())).IsCharging);
    }

    [Fact]
    public async Task Unsupported_device_is_left_alone_for_ten_minutes()
    {
        Answer((_, _, _) => (RazerStatus.NotSupported, 0));
        var provider = Provider();

        Assert.Empty(await Read(provider));
        Assert.Equal(3, _control.FeaturesSet.Count);

        _time.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        Assert.Empty(await Read(provider));
        Assert.Single(_control.Opened);

        _time.Advance(TimeSpan.FromSeconds(1));
        Answer((_, command, _) => Success(command));
        Assert.Single(await Read(provider));
    }

    [Fact]
    public async Task Device_that_stays_busy_gives_no_reading()
    {
        Answer((_, _, _) => (RazerStatus.Busy, 0));

        Assert.Empty(await Read(Provider()));
        Assert.Equal([60, 150, 400, 60, 150, 400, 60, 150, 400], _sleeps);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task Refused_or_unplugged_device_gives_no_reading(bool canOpen, bool canSet, bool canGet)
    {
        _control.CanOpen = canOpen;
        _control.OnSetFeature = _ => canSet;
        _control.OnGetFeature = _ => canGet;

        Assert.Empty(await Read(Provider()));
        Assert.Equal(0, _control.OpenChannels);
    }
}
