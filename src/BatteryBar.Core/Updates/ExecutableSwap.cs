namespace BatteryBar.Core.Updates;

/// <summary>Port: the file operations of a swap. They throw <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/>.</summary>
public interface IUpdateFiles
{
    /// <summary>Copies and flushes to disk, replacing the destination.</summary>
    Task CopyAsync(string source, string destination);

    void Move(string source, string destination);

    /// <summary>Does nothing when the file does not exist.</summary>
    void Delete(string path);
}

/// <summary>Port: hands the running app over to another process.</summary>
public interface IUpdateHandoff
{
    /// <summary>Lets a new process become the single instance.</summary>
    void ReleaseInstance();

    /// <summary>
    /// Starts the new version and waits until it reports that it is running. When false, no process it started is left.
    /// </summary>
    Task<bool> StartAsync(string executable);

    /// <summary>Goes back to being the single instance.</summary>
    Task ReclaimInstanceAsync();
}

/// <summary>
/// Replaces the running executable and starts the new one, or puts everything back. Windows does not let a running
/// executable be overwritten or deleted, but it can be renamed.
/// </summary>
public sealed class ExecutableSwap(string executable, IUpdateFiles files, IUpdateHandoff handoff, TimeSpan retryDelay)
{
    private const int RestoreAttempts = 10;

    // Specific suffixes: a file such as BatteryBar.exe.old may be a backup the user made, and these get deleted.
    private readonly string _staged = StagedPath(executable);
    private readonly string _backup = executable + ".update-backup";

    /// <summary>Where the new version waits, beside the executable it will replace.</summary>
    public static string StagedPath(string executable) => executable + ".update-new";

    /// <summary>
    /// Returns once the new version is running: the caller must then exit. There is no cancellation, because stopping
    /// halfway would skip the way back.
    /// </summary>
    /// <exception cref="UpdateException">The current version keeps running.</exception>
    public async Task RunAsync(string newExecutable)
    {
        try
        {
            // The slow part happens beside the executable first, so the exchange is only two renames on one volume.
            files.Delete(_backup);
            await files.CopyAsync(newExecutable, _staged);
            files.Move(executable, _backup);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            TryDelete(_staged);
            throw new UpdateException(UpdateFailure.Replace, ex);
        }

        try
        {
            files.Move(_staged, executable);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            var restored = await TryMoveAsync(_backup, executable);
            TryDelete(_staged);
            throw new UpdateException(restored ? UpdateFailure.Replace : UpdateFailure.Restore, ex);
        }

        handoff.ReleaseInstance();
        if (await handoff.StartAsync(executable))
        {
            return;
        }

        var recovered = await RestoreAsync();
        await handoff.ReclaimInstanceAsync();
        throw new UpdateException(recovered ? UpdateFailure.Start : UpdateFailure.Restore);
    }

    /// <summary>
    /// Removes what an update left behind. False while something is still in use, such as the backup of a version that
    /// has not finished exiting: try again later.
    /// </summary>
    public bool CleanUp() => TryDelete(_staged) & TryDelete(_backup);

    private async Task<bool> RestoreAsync()
    {
        // Renamed instead of deleted: that works even if something still has the new executable open.
        if (!await TryMoveAsync(executable, _staged))
        {
            return false;
        }

        if (!await TryMoveAsync(_backup, executable))
        {
            // A version that may not start is still better than no executable at all.
            await TryMoveAsync(_staged, executable);
            return false;
        }

        TryDelete(_staged);
        return true;
    }

    /// <summary>Retries because an antivirus may hold a file it has just seen for a moment.</summary>
    private async Task<bool> TryMoveAsync(string source, string destination)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                files.Move(source, destination);
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                if (attempt == RestoreAttempts)
                {
                    return false;
                }

                await Task.Delay(retryDelay);
            }
        }
    }

    private bool TryDelete(string path)
    {
        try
        {
            files.Delete(path);
            return true;
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return false;
        }
    }

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException;
}
