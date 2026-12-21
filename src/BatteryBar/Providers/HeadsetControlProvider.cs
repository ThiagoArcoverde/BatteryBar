using System.Diagnostics;
using BatteryBar.Core;
using BatteryBar.Core.HeadsetControl;

namespace BatteryBar.Providers;

/// <summary>
/// Optional bridge to HeadsetControl (https://github.com/Sapd/HeadsetControl). Used only when
/// <c>headsetcontrol.exe</c> is next to BatteryBar or on PATH; it is never bundled.
/// </summary>
internal sealed class HeadsetControlProvider : IBatteryProvider
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private readonly Lazy<string?> _executable = new(FindExecutable);

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
    {
        if (_executable.Value is not { } exe)
        {
            return [];
        }

        using var process = Process.Start(new ProcessStartInfo(exe, "-b -o json")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        if (process is null)
        {
            return [];
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return HeadsetControlOutput.Parse(output, DateTimeOffset.Now);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            return [];
        }
    }

    private static string? FindExecutable()
    {
        const string name = "headsetcontrol.exe";
        var local = Path.Combine(AppContext.BaseDirectory, name);
        if (File.Exists(local))
        {
            return local;
        }

        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(dir => Path.Combine(dir.Trim(), name))
            .FirstOrDefault(File.Exists);
    }
}
