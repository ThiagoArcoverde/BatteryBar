using System.Windows;
using System.Windows.Threading;
using BatteryBar.Core;
using BatteryBar.Core.Updates;
using BatteryBar.Infrastructure;
using BatteryBar.Native;
using BatteryBar.Providers;
using BatteryBar.UI;

namespace BatteryBar;

public partial class App : Application
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly DispatcherTimer _timer = new();
    private SingleInstance? _singleInstance;
    private ISettingsStore _store = null!;
    private AppSettings _settings = new();
    private BatteryMonitor _monitor = null!;
    private ProfileHidBatteryProvider? _profileProvider;
    private UpdateController _updates = null!;
    private TrayController? _tray;
    private SettingsWindow? _window;
    private IReadOnlyList<BatteryReading>? _readings;
    private bool _refreshing;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var background = LaunchPolicy.IsBackground(e.Args);
        _singleInstance = new SingleInstance();
        if (!_singleInstance.IsFirst)
        {
            if (!background)
            {
                _singleInstance.ActivateFirst();
            }

            Shutdown();
            return;
        }

        _store = new JsonSettingsStore(AppPaths.SettingsFile);
        var firstRun = !_store.Exists;
        _settings = await _store.LoadAsync(_shutdown.Token);
        ApplyTheme(_settings.Theme);

        var profiles = new Lazy<IReadOnlyList<Core.Hid.HidBatteryProfile>>(() => ProfileLoader.Load(AppPaths.ProfilesDirectory));
        _profileProvider = new ProfileHidBatteryProvider(() => profiles.Value, HidDevices.Enumerate);
        _profileProvider.PushedReadingChanged += (_, _) => Dispatcher.BeginInvoke(async () => await RefreshAsync());
        _monitor = new BatteryMonitor([
            // Most specific first: a vendor profile knows more (charging state) than the generic sources.
            _profileProvider,
            new LogitechBatteryProvider(HidDevices.Enumerate),
            new RazerBatteryProvider(HidDevices.Enumerate),
            new HeadsetControlProvider(),
            new StandardHidBatteryProvider(HidDevices.Enumerate),
            new BluetoothBatteryProvider(),
        ]);

        _tray = new TrayController();
        _tray.RefreshRequested += async (_, _) => await RefreshAsync();
        _tray.SettingsRequested += (_, _) => ShowSettings();
        _tray.UpdateRequested += (_, _) =>
        {
            ShowSettings();
            _window?.BringUpdateIntoView();
        };
        _tray.ExitRequested += (_, _) => Shutdown();

        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _updates = new UpdateController(
            new UpdateChecker(
                new GitHubReleaseSource(AppPaths.Version?.ToString() ?? "dev"),
                new JsonUpdateStateStore(AppPaths.UpdateStateFile),
                TimeProvider.System,
                AppPaths.Version),
            _shutdown.Token);
        _updates.Changed += (_, _) =>
        {
            _tray.ShowUpdate(_updates.View);
            _window?.ShowUpdate(_updates.View);
        };
        await _updates.LoadAsync();

        _timer.Interval = TimeSpan.FromSeconds(_settings.PollIntervalSeconds);
        _timer.Tick += async (_, _) =>
        {
            // The first automatic check comes one interval after the start, not while Windows is still signing in.
            _ = CheckForUpdatesIfDueAsync();
            await RefreshAsync();
        };
        _timer.Start();

        var view = LaunchPolicy.ViewFor(background, StartupRegistration.MigrateLegacyEntry(), firstRun);
        if (view == LaunchView.Welcome)
        {
            // Creates the settings file, which marks the first run as done.
            await _store.SaveAsync(_settings, _shutdown.Token);
        }

        if (view != LaunchView.None)
        {
            ShowSettings(welcome: view == LaunchView.Welcome);
        }

        _singleInstance.Listen(() => Dispatcher.BeginInvoke(() => ShowSettings()));

        await RefreshAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shutdown.Cancel();
        _timer.Stop();
        _profileProvider?.Dispose();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private async Task RefreshAsync()
    {
        if (_refreshing || _tray is null)
        {
            return;
        }

        _refreshing = true;
        try
        {
            var snapshot = await _monitor.RefreshAsync(_settings, _shutdown.Token);
            _readings = snapshot.Readings;
            _tray.Update(_readings, _settings);
            _window?.ShowReadings(_readings);

            foreach (var alert in snapshot.Alerts)
            {
                _tray.ShowAlert(alert);
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
        finally
        {
            _refreshing = false;
        }
    }

    private Task CheckForUpdatesIfDueAsync() =>
        _settings.CheckForUpdates ? _updates.CheckIfDueAsync() : Task.CompletedTask;

    private void ShowSettings(bool welcome = false)
    {
        if (_window is null)
        {
            _window = new SettingsWindow(
                () => _settings, OnSettingsChanged, () => _ = RefreshAsync(), () => _ = _updates.CheckNowAsync(), welcome);
            _window.ShowUpdate(_updates.View);
            _window.Closed += (_, _) => _window = null;
            if (_readings is not null)
            {
                _window.ShowReadings(_readings);
            }

            _window.Show();
        }

        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
    }

    private async void OnSettingsChanged(AppSettings updated)
    {
        var previous = _settings;
        _settings = updated.Normalized();

        if (previous.Theme != _settings.Theme)
        {
            ApplyTheme(_settings.Theme);
        }

        if (previous.StartWithWindows != _settings.StartWithWindows)
        {
            StartupRegistration.Apply(_settings.StartWithWindows);
        }

        if (previous.PollIntervalSeconds != _settings.PollIntervalSeconds)
        {
            _timer.Interval = TimeSpan.FromSeconds(_settings.PollIntervalSeconds);
        }

        if (!previous.CheckForUpdates && _settings.CheckForUpdates)
        {
            _ = CheckForUpdatesIfDueAsync();
        }

        _tray?.Update(_readings ?? [], _settings);
        await _store.SaveAsync(_settings, _shutdown.Token);
    }

    private void OnUserPreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        // Taskbar light/dark switch: redraw icons with readable colors.
        if (e.Category == Microsoft.Win32.UserPreferenceCategory.General)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _tray?.ApplyMenuTheme();
                _tray?.Update(_readings ?? [], _settings);
            });
        }
    }

#pragma warning disable WPF0001 // Fluent ThemeMode is marked experimental but is the built-in light/dark support.
    private void ApplyTheme(ThemePreference theme) => ThemeMode = theme switch
    {
        ThemePreference.Light => ThemeMode.Light,
        ThemePreference.Dark => ThemeMode.Dark,
        _ => ThemeMode.System,
    };
#pragma warning restore WPF0001
}
