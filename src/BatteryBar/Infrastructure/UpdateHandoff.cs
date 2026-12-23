using System.ComponentModel;
using System.Diagnostics;
using BatteryBar.Core;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

/// <summary>
/// Both ends of the update handshake (docs/updates.md). The version that installs an update is one already published,
/// so the argument, the event name and the meaning of the signal cannot change.
/// </summary>
internal sealed class UpdateHandoff(Func<bool> isSettingsOpen, Action release, Func<Task> reclaim) : IUpdateHandoff
{
    /// <summary>Generous: the first start of a new file waits for the antivirus. A process that exits ends the wait at once.</summary>
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan KillTimeout = TimeSpan.FromSeconds(10);

    public void ReleaseInstance() => release();

    public Task ReclaimInstanceAsync() => reclaim();

    public async Task<bool> StartAsync(string executable)
    {
        var token = Guid.NewGuid();
        using var started = new EventWaitHandle(initialState: false, EventResetMode.ManualReset, EventName(token));
        using var process = Launch(executable, LaunchPolicy.UpdateArguments(token, isSettingsOpen()));
        if (process is null)
        {
            return false;
        }

        var signaled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = ThreadPool.RegisterWaitForSingleObject(
            started, (_, _) => signaled.TrySetResult(), null, StartTimeout, executeOnlyOnce: true);
        await Task.WhenAny(signaled.Task, process.WaitForExitAsync());
        wait.Unregister(null);

        // Asked again instead of trusting which task ended first: a process may signal and exit right after.
        if (started.WaitOne(0))
        {
            return true;
        }

        await StopAsync(process);
        return false;
    }

    /// <summary>Tells the version that started this one that it can exit.</summary>
    public static void SignalStarted(Guid token)
    {
        if (EventWaitHandle.TryOpenExisting(EventName(token), out var started))
        {
            using (started)
            {
                started.Set();
            }
        }
    }

    private static string EventName(Guid token) => $@"Local\BatteryBar.Updated.{token:N}";

    private static Process? Launch(string executable, string arguments)
    {
        var start = new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(executable),
            // A version that needs a missing .NET runtime then exits at once instead of waiting behind a message box.
            Environment = { ["DOTNET_DISABLE_GUI_ERRORS"] = "1" },
        };

        try
        {
            return Process.Start(start);
        }
        catch (Win32Exception ex)
        {
            Debug.WriteLine($"New version not started: {ex.Message}");
            return null;
        }
    }

    private static async Task StopAsync(Process process)
    {
        try
        {
            process.Kill();
            await process.WaitForExitAsync().WaitAsync(KillTimeout);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or TimeoutException)
        {
            Debug.WriteLine($"New version not stopped: {ex.Message}");
        }
    }
}
