using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Infrastructure;
using Microsoft.Win32;

namespace BatteryBar.UI;

/// <summary>Guides the user from "my device is missing" to a support request, and from a received profile to a reading.</summary>
public partial class AddDeviceWindow : Window
{
    private static readonly TimeSpan ReplugInterval = TimeSpan.FromMilliseconds(600);

    private readonly DeviceSupport _support;
    private readonly Stack<Action> _back = new();
    private FrameworkElement? _page;
    private Action? _reopen;
    private CancellationTokenSource? _replug;
    private ConnectedDevice? _device;
    private ProfileInstallation? _installation;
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

    private FrameworkElement[] Pages => [ChoosePage, ReplugPage, AskPage, InstallPage, ConfirmPage, ResultPage];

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
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _replug?.Cancel();
        base.OnClosing(e);
    }

    /// <param name="reopen">Shows this page again when the user comes back to it. Null for pages that are not worth going back to.</param>
    private void Show(FrameworkElement page, string title, Action? reopen)
    {
        _replug?.Cancel();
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
            Ask(device);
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
        _replug = stop;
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
                        ShowFound(missing);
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
            if (_replug == stop)
            {
                _replug = null;
            }
        }
    }

    private void ShowFound(ConnectedDevice[] devices)
    {
        // Going back leads to the full list, not to unplugging it again.
        _reopen = null;
        if (devices is [var device])
        {
            Ask(device);
            return;
        }

        Show(ChoosePage, Strings.ChooseTitle, () => ShowFound(devices));
        ShowChoices(devices);
    }

    private void Ask(ConnectedDevice device)
    {
        if (device != _device)
        {
            _device = device;
            ModelBox.Text = "";
        }

        Show(AskPage, Strings.AskTitle, () => Ask(device));
        AskHint.Text = HasProfile(device) ? Strings.AskHintKnown(device.Name) : Strings.AskHint(device.Name);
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

    private SupportRequest Request(ConnectedDevice device) => SupportRequest.For(
        device, ModelBox.Text, HasProfile(device), AppPaths.Version?.ToString() ?? "dev",
        $"Windows {Environment.OSVersion.Version}");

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
    private void Check(string? text)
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
        _installed = _support.TryInstall(_installation);
        if (_installed is null)
        {
            if (_page != InstallPage)
            {
                GoBack();
            }

            ShowInstallError(Strings.NotInstalled);
            return;
        }

        _back.Clear();
        _reopen = null;
        Show(ResultPage, Strings.InstalledTitle, reopen: null);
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
