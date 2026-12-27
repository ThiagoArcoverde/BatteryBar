using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Core.Updates;
using BatteryBar.Infrastructure;

namespace BatteryBar.UI;

internal sealed record Option<T>(T Value, string Label)
{
    // Screen readers announce a combo item by its ToString().
    public override string ToString() => Label;
}

public partial class SettingsWindow : Window
{
    private static readonly int[] Intervals = [30, 60, 120, 300];

    private readonly Func<AppSettings> _getSettings;
    private readonly Action<AppSettings> _saveSettings;
    private readonly DeviceSupport _support;
    private IReadOnlyList<BatteryReading> _readings = [];
    private UpdateView _update = new(null, UpdateActivity.None);
    private AddDeviceWindow? _addDevice;
    private bool _loading;

    internal SettingsWindow(
        Func<AppSettings> getSettings, Action<AppSettings> saveSettings, Action refresh, Action checkForUpdates,
        Action installUpdate, DeviceSupport support, bool welcome)
    {
        _support = support;
        _getSettings = getSettings;
        _saveSettings = saveSettings;
        InitializeComponent();
        ApplyTexts();
        LoadSettings();
        WelcomeCard.Visibility = welcome ? Visibility.Visible : Visibility.Collapsed;

        AlertsMasterSwitch.Click += (_, _) =>
        {
            Save(s => s with { AlertsEnabled = AlertsMasterSwitch.IsChecked == true });
            ApplyAlertsState();
            ShowReadings(_readings);
        };
        ThresholdSlider.ValueChanged += (_, _) =>
        {
            ThresholdValue.Text = $"{(int)ThresholdSlider.Value}%";
            Save(s => s with { DefaultThreshold = (int)ThresholdSlider.Value });
        };
        ThemeCombo.SelectionChanged += (_, _) =>
            Save(s => s with { Theme = ((Option<ThemePreference>)ThemeCombo.SelectedItem).Value });
        PercentageSizeCombo.SelectionChanged += (_, _) =>
        {
            Save(s => s with { PercentageSize = ((Option<PercentageSize>)PercentageSizeCombo.SelectedItem).Value });
            ShowOutline();
        };
        OutlineCombo.SelectionChanged += (_, _) =>
            Save(s => s with { OutlineStrength = ((Option<OutlineStrength>)OutlineCombo.SelectedItem).Value });
        IntervalCombo.SelectionChanged += (_, _) =>
            Save(s => s with { PollIntervalSeconds = ((Option<int>)IntervalCombo.SelectedItem).Value });
        StartupSwitch.Click += (_, _) => Save(s => s with { StartWithWindows = StartupSwitch.IsChecked == true });
        StartMenuSwitch.Click += (_, _) => ApplyStartMenu();
        UpdateSwitch.Click += (_, _) => Save(s => s with { CheckForUpdates = UpdateSwitch.IsChecked == true });
        CheckNowButton.Click += (_, _) => checkForUpdates();
        InstallButton.Click += (_, _) => installUpdate();
        TaskbarSettingsButton.Click += (_, _) => Open("ms-settings:taskbar");

        RefreshButton.Click += (_, _) => refresh();
        AddDeviceButton.Click += (_, _) => AddDevice(w => w.ShowDevices());
        HaveProfileButton.Click += (_, _) => AddDevice(w => w.ShowInstall());
        DragOver += (_, e) => ProfileDrop.Accept(e);
        // Explorer waits for the drop to return, so the dialog only opens after it.
        Drop += (_, e) =>
        {
            var files = ProfileDrop.Files(e);
            Dispatcher.BeginInvoke(() => AddDevice(w => w.ShowInstall(files)));
        };
        Loaded += (_, _) => ShowAddedProfiles();
        ExportHidLink.Click += (_, _) => Open(HidReport.Write(AppPaths.HidReportFile));
        OpenProfilesLink.Click += (_, _) =>
        {
            Directory.CreateDirectory(AppPaths.ProfilesDirectory);
            Open(AppPaths.ProfilesDirectory);
        };
        UpdateNotesLink.Click += (_, _) => OpenReleasePage();
        RepoLink.Click += (_, _) => Open(AppPaths.RepositoryUrl);
    }

    internal void ShowReadings(IReadOnlyList<BatteryReading> readings)
    {
        _readings = readings;
        var settings = _getSettings();
        NoDevicesText.Text = Strings.NoDevices;
        DeviceList.ItemsSource = readings.Select(r => new DeviceRow(r, settings, _support.Catalog.IsBeingTested(r), update => Save(update))).ToArray();
        NoDevicesCard.Visibility = readings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SummaryText.Text = Strings.Summary(readings.Count, DateTime.Now);
        ShowAddedProfiles();
        _addDevice?.ShowReadings();
    }

