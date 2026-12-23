using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public class ExecutableSwapTests
{
    private const string Exe = @"C:\App\BatteryBar.exe";
    private const string Staged = Exe + ".update-new";
    private const string Backup = Exe + ".update-backup";
    private const string Downloaded = @"C:\Temp\BatteryBar.exe";

    private readonly FakeSystem _system = new() { Files = { [Exe] = "old", [Downloaded] = "new" } };

    private ExecutableSwap Swap => new(Exe, _system, _system, TimeSpan.Zero);

    private async Task AssertFailsAsync(UpdateFailure expected) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<UpdateException>(() => Swap.RunAsync(Downloaded))).Failure);

    [Fact]
    public async Task New_version_takes_the_place_of_the_old_one()
    {
        await Swap.RunAsync(Downloaded);

        Assert.Equal("new", _system.Files[Exe]);
        Assert.Equal("old", _system.Files[Backup]);
        Assert.Equal(["release", "start new"], _system.Handoffs);
    }

    [Theory]
    [InlineData("copy " + Staged)]
    [InlineData("move " + Exe)]
    [InlineData("move " + Staged)]
    public async Task Failure_before_the_start_changes_nothing(string failing)
    {
        _system.Failures[failing] = int.MaxValue;

        await AssertFailsAsync(UpdateFailure.Replace);

        Assert.Equal("old", _system.Files[Exe]);
        Assert.DoesNotContain(Backup, _system.Files.Keys);
        Assert.Empty(_system.Handoffs);
    }

    [Fact]
    public async Task New_version_that_does_not_start_is_rolled_back()
    {
        _system.Starts = false;

        await AssertFailsAsync(UpdateFailure.Start);

        Assert.Equal("old", _system.Files[Exe]);
        Assert.Equal([Exe, Downloaded], _system.Files.Keys.Order());
        Assert.Equal(["release", "start new", "reclaim"], _system.Handoffs);
    }

    [Fact]
    public async Task Rollback_retries_a_file_that_is_held_for_a_moment()
    {
        _system.Starts = false;
        _system.Failures["move " + Backup] = 3;

        await AssertFailsAsync(UpdateFailure.Start);

        Assert.Equal("old", _system.Files[Exe]);
    }

    [Theory]
    [InlineData("move " + Exe)]
    [InlineData("move " + Backup)]
    public async Task Failed_rollback_still_leaves_an_executable_and_the_app_running(string failing)
    {
        _system.Starts = false;
        _system.OnStart = () => _system.Failures[failing] = int.MaxValue;

        await AssertFailsAsync(UpdateFailure.Restore);

        Assert.Equal("new", _system.Files[Exe]);
        Assert.Equal("old", _system.Files[Backup]);
        Assert.Equal("reclaim", _system.Handoffs[^1]);
    }

    [Fact]
    public async Task Leftovers_of_an_interrupted_update_do_not_block_the_next_one()
    {
        _system.Files[Staged] = "partial";
        _system.Files[Backup] = "older";

        await Swap.RunAsync(Downloaded);

        Assert.Equal("new", _system.Files[Exe]);
        Assert.Equal("old", _system.Files[Backup]);
    }

    [Fact]
    public void Clean_up_removes_leftovers_and_reports_what_is_still_in_use()
    {
        _system.Files[Staged] = "partial";
        _system.Files[Backup] = "old";
        _system.Failures["delete " + Backup] = 1;

        Assert.False(Swap.CleanUp());
        Assert.True(Swap.CleanUp());
        Assert.Equal([Exe, Downloaded], _system.Files.Keys.Order());
    }

    private sealed class FakeSystem : IUpdateFiles, IUpdateHandoff
    {
        public Dictionary<string, string> Files { get; } = new();

        /// <summary>How many times each operation fails, by verb and source (destination for copies).</summary>
        public Dictionary<string, int> Failures { get; } = new();

        public List<string> Handoffs { get; } = [];
        public bool Starts { get; set; } = true;
        public Action? OnStart { get; set; }

        public Task CopyAsync(string source, string destination)
        {
            // Even a copy that fails leaves a file behind.
            Files[destination] = "partial";
            FailIfAsked($"copy {destination}");
            Files[destination] = Files[source];
            return Task.CompletedTask;
        }

        public void Move(string source, string destination)
        {
            FailIfAsked($"move {source}");
            if (Files.ContainsKey(destination) || !Files.Remove(source, out var content))
            {
                throw new IOException($"{source} cannot become {destination}");
            }

            Files[destination] = content;
        }

        public void Delete(string path)
        {
            FailIfAsked($"delete {path}");
            Files.Remove(path);
        }

        public void ReleaseInstance() => Handoffs.Add("release");

        public Task<bool> StartAsync(string executable)
        {
            Handoffs.Add($"start {Files[executable]}");
            OnStart?.Invoke();
            return Task.FromResult(Starts);
        }

        public Task ReclaimInstanceAsync()
        {
            Handoffs.Add("reclaim");
            return Task.CompletedTask;
        }

        private void FailIfAsked(string operation)
        {
            if (Failures.TryGetValue(operation, out var left) && left > 0)
            {
                Failures[operation] = left - 1;
                throw new IOException(operation);
            }
        }
    }
}
