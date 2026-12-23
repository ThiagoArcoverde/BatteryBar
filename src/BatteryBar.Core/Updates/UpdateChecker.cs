namespace BatteryBar.Core.Updates;

/// <summary>What is remembered between runs.</summary>
public sealed record UpdateState
{
    public DateTimeOffset? LastCheck { get; init; }

    /// <summary>The latest release seen, newer than the running version or not.</summary>
    public string? LatestVersion { get; init; }
}

/// <summary>Port: persistence for <see cref="UpdateState"/>. Best effort: it must not throw when the file is not usable.</summary>
public interface IUpdateStateStore
{
    Task<UpdateState> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(UpdateState state, CancellationToken cancellationToken);
}

public enum UpdateCheckResult
{
    UpToDate,
    Available,
    Failed,
}

/// <param name="current">The running version; null (a local pre-release build) never finds updates.</param>
public sealed class UpdateChecker(
    IReleaseSource source, IUpdateStateStore store, TimeProvider clock, ReleaseVersion? current)
{
    public static readonly TimeSpan AutomaticInterval = TimeSpan.FromDays(1);

    private UpdateState _state = new();

    /// <summary>The known release, only while it is newer than the running version.</summary>
    public ReleaseVersion? Available =>
        ReleaseVersion.TryParse(_state.LatestVersion, out var latest) && current is { } running && latest > running
            ? latest
            : null;

    /// <summary>A last check far in the future means the clock was wrong back then; it must not block checks forever.</summary>
    public bool IsAutomaticCheckDue =>
        _state.LastCheck is not { } last || (clock.GetUtcNow() - last).Duration() >= AutomaticInterval;

    public async Task LoadAsync(CancellationToken cancellationToken) =>
        _state = await store.LoadAsync(cancellationToken);

    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        // Saved before asking, so a failure, or the app closing halfway, also waits for the next day.
        _state = _state with { LastCheck = clock.GetUtcNow() };
        await store.SaveAsync(_state, cancellationToken);

        Release? latest;
        try
        {
            latest = await source.GetLatestAsync(cancellationToken);
        }
        catch (ReleaseSourceException)
        {
            return UpdateCheckResult.Failed;
        }

        _state = _state with { LatestVersion = latest?.Version.ToString() };
        await store.SaveAsync(_state, cancellationToken);
        return Available is null ? UpdateCheckResult.UpToDate : UpdateCheckResult.Available;
    }
}