    internal void ShowUpdate(UpdateView update)
    {
        _update = update;
        UpdateAvailableText.Visibility = update.Available is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateAvailableRun.Text = update.Available is { } version ? Strings.UpdateAvailable(version.ToString()) : "";
        UpdateNotesRun.Text = update.CanInstall ? Strings.ReleaseNotes : Strings.NotesAndDownload;
        InstallButton.Visibility = update.CanInstall ? Visibility.Visible : Visibility.Collapsed;
        InstallButton.IsEnabled = CheckNowButton.IsEnabled = !update.IsBusy;
        // Once the new version starts, it is the one that owns the settings.
        IsEnabled = update.Activity != UpdateActivity.Installing;
        UpdateStatus.Text = update.Activity switch
        {
            UpdateActivity.Checking => Strings.CheckingForUpdates,
            UpdateActivity.UpToDate => Strings.UpToDate,
            UpdateActivity.CheckFailed => Strings.UpdateCheckFailed,
            UpdateActivity.Downloading => Strings.Downloading(update.Progress),
            UpdateActivity.Installing => Strings.Installing,
            UpdateActivity.InstallFailed => Strings.InstallFailed(update.Failure),
            _ => "",
        };
        UpdateStatus.Visibility = UpdateStatus.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void BringUpdateIntoView() => UpdateRow.BringIntoView();

    private void AddDevice(Action<AddDeviceWindow> open)
    {
        if (_addDevice is not null)
        {
            return;
        }

        _addDevice = new AddDeviceWindow(_support) { Owner = this };
        try
        {
            open(_addDevice);
            _addDevice.ShowDialog();
        }
        finally
        {
            _addDevice = null;
        }

        ShowAddedProfiles();
    }

    private async void ShowAddedProfiles()
    {
        var installed = _support.Catalog.Installed;
        if (installed.Count > 0)
        {
            var connected = await _support.ConnectedAsync();
            // The list may have changed while the devices were being listed.
            installed = _support.Catalog.Installed;
            var rows = installed.Select(f =>
            {
                var state = ProfileCatalog.StatusOf(f, connected, _readings, default, out var reading);
                return new AddedProfileRow(f, state, f.CanBeConfirmedBy(reading));
            }).ToArray();
            if (AddedList.ItemsSource is not AddedProfileRow[] shown || !shown.SequenceEqual(rows))
            {
                // Only when something changed: new rows take the keyboard focus away from the old ones.
                AddedList.ItemsSource = rows;
            }
        }

        AddedCard.Visibility = installed.Count > 0 || AddedError.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AddedList.Visibility = installed.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCheckProfile(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is AddedProfileRow row)
        {
            AddDevice(w => w.ShowTrial(row.File));
        }
    }

    private void OnRemoveProfile(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not AddedProfileRow row)
        {
            return;
        }

        AddedError.Text = _support.TryRemove(row.File) ? "" : Strings.ProfileNotRemoved(row.Name);
        AddedError.Visibility = AddedError.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowAddedProfiles();
        AddDeviceButton.Focus();
    }

    private void OpenReleasePage()
    {
        if (_update.Available is { } version)
        {
            Open(Release.PageUrl(version));
        }
    }

    private void ApplyTexts()
    {
        RefreshButton.ToolTip = Strings.RefreshNow;
        DevicesTitle.Text = Strings.Devices;
        // Replaced by the first readings.
        NoDevicesText.Text = Strings.Searching;
        WelcomeTitle.Text = Strings.WelcomeTitle;
        WelcomeHint.Text = Strings.WelcomeHint;
        TaskbarSettingsButton.Content = Strings.TaskbarSettings;
        AlertsTitle.Text = Strings.Alerts;
        AlertsMasterLabel.Text = Strings.AlertsMaster;
        AlertsMasterHint.Text = Strings.AlertsMasterHint;
        ThresholdLabel.Text = Strings.DefaultThresholdLabel;
        ThresholdHint.Text = Strings.DefaultThresholdHint;
        GeneralTitle.Text = Strings.General;
        ThemeLabel.Text = Strings.Theme;
        ThemeHint.Text = Strings.ThemeHint;
        PercentageSizeLabel.Text = Strings.PercentageSizeLabel;
        PercentageSizeHint.Text = Strings.PercentageSizeHint;
        AutomationProperties.SetName(PercentageSizeCombo, Strings.PercentageSizeLabel);
        OutlineLabel.Text = Strings.OutlineLabel;
        OutlineHint.Text = Strings.OutlineHint;
        AutomationProperties.SetName(OutlineCombo, Strings.OutlineLabel);
        IntervalLabel.Text = Strings.RefreshEvery;
        IntervalHint.Text = Strings.RefreshHint;
        StartupLabel.Text = Strings.StartWithWindows;
        StartupHint.Text = Strings.StartupHint;
        StartMenuLabel.Text = Strings.ShowInStartMenu;
        StartMenuHint.Text = Strings.StartMenuHint;
        UpdateLabel.Text = Strings.CheckForUpdates;
        UpdateHint.Text = Strings.CheckForUpdatesHint;
        CheckNowButton.Content = Strings.CheckNow;
        InstallButton.Content = Strings.Install;
        MissingTitle.Text = Strings.MissingDevice;
        MissingHint.Text = Strings.MissingDeviceHint;
        AddDeviceButton.Content = Strings.AddDevice;
        HaveProfileButton.Content = Strings.HaveProfile;
        AddedTitle.Text = Strings.AddedProfiles;
        ProfileWritersRun.Text = Strings.ProfileWriters;
        ExportHidRun.Text = Strings.ExportHid;
        OpenProfilesRun.Text = Strings.OpenProfiles;
        VersionText.Text = $"BatteryBar {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}";
    }

