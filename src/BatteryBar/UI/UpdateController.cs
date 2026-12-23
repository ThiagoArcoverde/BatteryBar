using System.Net.NetworkInformation;
using BatteryBar.Core.Updates;
using BatteryBar.Infrastructure;

namespace BatteryBar.UI;

internal enum UpdateActivity
{
    /// <summary>Nothing to say: no check was asked for in this run.</summary>
    None,
    Checking,
    UpToDate,
    CheckFailed,
    Downloading,
    Installing,
    InstallFailed,
}

/// <summary>What the tray and the settings window show about updates.</summary>
internal sealed record UpdateView(ReleaseVersion? Available, UpdateActivity Activity)
{
    /// <summary>False when only the release page can be offered.</summary>
    public bool CanInstall { get; init; }

    /// <summary>Fraction downloaded, from 0 to 1.</summary>
    public double Progress { get; init; }

    /// <summary>Set with <see cref="UpdateActivity.InstallFailed"/>.</summary>
    public UpdateFailure Failure { get; init; }

    public bool IsBusy => Activity is UpdateActivity.Checking or UpdateActivity.Downloading or UpdateActivity.Installing;
}

/// <summary>Runs update checks and installs, and publishes their outcome. Used from the UI thread only.</summary>
internal sealed class UpdateController(
    UpdateChecker checker, UpdateDownloader downloader, IUpdateHandoff handoff, CancellationToken shutdown)
{
    private static readonly TimeSpan RestoreRetryDelay = TimeSpan.FromMilliseconds(300);

    private readonly ExecutableSwap? _swap = PublishedApp.Executable is { } executable
        ? new ExecutableSwap(executable, new UpdateFiles(), handoff, RestoreRetryDelay)
        : null;

    // Asked only once an update is known, because the answer writes to the folder.
    private readonly Lazy<bool> _canInstall = new(() => PublishedApp.PackageName is not null && PublishedApp.IsFolderWritable());

    private bool _hasLeftovers = true;

    public event EventHandler? Changed;

    public UpdateView View { get; private set; } = new(null, UpdateActivity.None);

    public async Task LoadAsync()
    {
        await checker.LoadAsync(shutdown);
        Show(UpdateActivity.None);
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

    /// <summary>True when the new version is running and this one must exit.</summary>
    public async Task<bool> InstallAsync()
    {
        if (View is not { IsBusy: false, CanInstall: true, Available: { } version } ||
            _swap is null || PublishedApp.PackageName is not { } package)
        {
            return false;
        }

        Show(UpdateActivity.Downloading);
        _hasLeftovers = true;
        try
        {
            var directory = UpdateFiles.CreateDownloadDirectory();
            var progress = new Progress<double>(ShowProgress);
            var executable = await Task.Run(
                () => downloader.DownloadAsync(version, package, directory, progress, shutdown), shutdown);

            Show(UpdateActivity.Installing);
            await Task.Run(PublishedApp.LoadBundledAssemblies, shutdown);
            await _swap.RunAsync(executable);
            return true;
        }
        catch (UpdateException ex)
        {
            Show(UpdateActivity.InstallFailed, ex.Failure);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show(UpdateActivity.InstallFailed, UpdateFailure.Download);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
        }
        finally
        {
            UpdateFiles.DeleteDownloadDirectories();
        }

        return false;
    }

    /// <summary>Removes the previous version and unfinished downloads. Cheap to call again until it succeeds.</summary>
    public void CleanUp()
    {
        if (_hasLeftovers && !View.IsBusy && _swap is not null)
        {
            _hasLeftovers = !_swap.CleanUp();
            UpdateFiles.DeleteDownloadDirectories();
        }
    }

    private async Task CheckAsync(bool silent)
    {
        if (View.IsBusy)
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

    private void ShowProgress(double progress)
    {
        // Reports are posted, so a late one can arrive after the download ended.
        if (View.Activity == UpdateActivity.Downloading)
        {
            Publish(View with { Progress = progress });
        }
    }

    private void Show(UpdateActivity activity, UpdateFailure failure = default) =>
        Publish(new UpdateView(checker.Available, activity)
        {
            CanInstall = checker.Available is not null && _canInstall.Value,
            Failure = failure,
        });

    private void Publish(UpdateView view)
    {
        View = view;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
