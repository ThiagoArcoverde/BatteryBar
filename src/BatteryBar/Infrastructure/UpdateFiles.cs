using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

internal sealed class UpdateFiles : IUpdateFiles
{
    private const string DownloadPrefix = "BatteryBar-update-";

    public async Task CopyAsync(string source, string destination)
    {
        await using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await input.CopyToAsync(output);

        // The rename must not reach the disk before the content does: a power cut would leave an empty executable.
        await Task.Run(() => output.Flush(flushToDisk: true));
    }

    public void Move(string source, string destination) => File.Move(source, destination);

    public void Delete(string path) => File.Delete(path);

    public static string CreateDownloadDirectory() => Directory.CreateTempSubdirectory(DownloadPrefix).FullName;

    /// <summary>Best effort: also removes folders left by a run that was interrupted.</summary>
    public static void DeleteDownloadDirectories()
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(Path.GetTempPath(), DownloadPrefix + "*"))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Update download not deleted: {ex.Message}");
        }
    }
}
