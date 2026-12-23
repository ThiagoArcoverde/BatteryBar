using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public class UpdateCheckerTests
{
    private static readonly ReleaseVersion Current = new(0, 4, 0);
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSource _source = new();
    private readonly MemoryStore _store = new();
    private readonly FakeClock _clock = new() { Now = Now };

    private async Task<UpdateChecker> StartAsync(ReleaseVersion? current)
    {
        var checker = new UpdateChecker(_source, _store, _clock, current);
        await checker.LoadAsync(CancellationToken.None);
        return checker;
    }

    [Theory]
    [InlineData("0.5.0", UpdateCheckResult.Available)]
    [InlineData("0.4.0", UpdateCheckResult.UpToDate)]
    [InlineData("0.3.0", UpdateCheckResult.UpToDate)]
    public async Task Only_a_newer_release_is_an_update(string latest, UpdateCheckResult expected)
    {
        ReleaseVersion.TryParse(latest, out var version);
        _source.Latest = new Release(version);
        var checker = await StartAsync(Current);

        Assert.Equal(expected, await checker.CheckAsync(CancellationToken.None));
        Assert.Equal(expected == UpdateCheckResult.Available ? version : null, checker.Available);
    }

    [Fact]
    public async Task No_stable_release_means_up_to_date()
    {
        _source.Latest = null;
        var checker = await StartAsync(Current);

        Assert.Equal(UpdateCheckResult.UpToDate, await checker.CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Starting_makes_no_request()
    {
        var checker = await StartAsync(Current);

        Assert.True(checker.IsAutomaticCheckDue);
        Assert.Equal(0, _source.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Next_automatic_check_waits_a_day_also_after_a_restart_or_a_failure(bool fails)
    {
        _source.Fails = fails;
        await (await StartAsync(Current)).CheckAsync(CancellationToken.None);

        var restarted = await StartAsync(Current);
        Assert.False(restarted.IsAutomaticCheckDue);

        _clock.Now = Now + TimeSpan.FromHours(23.9);
        Assert.False(restarted.IsAutomaticCheckDue);

        _clock.Now = Now + TimeSpan.FromHours(24);
        Assert.True(restarted.IsAutomaticCheckDue);
    }

    [Fact]
    public async Task Check_time_is_saved_before_the_request()
    {
        var checker = await StartAsync(Current);
        _source.OnRequest = () => Assert.Equal(Now, _store.State.LastCheck);

        await checker.CheckAsync(CancellationToken.None);

        Assert.Equal(1, _source.Requests);
    }

    [Fact]
    public async Task Clock_that_was_ahead_does_not_block_checks()
    {
        _store.State = new UpdateState { LastCheck = Now.AddYears(3) };

        Assert.True((await StartAsync(Current)).IsAutomaticCheckDue);
    }

    [Fact]
    public async Task Known_update_survives_a_restart_and_a_failed_check()
    {
        _source.Latest = new Release(new ReleaseVersion(0, 5, 0));
        await (await StartAsync(Current)).CheckAsync(CancellationToken.None);

        var restarted = await StartAsync(Current);
        Assert.Equal(new ReleaseVersion(0, 5, 0), restarted.Available);

        _source.Fails = true;
        Assert.Equal(UpdateCheckResult.Failed, await restarted.CheckAsync(CancellationToken.None));
        Assert.Equal(new ReleaseVersion(0, 5, 0), restarted.Available);
    }

    [Fact]
    public async Task Known_update_is_gone_once_installed_or_withdrawn()
    {
        _source.Latest = new Release(new ReleaseVersion(0, 5, 0));
        var checker = await StartAsync(Current);
        await checker.CheckAsync(CancellationToken.None);

        Assert.Null((await StartAsync(new ReleaseVersion(0, 5, 0))).Available);

        _source.Latest = new Release(Current);
        await checker.CheckAsync(CancellationToken.None);
        Assert.Null(checker.Available);
    }

    [Fact]
    public async Task Build_without_a_release_version_never_finds_updates()
    {
        _source.Latest = new Release(new ReleaseVersion(9, 0, 0));

        Assert.Equal(UpdateCheckResult.UpToDate, await (await StartAsync(null)).CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        var checker = await StartAsync(Current);
        _source.OnRequest = cts.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => checker.CheckAsync(cts.Token));
    }

    private sealed class FakeSource : IReleaseSource
    {
        public Release? Latest { get; set; }
        public bool Fails { get; set; }
        public Action? OnRequest { get; set; }
        public int Requests { get; private set; }

        public Task<Release?> GetLatestAsync(CancellationToken cancellationToken)
        {
            Requests++;
            OnRequest?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            return Fails ? throw new ReleaseSourceException("offline") : Task.FromResult(Latest);
        }

        public Task<Release?> GetAsync(ReleaseVersion version, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DownloadAsync(
            string url, Stream destination, long maxBytes, IProgress<double>? progress, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class MemoryStore : IUpdateStateStore
    {
        public UpdateState State { get; set; } = new();

        public Task<UpdateState> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(State);

        public Task SaveAsync(UpdateState state, CancellationToken cancellationToken)
        {
            State = state;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
