using BatteryBar.Native;

namespace BatteryBar.Infrastructure;

/// <summary>Keeps one process per user session and lets later launches ask it to show itself.</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle _activation;
    private readonly Mutex _mutex;
    private RegisteredWaitHandle? _registration;

    public SingleInstance()
    {
        // The event comes first: a launch that loses the mutex can then signal a first instance that is still starting.
        _activation = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, @"Local\BatteryBar.Activate");
        _mutex = new Mutex(initiallyOwned: true, @"Local\BatteryBar.SingleInstance", out var isFirst);
        IsFirst = isFirst;
    }

    public bool IsFirst { get; }

    /// <summary>Calls <paramref name="onActivated"/> on a pool thread whenever another launch asks for the window.</summary>
    public void Listen(Action onActivated) =>
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _activation, (_, _) => onActivated(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void ActivateFirst()
    {
        // Windows only lets the process the user just started take the foreground; hand that right over.
        NativeMethods.AllowSetForegroundWindow(NativeMethods.AnyProcess);
        _activation.Set();
    }

    public void Dispose()
    {
        _registration?.Unregister(null);
        _activation.Dispose();
        _mutex.Dispose();
    }
}
