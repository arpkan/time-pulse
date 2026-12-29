using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace TimePulse
{
    public enum TrayIconVisualState
    {
        Normal,
        Active,
        Alert
    }

    public sealed class TrayIconManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _iconNormal;
        private readonly Icon _iconActive;
        private readonly Icon _iconAlert;
        private readonly ContextMenuStrip _menu;
        private readonly Font _boldFont;
        private TrayIconVisualState _state = TrayIconVisualState.Normal;
        private bool _disposed;

        public event Action? ToggleShowRequested;
        public event Action<string>? QuickStartPresetRequested;
        public event Action? ToggleTimerPauseRequested;
        public event Action? ResetTimerRequested;
        public event Action? RefreshWeatherRequested;
        public event Action? ToggleTopmostRequested;
        public event Action? ToggleStartupRequested;
        public event Action? ResetPositionAndSizeRequested;
        public event Action? ExitRequested;

        public Func<string>? GetZonesSummary;
        public Func<IReadOnlyList<TimerPreset>>? GetPresets;
        public Func<TimerStateSnapshot>? GetTimerSnapshot;
        public Func<bool>? GetTopmostState;
        public Func<bool>? GetStartupState;

        public TrayIconManager()
        {
            _iconNormal = LoadEmbeddedIcon("TimePulse.assets.timepulse.ico");
            _iconActive = LoadEmbeddedIcon("TimePulse.assets.timepulse-active.ico");
            _iconAlert = LoadEmbeddedIcon("TimePulse.assets.timepulse-alert.ico");
            _menu = new ContextMenuStrip();
            _boldFont = new Font(_menu.Font, FontStyle.Bold);
            _menu.Opening += (_, _) => RebuildMenu();

            _notifyIcon = new NotifyIcon
            {
                Icon = _iconNormal,
                Text = "TimePulse",
                ContextMenuStrip = _menu,
                Visible = true
            };

            _notifyIcon.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                    ToggleShowRequested?.Invoke();
            };
        }

        public void UpdateStatus(TrayIconVisualState visualState, string tooltip)
        {
            if (_disposed) return;
            if (_state != visualState)
            {
                _state = visualState;
                _notifyIcon.Icon = visualState switch
                {
                    TrayIconVisualState.Active => _iconActive,
                    TrayIconVisualState.Alert => _iconAlert,
                    _ => _iconNormal
                };
            }

            string clean = string.IsNullOrWhiteSpace(tooltip) ? "TimePulse" : tooltip;
            _notifyIcon.Text = clean.Length <= 63 ? clean : clean.Substring(0, 62) + "…";
        }

        private void RebuildMenu()
        {
            var oldItems = new List<ToolStripItem>(_menu.Items.Count);
            foreach (ToolStripItem item in _menu.Items) oldItems.Add(item);
            _menu.Items.Clear();
            foreach (var old in oldItems) old.Dispose();

            var showItem = new ToolStripMenuItem("Show / Hide TimePulse (Ctrl+Alt+T)") { Font = _boldFont };
            showItem.Click += (_, _) => ToggleShowRequested?.Invoke();
            _menu.Items.Add(showItem);

            _menu.Items.Add(new ToolStripSeparator());

            string zoneText = GetZonesSummary?.Invoke() ?? "World Clocks";
            _menu.Items.Add(new ToolStripMenuItem(zoneText) { Enabled = false });

            _menu.Items.Add(new ToolStripSeparator());

            var presets = GetPresets?.Invoke();
            if (presets != null)
            {
                int limit = Math.Min(4, presets.Count);
                for (int i = 0; i < limit; i++)
                {
                    var p = presets[i];
                    var item = new ToolStripMenuItem($"Start {p.Name}");
                    string id = p.Id;
                    item.Click += (_, _) => QuickStartPresetRequested?.Invoke(id);
                    _menu.Items.Add(item);
                }
            }

            var snap = GetTimerSnapshot?.Invoke();
            if (snap != null && snap.Status != TimerStatus.Idle)
            {
                var pauseItem = new ToolStripMenuItem(snap.Status == TimerStatus.Running ? "Pause Active Timer" : "Resume Active Timer");
                pauseItem.Click += (_, _) => ToggleTimerPauseRequested?.Invoke();
                _menu.Items.Add(pauseItem);

                var resetTimerItem = new ToolStripMenuItem("Reset Active Timer");
                resetTimerItem.Click += (_, _) => ResetTimerRequested?.Invoke();
                _menu.Items.Add(resetTimerItem);
            }

            _menu.Items.Add(new ToolStripSeparator());

            var weatherItem = new ToolStripMenuItem("Refresh Weather Now");
            weatherItem.Click += (_, _) => RefreshWeatherRequested?.Invoke();
            _menu.Items.Add(weatherItem);

            var topItem = new ToolStripMenuItem("Always on Top") { Checked = GetTopmostState?.Invoke() == true };
            topItem.Click += (_, _) => ToggleTopmostRequested?.Invoke();
            _menu.Items.Add(topItem);

            var startItem = new ToolStripMenuItem("Start with Windows") { Checked = GetStartupState?.Invoke() == true };
            startItem.Click += (_, _) => ToggleStartupRequested?.Invoke();
            _menu.Items.Add(startItem);

            var resetPosItem = new ToolStripMenuItem("Reset Position & Size");
            resetPosItem.Click += (_, _) => ResetPositionAndSizeRequested?.Invoke();
            _menu.Items.Add(resetPosItem);

            _menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (_, _) => ExitRequested?.Invoke();
            _menu.Items.Add(exitItem);
        }

        private static Icon LoadEmbeddedIcon(string resourceName)
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
                if (stream != null)
                    return new Icon(stream, SystemInformation.SmallIconSize);
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _menu.Dispose();
            _boldFont.Dispose();
            _iconNormal.Dispose();
            _iconActive.Dispose();
            _iconAlert.Dispose();
        }
    }
}