    private void LoadSettings()
    {
        _loading = true;
        var settings = _getSettings();

        AlertsMasterSwitch.IsChecked = settings.AlertsEnabled;
        ThresholdSlider.Value = settings.DefaultThreshold;
        ThresholdValue.Text = $"{settings.DefaultThreshold}%";

        Option<ThemePreference>[] themes =
        [
            new(ThemePreference.System, Strings.ThemeSystem),
            new(ThemePreference.Light, Strings.ThemeLight),
            new(ThemePreference.Dark, Strings.ThemeDark),
        ];
        ThemeCombo.ItemsSource = themes;
        ThemeCombo.SelectedItem = themes.First(t => t.Value == settings.Theme);

        Option<PercentageSize>[] percentageSizes =
        [
            new(PercentageSize.Small, Strings.PercentageSizeSmall),
            new(PercentageSize.Large, Strings.PercentageSizeLarge),
            new(PercentageSize.NumberOnly, Strings.PercentageSizeNumberOnly),
        ];
        PercentageSizeCombo.ItemsSource = percentageSizes;
        PercentageSizeCombo.SelectedItem = percentageSizes.First(p => p.Value == settings.PercentageSize);

        Option<OutlineStrength>[] outlines =
        [
            new(OutlineStrength.None, Strings.OutlineNone),
            new(OutlineStrength.Thin, Strings.OutlineThin),
            new(OutlineStrength.Normal, Strings.OutlineNormal),
            new(OutlineStrength.Thick, Strings.OutlineThick),
        ];
        OutlineCombo.ItemsSource = outlines;
        ShowOutline();

        var intervals = Intervals.Union([settings.PollIntervalSeconds]).Order()
            .Select(s => new Option<int>(s, Strings.Seconds(s))).ToArray();
        IntervalCombo.ItemsSource = intervals;
        IntervalCombo.SelectedItem = intervals.First(i => i.Value == settings.PollIntervalSeconds);

        StartupSwitch.IsChecked = settings.StartWithWindows;
        StartMenuSwitch.IsChecked = StartMenuShortcut.Exists;
        UpdateSwitch.IsChecked = settings.CheckForUpdates;
        ApplyAlertsState();
        _loading = false;
    }

    private void ApplyAlertsState() => ThresholdRow.IsEnabled = AlertsMasterSwitch.IsChecked == true;

    /// <summary>Until the user picks an outline, the one in use depends on the percentage size.</summary>
    private void ShowOutline()
    {
        var wasLoading = _loading;
        // Showing the outline in use is not picking it.
        _loading = true;
        var outline = _getSettings().EffectiveOutline;
        OutlineCombo.SelectedItem = OutlineCombo.Items.Cast<Option<OutlineStrength>>().First(o => o.Value == outline);
        _loading = wasLoading;
    }

    private void ApplyStartMenu()
    {
        try
        {
            StartMenuShortcut.Apply(StartMenuSwitch.IsChecked == true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException)
        {
            // A locked-down profile must not crash the app; the switch goes back to what is really there.
        }

        StartMenuSwitch.IsChecked = StartMenuShortcut.Exists;
    }

    private void Save(Func<AppSettings, AppSettings> update)
    {
        if (!_loading)
        {
            _saveSettings(update(_getSettings()));
        }
    }

    private static void Open(string target) =>
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}

internal sealed record AddedProfileRow(InstalledProfile File, ProfileStatus State, bool CanConfirm)
{
    public string Name => File.Name;
    public string Glyph => State == ProfileStatus.Unusable ? "\uE7BA" : TrayIconRenderer.Glyph(File.Kind);
    public string Status => File.Content.Problem is { } problem ? Strings.Problem(problem)
        : File.TestLevel is not null ? Strings.TrialStatus(State, CanConfirm)
        : Strings.Status(State);
    public Visibility CheckVisibility => File.TestLevel is not null && File.Content.Problem is null ? Visibility.Visible : Visibility.Collapsed;
    public string CheckText => Strings.CheckProfile;
    public string CheckLabel => Strings.CheckProfileLabel(Name);
    public string RemoveLabel => Strings.RemoveProfile(Name);
    public string RemoveHint => Strings.RemoveProfileHint;
}

internal sealed class DeviceRow : INotifyPropertyChanged
{
    private static readonly Brush LowBrush = Frozen(0xE5, 0x48, 0x4D);
    private static readonly Brush MediumBrush = Frozen(0xF5, 0xA5, 0x24);
    private static readonly Brush HighBrush = Frozen(0x30, 0xA4, 0x6C);

