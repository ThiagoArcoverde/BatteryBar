using System.Net.NetworkInformation;
using BatteryBar.Core.Updates;

namespace BatteryBar.UI;

internal enum UpdateActivity
{
    /// <summary>Nothing to say: no check was asked for in this run.</summary>
    None,
    Checking,
    UpToDate,
    CheckFailed,
}

/// <summary>What the tray and the settings window show about updates.</summary>
internal sealed record UpdateView(ReleaseVersion? Available, UpdateActivity Activity);

/// <summary>Runs update checks and publishes their outcome. Used from the UI thread only.</summary>
internal sealed class UpdateController(UpdateChecker checker, CancellationToken shutdown)
{
    private UpdateActivity _activity;

    public event EventHandler? Changed;

    public UpdateView View => new(checker.Available, _activity);

    public async Task LoadAsync()
    {
        await checker.LoadAsync(shutdown);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The automatic check: at most one a day, and silent when it fails.</summary>
    public async Task CheckIfDueAsync()
    {
        // Without a network nothing is sent, so the day's check is not spent (typical right after signing in).
        if (checker.IsAutomaticCheckDue && NetworkInterface.GetIsNetworkAvailable())
        {
            await CheckAsync(silent: true);
        }
    }

    public Task CheckNowAsync() => CheckAsync(silent: false);

    private async Task CheckAsync(bool silent)
    {
        if (_activity == UpdateActivity.Checking)
        {
            return;
        }

        Show(UpdateActivity.Checking);
        try
        {
            var result = await checker.CheckAsync(shutdown);
            Show(result switch
            {
                UpdateCheckResult.UpToDate => UpdateActivity.UpToDate,
                UpdateCheckResult.Failed when !silent => UpdateActivity.CheckFailed,
                _ => UpdateActivity.None,
            });
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
        }
    }

    private void Show(UpdateActivity activity)
    {
        _activity = activity;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
