using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Infrastructure;
using Microsoft.Win32;

namespace BatteryBar.UI;

/// <summary>Guides the user from "my device is missing" to a detected profile or a support request, and from a profile to a reading.</summary>
public partial class AddDeviceWindow : Window
{
    private static readonly TimeSpan ReplugInterval = TimeSpan.FromMilliseconds(600);

    private readonly DeviceSupport _support;
    private readonly Stack<Action> _back = new();
    private FrameworkElement? _page;
    private Action? _reopen;
    private CancellationTokenSource? _running;
    private ConnectedDevice? _device;
    private SharedReports? _captured;
    private (string Text, IReadOnlyList<int> Levels)? _profileToShare;
    private InstalledProfile? _trial;
    private BatteryReading? _trialReading;
    private ProfileInstallation? _installation;
    private int? _testLevel;
    private InstalledProfile? _installed;
    private DateTimeOffset _installedAt;

    internal AddDeviceWindow(DeviceSupport support)
    {
        _support = support;
        InitializeComponent();
        ApplyTexts();
        foreach (var page in Pages)
        {
            page.Visibility = Visibility.Collapsed;
        }

        BackButton.Click += (_, _) => GoBack();
        DetectButton.Click += (_, _) => Detect();
        LevelBox.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Detect();
            }
        };
        DontKnowLevelButton.Click += (_, _) => AskForDevice();
        StopListeningButton.Click += (_, _) => GoBack();
        FoundYesButton.Click += (_, _) => AddFound();
        FoundNoButton.Click += (_, _) => AskForDevice();
        SeveralCloseButton.Click += (_, _) => Close();
        SeveralAskButton.Click += (_, _) => AskForDevice();
        TrialYesButton.Click += (_, _) => ConfirmTrial();
        TrialNoButton.Click += (_, _) => DiscardTrial();
        ConfirmedCloseButton.Click += (_, _) => Close();
        ShareButton.Click += (_, _) => ShareProfile();
        // Not Click: a screen reader toggles the box without one.
        IncludeReportsBox.Checked += (_, _) => ShowRequest();
        IncludeReportsBox.Unchecked += (_, _) => ShowRequest();
        ModelBox.TextChanged += (_, _) => ShowRequest();
        GitHubButton.Click += (_, _) => AskOnGitHub();
        CopyButton.Click += (_, _) => ShowAskStatus(TryCopy() ? Strings.Copied : Strings.NotCopied);
        AskHaveProfileButton.Click += (_, _) => ShowInstall();
        ChooseFileButton.Click += (_, _) => ChooseFile();
        PasteButton.Click += (_, _) => Paste();
        AddButton.Click += (_, _) => Install();
        CancelButton.Click += (_, _) => GoBack();
        CloseButton.Click += (_, _) => Close();
        TryAgainButton.Click += (_, _) => _support.ReadAgain();
        DragOver += (_, e) => ProfileDrop.Accept(e);
        Drop += (_, e) =>
        {
            var files = ProfileDrop.Files(e);
            Dispatcher.BeginInvoke(() => ShowInstall(files));
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private FrameworkElement[] Pages =>
    [
        ChoosePage, ReplugPage, LevelPage, ListenPage, FoundPage, SeveralPage, AskPage, InstallPage, ConfirmPage, ResultPage,
        TrialPage, ConfirmedPage,
    ];

    internal async void ShowDevices()
    {
        Show(ChoosePage, Strings.ChooseTitle, ShowDevices);
        var devices = await _support.ConnectedAsync();
        if (_page == ChoosePage)
        {
            ShowChoices(devices.Where(d => !d.HasReading(_support.Readings)));
        }
    }

    /// <param name="files">Dropped by the user, if that is how the window was opened.</param>
    internal void ShowInstall(string[]? files = null)
    {
        Show(InstallPage, Strings.InstallTitle, () => ShowInstall());
        ShowInstallError(null);
        if (files is { Length: > 1 })
        {
            ShowInstallError(Strings.OneFileAtATime);
        }
        else if (files is [var file])
        {
            Check(ProfileCatalog.ReadText(file));
        }
    }

    /// <summary>The batteries were read again.</summary>
    internal void ShowReadings()
    {
        if (_page == ResultPage)
        {
            ShowResult();
        }
        else if (_page == TrialPage)
        {
            ShowTrialLevel();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _running?.Cancel();
        base.OnClosing(e);
    }

    /// <param name="reopen">Shows this page again when the user comes back to it. Null for pages that are not worth going back to.</param>
    private void Show(FrameworkElement page, string title, Action? reopen)
    {
        _running?.Cancel();
        if (page != _page && _reopen is not null)
        {
            _back.Push(_reopen);
        }

        _page = page;
        _reopen = reopen;
        foreach (var other in Pages)
        {
            other.Visibility = other == page ? Visibility.Visible : Visibility.Collapsed;
        }

        PageTitle.Text = title;
        BackButton.Visibility = _back.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        // So that a screen reader starts at the new page instead of at a button that is gone.
        Dispatcher.BeginInvoke(() => PageTitle.Focus());
    }

    private void GoBack()
    {
        if (_back.TryPop(out var previous))
        {
            _reopen = null;
            previous();
        }
        else
        {
            Close();
        }
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && _page == InstallPage)
        {
            e.Handled = true;
            Paste();
        }
    }

    private void ShowChoices(IEnumerable<ConnectedDevice> devices)
    {
        var rows = devices.Select(d => new DeviceChoice(d, HasProfile(d))).ToArray();
        ChooseHint.Text = rows.Length > 0 ? Strings.ChooseHint : Strings.NothingToChoose;
        ChoiceList.ItemsSource = rows.Append(new DeviceChoice(null, false)).ToArray();
    }

    private bool HasProfile(ConnectedDevice device) => _support.Catalog.Profiles.Any(device.Matches);

    private void OnChoose(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is DeviceChoice { Device: { } device })
        {
            Start(device);
        }
        else
        {
            WaitForReplug();
        }
    }

    private async void WaitForReplug()
    {
        Show(ReplugPage, Strings.ReplugTitle, WaitForReplug);
        ReplugStep.Text = Strings.ReplugStep;
        using var stop = new CancellationTokenSource();
        _running = stop;
        try
        {
            var detector = new ReplugDetector(await _support.CollectionsAsync());
            while (true)
            {
                await Task.Delay(ReplugInterval, stop.Token);
                var collections = await _support.CollectionsAsync();
                stop.Token.ThrowIfCancellationRequested();
                switch (detector.Observe(collections))
                {
                    case ReplugStage.Unplugged:
                        ReplugStep.Text = Strings.ReplugUnplugged;
                        break;

                    case ReplugStage.Found when detector.Found.Where(d => !d.HasReading(_support.Readings)).ToArray() is { Length: > 0 } missing:
                        ShowArrived(missing);
                        return;

                    case ReplugStage.Found:
                        ReplugStep.Text = Strings.ReplugWorks(detector.Found[0].Name);
                        detector = new ReplugDetector(collections);
                        break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The user went to another page.
        }
        finally
        {
            if (_running == stop)
            {
                _running = null;
            }
        }
    }

    private void ShowArrived(ConnectedDevice[] devices)
    {
        // Going back leads to the full list, not to unplugging it again.
        _reopen = null;
        if (devices is [var device])
        {
            Start(device);
            return;
        }

        Show(ChoosePage, Strings.ChooseTitle, () => ShowArrived(devices));
        ShowChoices(devices);
    }

    /// <summary>The device that the next pages are about.</summary>
    private void Select(ConnectedDevice device)
    {
        if (device.Id != _device?.Id)
        {
            ModelBox.Text = "";
            LevelBox.Text = "";
            _captured = null;
            _profileToShare = null;
        }

        _device = device;
    }

    private void Start(ConnectedDevice device)
    {
        Select(device);
        // One that has a profile and gave no answer is off or asleep: another profile would not help.
        if (HasProfile(device) || !device.Collections.Any(DeviceListener.CanListenTo))
        {
            Ask(device);
        }
        else
        {
            AskLevel(device);
        }
    }

    private void AskLevel(ConnectedDevice device)
    {
        Select(device);
        Show(LevelPage, Strings.LevelTitle, () => AskLevel(device));
        LevelHint.Text = _support.DetectionFor(device).AmbiguousAt is { } level
            ? Strings.LevelHintAgain(device.Name, level)
            : Strings.LevelHint(device.Name);
        ShowLevelError(null);
    }

    private async void Detect()
    {
        if (_device is not { } device)
        {
            return;
        }

        if (!int.TryParse(LevelBox.Text.Trim().TrimEnd('%'), NumberStyles.None, CultureInfo.InvariantCulture, out var level)
            || level is < 1 or > 100)
        {
            ShowLevelError(Strings.LevelInvalid);
            return;
        }

        var detection = _support.DetectionFor(device);
        if (level == detection.AmbiguousAt)
        {
            ShowLevelError(Strings.LevelNotChanged(level));
            return;
        }

        _captured = null;
        Show(ListenPage, Strings.ListenTitle, reopen: null);
        ListenBar.Maximum = DeviceListener.DefaultDuration.TotalSeconds;
        ShowProgress(new ListenProgress(TimeSpan.Zero, 0));
        using var stop = new CancellationTokenSource();
        _running = stop;
        try
        {
            var reports = await _support.ListenAsync(device, new Progress<ListenProgress>(ShowProgress), stop.Token);
            var result = await Task.Run(() => detection.Observe(level, reports), stop.Token);
            stop.Token.ThrowIfCancellationRequested();
            _captured = new SharedReports(level, reports);
            switch (result)
            {
                case DetectionResult.One:
                    ShowFound(device, detection.Found!);
                    break;

                case DetectionResult.Several:
                    Show(SeveralPage, Strings.SeveralTitle, reopen: null);
                    SeveralText.Text = Strings.SeveralText(level);
                    break;

                default:
                    Ask(device);
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            // The user went to another page.
        }
        finally
        {
            if (_running == stop)
            {
                _running = null;
            }
        }
    }

    private void ShowProgress(ListenProgress progress)
    {
        var left = DeviceListener.DefaultDuration - progress.Elapsed;
        ListenBar.Value = progress.Elapsed.TotalSeconds;
        ListenStatus.Text = Strings.ListenProgress(left > TimeSpan.Zero ? left : TimeSpan.Zero, progress.Reports);
    }

    private void ShowFound(ConnectedDevice device, LevelCandidate found)
    {
        Show(FoundPage, Strings.FoundTitle, () => ShowFound(device, found));
        FoundLevel.Text = $"{found.Percent}%";
        FoundText.Text = Strings.FoundText(device.Name);
    }

    private void AddFound()
    {
        if (_device is { } device && _support.DetectionFor(device).Found is { } found)
        {
            Check(found.ToProfileJson(device), found.Percent);
        }
    }

    private void ShowLevelError(string? message)
    {
        LevelError.Text = message ?? "";
        LevelError.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>A profile that was detected, to compare it at another level.</summary>
    internal void ShowTrial(InstalledProfile file)
    {
        _trial = file;
        Show(TrialPage, Strings.TrialTitle, () => ShowTrial(file));
        TrialError.Visibility = Visibility.Collapsed;
        // Until the devices are listed there is nothing to agree with.
        TrialYesButton.IsEnabled = false;
        ShowTrialLevel();
    }

    private async void ShowTrialLevel()
    {
        if (_trial is not { TestLevel: { } level } trial)
        {
            return;
        }

        var connected = await _support.ConnectedAsync();
        if (_page != TrialPage || _trial != trial)
        {
            return;
        }

        ProfileCatalog.StatusOf(trial, connected, _support.Readings, default, out var reading);
        // The one on the screen is the one the user agrees with.
        _trialReading = reading;
        TrialLevel.Text = reading is null ? "" : $"{reading.Percent}%";
        TrialLevel.Visibility = reading is null ? Visibility.Collapsed : Visibility.Visible;
        TrialYesButton.IsEnabled = trial.CanBeConfirmedBy(reading);
        TrialText.Text = reading is null ? Strings.TrialNoReading
            : TrialYesButton.IsEnabled ? Strings.TrialReady(trial.Name, level)
            : Strings.TrialSameLevel(level);
    }

    private async void ConfirmTrial()
    {
        if (_trial is not { TestLevel: { } level } trial || _trialReading is not { } reading || !trial.CanBeConfirmedBy(reading))
        {
            return;
        }

        if (_support.TryConfirm(trial, reading) is not { } confirmed)
        {
            ShowTrialError();
            return;
        }

        _trial = null;
        _reopen = null;
        Show(ConfirmedPage, Strings.ConfirmedTitle, reopen: null);
        ConfirmedText.Text = Strings.ConfirmedText(confirmed.Name);
        ShareButton.Visibility = Visibility.Collapsed;
        var device = (await _support.ConnectedAsync()).FirstOrDefault(d => d.HasReading([reading]));
        if (device is not null)
        {
            Select(device);
            _profileToShare = (_support.Catalog.TextOf(confirmed), [level, reading.Percent]);
            ShareButton.Visibility = Visibility.Visible;
        }
    }

    private void DiscardTrial()
    {
        if (_trial is { } trial && !_support.TryRemove(trial))
        {
            ShowTrialError();
            return;
        }

        Close();
    }

    private void ShowTrialError()
    {
        TrialError.Text = Strings.TrialNotSaved;
        TrialError.Visibility = Visibility.Visible;
    }

    private void ShareProfile()
    {
        if (_device is { } device)
        {
            Show(AskPage, Strings.ShareTitle, reopen: null);
            AskHint.Text = Strings.ShareHint(device.Name);
            AskHaveProfileButton.Visibility = IncludeReportsPanel.Visibility = Visibility.Collapsed;
            ShowRequest();
        }
    }

    private void AskForDevice()
    {
        if (_device is { } device)
        {
            Ask(device);
        }
    }

    private void Ask(ConnectedDevice device)
    {
        Select(device);
        Show(AskPage, Strings.AskTitle, () => Ask(device));
        AskHint.Text = HasProfile(device) ? Strings.AskHintKnown(device.Name)
            : _captured is not null ? Strings.AskHintNotDetected(device.Name)
            : Strings.AskHint(device.Name);
        AskHaveProfileButton.Visibility = Visibility.Visible;
        IncludeReportsPanel.Visibility = _captured is { Reports.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        // Has to be chosen every time.
        IncludeReportsBox.IsChecked = false;
        ShowRequest();
    }

    private void ShowRequest()
    {
        if (_device is not null)
        {
            PreviewBox.Text = Request(_device).ToString();
            ShowAskStatus("");
        }
    }

    private SupportRequest Request(ConnectedDevice device)
    {
        var version = AppPaths.Version?.ToString() ?? "dev";
        var system = $"Windows {Environment.OSVersion.Version}";
        return _profileToShare is { } profile
            ? SupportRequest.ForProfile(device, ModelBox.Text, profile.Text, profile.Levels, version, system)
            : SupportRequest.For(device, ModelBox.Text, HasProfile(device), version, system,
                IncludeReportsBox.IsChecked == true ? _captured : null);
    }

    private void AskOnGitHub()
    {
        if (_device is null)
        {
            return;
        }

        if (Request(_device).Link is { } link)
        {
            ShowAskStatus(TryOpen(link) ? Strings.OpenedInBrowser : Strings.BrowserNotOpened);
        }
        else if (!TryCopy())
        {
            ShowAskStatus(Strings.NotCopied);
        }
        else
        {
            ShowAskStatus(TryOpen(SupportRequest.BlankLink) ? Strings.PasteInBrowser : Strings.BrowserNotOpened);
        }
    }

    private void ShowAskStatus(string message)
    {
        AskStatus.Text = message;
        AskStatus.Visibility = message.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ChooseFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = Strings.InstallTitle,
            Filter = $"{Strings.ProfileFiles} (*.json, *.txt)|*.json;*.txt|{Strings.AllFiles}|*.*",
        };
        if (dialog.ShowDialog(this) == true)
        {
            Check(ProfileCatalog.ReadText(dialog.FileName));
        }
    }

    private void Paste()
    {
        string text;
        try
        {
            // A copied file works like a dropped one.
            if (Clipboard.GetData(DataFormats.FileDrop) is string[] files)
            {
                ShowInstall(files);
                return;
            }

            text = Clipboard.GetText();
        }
        catch (COMException)
        {
            // Another program is holding the clipboard.
            text = "";
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            ShowInstallError(Strings.NothingToPaste);
        }
        else
        {
            Check(text);
        }
    }

    /// <param name="text">Null when the file could not be read.</param>
    /// <param name="testLevel">For a detected profile: the level at which it was found.</param>
    private void Check(string? text, int? testLevel = null)
    {
        var (installation, problem) = text is null
            ? (null, new ProfileProblem(ProfileProblemKind.Unreadable))
            : _support.Catalog.Check(text);
        if (installation is null)
        {
            ShowInstallError(Strings.Problem(problem!));
            return;
        }

        _installation = installation;
        _testLevel = testLevel;
        if (installation.NeedsConfirmation)
        {
            Confirm(installation);
        }
        else
        {
            Install();
        }
    }

    private void Confirm(ProfileInstallation installation)
    {
        Show(ConfirmPage, Strings.ConfirmTitle(installation.Name), reopen: null);
        var notes = new List<ConfirmNote> { new("\uE88E", Strings.ConfirmDevices(string.Join(", ", installation.Devices))) };
        if (installation.Commands.Count > 0)
        {
            notes.Add(new ConfirmNote("\uE7BA", Strings.ConfirmCommands(string.Join("; ", installation.Commands))));
        }

        if (installation.Replaces.Count > 0)
        {
            notes.Add(new ConfirmNote("\uE8AB", Strings.ConfirmReplaces(string.Join(", ", installation.Replaces.Select(f => f.Name)))));
        }

        if (installation.OverridesBuiltIn)
        {
            notes.Add(new ConfirmNote("\uE946", Strings.ConfirmBuiltIn));
        }

        ConfirmList.ItemsSource = notes;
    }

    private void Install()
    {
        if (_installation is null)
        {
            return;
        }

        _installedAt = DateTimeOffset.Now;
        _installed = _support.TryInstall(_installation, _testLevel);
        if (_installed is null)
        {
            if (_testLevel is not null)
            {
                ShowInstall();
            }
            else if (_page != InstallPage)
            {
                GoBack();
            }

            ShowInstallError(Strings.NotInstalled);
            return;
        }

        _back.Clear();
        _reopen = null;
        Show(ResultPage, Strings.InstalledTitle, reopen: null);
        ResultTrial.Text = _installed.TestLevel is { } level ? Strings.TrialNote(level) : "";
        ResultTrial.Visibility = _installed.TestLevel is null ? Visibility.Collapsed : Visibility.Visible;
        ShowResult();
    }

    private async void ShowResult()
    {
        if (_installed is not { } installed || _installation is not { } installation)
        {
            return;
        }

        var connected = await _support.ConnectedAsync();
        var status = ProfileCatalog.StatusOf(installed, connected, _support.Readings, _installedAt, out var reading);
        ResultLevel.Text = reading is null ? "" : $"{reading.Percent}%";
        ResultLevel.Visibility = reading is null ? Visibility.Collapsed : Visibility.Visible;
        ResultWaiting.Visibility = reading is null ? Visibility.Visible : Visibility.Collapsed;
        TryAgainButton.Visibility = reading is null ? Visibility.Visible : Visibility.Collapsed;
        ResultText.Text = reading is not null ? Strings.InstalledWorking(reading.Name)
            : status == ProfileStatus.NotConnected ? Strings.InstalledNotConnected(string.Join(", ", installation.Devices))
            : Strings.InstalledWaiting;
    }

    private void ShowInstallError(string? message)
    {
        InstallErrorText.Text = message ?? "";
        InstallError.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private bool TryCopy()
    {
        try
        {
            Clipboard.SetText(PreviewBox.Text);
            return true;
        }
        catch (COMException)
        {
            // Another program is holding the clipboard.
            return false;
        }
    }

    private static bool TryOpen(string link)
    {
        try
        {
            Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            return true;
        }
        catch (Win32Exception)
        {
            // No default browser, or the user closed the question about which one to use.
            return false;
        }
    }

    private void ApplyTexts()
    {
        Title = Strings.AddDevice;
        BackButton.ToolTip = Strings.Back;
        AutomationProperties.SetName(BackButton, Strings.Back);
        LevelLabel.Content = Strings.LevelLabel;
        DetectButton.Content = Strings.StartDetection;
        DontKnowLevelButton.Content = Strings.DontKnowLevel;
        ListenHint.Text = Strings.ListenHint;
        AutomationProperties.SetName(ListenBar, Strings.ListenTitle);
        StopListeningButton.Content = Strings.Cancel;
        FoundYesButton.Content = Strings.FoundYes;
        FoundNoButton.Content = Strings.FoundNo;
        SeveralCloseButton.Content = Strings.Close;
        SeveralAskButton.Content = Strings.AskTitle;
        TrialYesButton.Content = Strings.TrialYes;
        TrialNoButton.Content = Strings.TrialNo;
        TrialNoButton.ToolTip = Strings.RemoveProfileHint;
        ConfirmedCloseButton.Content = Strings.Close;
        ShareButton.Content = Strings.ShareProfile;
        IncludeReportsBox.Content = Strings.IncludeReports;
        IncludeReportsHint.Text = Strings.IncludeReportsHint;
        ModelLabel.Content = Strings.ModelLabel;
        PreviewLabel.Content = Strings.PreviewLabel;
        PreviewHint.Text = Strings.PreviewHint;
        GitHubButton.Content = Strings.AskOnGitHub;
        CopyButton.Content = Strings.CopyRequest;
        AskHaveProfileButton.Content = Strings.HaveProfile;
        AskAccount.Text = Strings.AskAccount;
        InstallHint.Text = Strings.InstallHint;
        DropText.Text = Strings.DropHere;
        ChooseFileButton.Content = Strings.ChooseFile;
        PasteButton.Content = Strings.Paste;
        AddButton.Content = Strings.Add;
        CancelButton.Content = Strings.Cancel;
        CloseButton.Content = Strings.Close;
        TryAgainButton.Content = Strings.TryAgain;
    }
}

internal sealed record ConfirmNote(string Glyph, string Text);

/// <param name="Device">Null for "I don't know which one".</param>
internal sealed record DeviceChoice(ConnectedDevice? Device, bool HasProfile)
{
    public string Name => Device?.Name ?? Strings.DontKnow;
    public string Glyph => Device is null ? "\uE897" : TrayIconRenderer.Glyph(Device.Kind);
    public string Label => $"{Name}, {Detail}";
    public string Detail => Device is null ? Strings.DontKnowHint
        : $"{(HasProfile ? Strings.KnownNoAnswer : Device.Kind == DeviceKind.Unknown ? Strings.UnknownKind : Strings.Kind(Device.Kind))} · {Device.UsbId}";
}
