using System.Drawing;
using System.Windows.Forms;
using BatteryBar.Core;
using BatteryBar.Core.Updates;

namespace BatteryBar.UI;

/// <summary>One tray icon per peripheral, each showing its own percentage; a placeholder icon when there are none.</summary>
internal sealed class TrayController : IDisposable
{
    private const int MaxTooltipLength = 127;

    private readonly Dictionary<string, (NotifyIcon Tray, Icon Icon)> _deviceIcons = new();
    private readonly NotifyIcon _placeholder;
    private readonly Icon _placeholderIcon;
    private readonly ContextMenuStrip _menu = new();
    private readonly ToolStripMenuItem _summary = new() { Enabled = false };
    private readonly ToolStripMenuItem _update = new() { Visible = false };

    public event EventHandler? RefreshRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? UpdateRequested;
    public event EventHandler? ExitRequested;

    public TrayController()
    {
        _menu.Items.Add(_summary);
        _menu.Items.Add(new ToolStripSeparator());
        _update.Click += (_, _) => UpdateRequested?.Invoke(this, EventArgs.Empty);
        _menu.Items.Add(_update);
        _menu.Items.Add(Strings.RefreshNow, null, (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(Strings.Settings, null, (_, _) => SettingsRequested?.Invoke(this, EventArgs.Empty));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(Strings.Exit, null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty));
        ApplyMenuTheme();

        _placeholderIcon = TrayIconRenderer.Render(null, BatteryLevel.High, false, DeviceKind.Unknown, TrayIconRenderer.TaskbarIsLight());
        _placeholder = CreateTray(_placeholderIcon, $"BatteryBar\n{Strings.NoDevices}");
        _placeholder.Visible = true;
    }

    public void Update(IReadOnlyList<BatteryReading> readings, AppSettings settings)
    {
        var light = TrayIconRenderer.TaskbarIsLight();
        var visible = readings.Where(r => settings.For(r.DeviceId).ShowInTray).ToArray();

        foreach (var reading in visible)
        {
            var level = BatteryLevels.Classify(reading.Percent, settings.ThresholdFor(reading.DeviceId));
            var icon = TrayIconRenderer.Render(reading.Percent, level, reading.IsCharging == true, settings.KindFor(reading), light,
                settings.PercentageSize, settings.EffectiveOutline);
            var tooltip = Truncate($"{reading.Name}: {reading.Percent}%{(reading.IsCharging == true ? $" ({Strings.Charging})" : "")}\n" +
                                   $"{Strings.Updated} {reading.ReadAt:HH:mm}");

            if (_deviceIcons.TryGetValue(reading.DeviceId, out var existing))
            {
                existing.Tray.Icon = icon;
                existing.Tray.Text = tooltip;
                TrayIconRenderer.Release(existing.Icon);
                _deviceIcons[reading.DeviceId] = (existing.Tray, icon);
            }
            else
            {
                var tray = CreateTray(icon, tooltip);
                tray.Visible = true;
                _deviceIcons[reading.DeviceId] = (tray, icon);
            }
        }

        foreach (var gone in _deviceIcons.Keys.Except(visible.Select(r => r.DeviceId)).ToArray())
        {
            RemoveDeviceIcon(gone);
        }

        _placeholder.Visible = _deviceIcons.Count == 0;
        _summary.Text = readings.Count == 0
            ? Strings.NoDevices
            : string.Join("   ", readings.Select(r => $"{r.Name} {r.Percent}%"));
    }

    public void ShowUpdate(UpdateView update)
    {
        _update.Text = update.Available is { } version ? Strings.UpdateAvailable(version.ToString()) : "";
        _update.Visible = update.Available is not null;
    }

    public void ShowAlert(LowBatteryAlert alert)
    {
        // A device hidden from the taskbar still alerts, through the placeholder; the next Update hides it again.
        var tray = _deviceIcons.TryGetValue(alert.Reading.DeviceId, out var entry) ? entry.Tray : _placeholder;
        tray.Visible = true;
        tray.ShowBalloonTip(10_000, Strings.LowBatteryTitle,
            Strings.LowBatteryText(alert.Reading.Name, alert.Reading.Percent), ToolTipIcon.Warning);
    }

    public void ShowUpdated(ReleaseVersion version)
    {
        var tray = _deviceIcons.Count > 0 ? _deviceIcons.Values.First().Tray : _placeholder;
        tray.ShowBalloonTip(10_000, Strings.UpdatedTitle, Strings.UpdatedText(version.ToString()), ToolTipIcon.Info);
    }

    public void ApplyMenuTheme()
    {
        _menu.Renderer = TrayIconRenderer.TaskbarIsLight()
            ? new ToolStripProfessionalRenderer()
            : new ToolStripProfessionalRenderer(new DarkMenuColors());
        _menu.ForeColor = TrayIconRenderer.TaskbarIsLight() ? Color.Black : Color.WhiteSmoke;
    }

    public void Dispose()
    {
        foreach (var id in _deviceIcons.Keys.ToArray())
        {
            RemoveDeviceIcon(id);
        }

        _placeholder.Visible = false;
        _placeholder.Dispose();
        TrayIconRenderer.Release(_placeholderIcon);
        _menu.Dispose();
    }

    private NotifyIcon CreateTray(Icon icon, string text)
    {
        var tray = new NotifyIcon { Icon = icon, Text = Truncate(text), ContextMenuStrip = _menu };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                SettingsRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        return tray;
    }

    private void RemoveDeviceIcon(string id)
    {
        var (tray, icon) = _deviceIcons[id];
        tray.Visible = false;
        tray.Dispose();
        TrayIconRenderer.Release(icon);
        _deviceIcons.Remove(id);
    }

    private static string Truncate(string text) => text.Length <= MaxTooltipLength ? text : text[..(MaxTooltipLength - 1)] + "…";

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        private static readonly Color Background = Color.FromArgb(0x2B, 0x2B, 0x2B);
        private static readonly Color Hover = Color.FromArgb(0x3D, 0x3D, 0x3D);

        public override Color ToolStripDropDownBackground => Background;
        public override Color ImageMarginGradientBegin => Background;
        public override Color ImageMarginGradientMiddle => Background;
        public override Color ImageMarginGradientEnd => Background;
        public override Color MenuBorder => Color.FromArgb(0x45, 0x45, 0x45);
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Color.FromArgb(0x45, 0x45, 0x45);
        public override Color SeparatorLight => Background;
    }
}
