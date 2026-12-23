using Microsoft.VisualBasic.FileIO;

namespace BatteryBar.Infrastructure;

internal static class RecycleBin
{
    /// <exception cref="IOException">The file is in use, or the user cancelled.</exception>
    public static void Send(string path)
    {
        try
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        catch (OperationCanceledException ex)
        {
            throw new IOException("The file was not deleted.", ex);
        }
    }
}