    private readonly string _id;
    private readonly Action<Func<AppSettings, AppSettings>> _save;
    private readonly DeviceKind _detected;
    private DeviceSettings _settings;

    public DeviceRow(BatteryReading reading, AppSettings settings, bool beingTested, Action<Func<AppSettings, AppSettings>> save)
    {
        _id = reading.DeviceId;
        _save = save;
        _settings = settings.For(_id);

        Name = reading.Name;
        Percent = reading.Percent;
        Detail = $"{reading.Source}{(beingTested ? $" ({Strings.BeingTested})" : "")} · {Strings.Updated} {reading.ReadAt:HH:mm}" +
                 (reading.IsCharging == true ? $" · {Strings.Charging}" : "");
        LevelBrush = reading.IsCharging == true ? HighBrush : BatteryLevels.Classify(Percent, settings.ThresholdFor(_id)) switch
        {
            BatteryLevel.Low => LowBrush,
            BatteryLevel.Medium => MediumBrush,
            _ => HighBrush,
        };

        // The reading arrives with the kind already resolved, user override included; show what detection alone gives.
        _detected = reading.Kind;
        KindOptions =
        [
            new Option<DeviceKind?>(null, Strings.DetectedKind(Strings.Kind(_detected))),
            .. Enum.GetValues<DeviceKind>().Select(k => new Option<DeviceKind?>(k, Strings.Kind(k))),
        ];
        Glyph = TrayIconRenderer.Glyph(settings.KindFor(reading));
        GlobalAlertsEnabled = settings.AlertsEnabled;
        ChargingVisibility = reading.IsCharging == true ? Visibility.Visible : Visibility.Collapsed;

        ThresholdOptions =
        [
            new Option<int?>(null, $"{Strings.DefaultThreshold} ({settings.DefaultThreshold}%)"),
            .. Enumerable.Range(1, 10).Select(i => new Option<int?>(i * 5, $"{i * 5}%")),
        ];
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name { get; }
    public int Percent { get; }
    public string PercentText => $"{Percent}%";
    public string Detail { get; }
    public Brush LevelBrush { get; }
    public string ShowInTrayLabel => Strings.ShowInTray;
    public string AlertLabel => Strings.Alert;
    public string KindLabel => Strings.KindLabel;
    public string ThresholdLabel => Strings.Limit;
    public bool ThresholdEnabled => GlobalAlertsEnabled && AlertsEnabled;
    public bool GlobalAlertsEnabled { get; }
    public Visibility ChargingVisibility { get; }
    public IReadOnlyList<Option<int?>> ThresholdOptions { get; }
    public IReadOnlyList<Option<DeviceKind?>> KindOptions { get; }
    public string Glyph { get; private set; }

    public Option<DeviceKind?> Kind
    {
        get => KindOptions.FirstOrDefault(o => o.Value == _settings.Kind) ?? KindOptions[0];
        set
        {
            if (value is not null && value.Value != _settings.Kind)
            {
                Glyph = TrayIconRenderer.Glyph(value.Value ?? _detected);
                Update(_settings with { Kind = value.Value });
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Glyph)));
            }
        }
    }

    public bool ShowInTray
    {
        get => _settings.ShowInTray;
        set => Update(_settings with { ShowInTray = value });
    }

    public bool AlertsEnabled
    {
        get => _settings.AlertsEnabled;
        set
        {
            Update(_settings with { AlertsEnabled = value });
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThresholdEnabled)));
        }
    }

    public Option<int?> Threshold
    {
        get => ThresholdOptions.FirstOrDefault(o => o.Value == _settings.Threshold) ?? ThresholdOptions[0];
        set
        {
            if (value is not null && value.Value != _settings.Threshold)
            {
                Update(_settings with { Threshold = value.Value });
            }
        }
    }

    private void Update(DeviceSettings settings, [CallerMemberName] string? property = null)
    {
        _settings = settings;
        _save(s => s.WithDevice(_id, settings));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
