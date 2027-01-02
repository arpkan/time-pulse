using System;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PopDeck.Contracts;

namespace TimePulse
{
    public sealed class TimePulsePopModule : IPopWidgetModule
    {
        private MainWindow? _hostWindow;
        private bool _disposed;

        public int ContractApiVersion => PopContractVersion.Current;
        public string Id => "timepulse";
        public string DisplayName => "TimePulse";
        public string Version => "1.4.2";
        public string DefaultHotkey => "Ctrl+Alt+T";
        public string AccentColorHex => "#FB923C";
        public bool SupportsSideDrawer => false;

        public event Action<WidgetBadgeState>? BadgeChanged;

        public ImageSource? GetIcon()
        {
            try
            {
                using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimePulse.assets.timepulse.png");
                if (stream == null) return null;
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = stream;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        public void Initialize(IPopHostContext host)
        {
            SettingsManager.OverrideDataDir = host.ActiveDataDir;
            _hostWindow = new MainWindow(isSelfTest: false, isEmbeddedHost: true);
            _hostWindow.EmbeddedBadgeChanged += (severity, pill, tooltip, hasAlert) =>
            {
                var mapped = severity switch
                {
                    1 => WidgetBadgeSeverity.Active,
                    2 => WidgetBadgeSeverity.Warning,
                    3 => WidgetBadgeSeverity.Error,
                    _ => WidgetBadgeSeverity.None
                };
                BadgeChanged?.Invoke(new WidgetBadgeState
                {
                    Severity = mapped,
                    PillText = pill,
                    Tooltip = tooltip,
                    HasAlert = hasAlert
                });
            };
            _hostWindow.EmbeddedCloseSettingsRequested += () => host.RequestSettingsToggle();
            _hostWindow.EmbeddedToastRequested += (msg, lbl, cb, ms) => host.ShowToast(msg, lbl, cb, ms);
            _hostWindow.ApplyEmbeddedTheme(host.IsLightTheme);
        }

        public FrameworkElement CreateMainView()
        {
            if (_hostWindow == null) throw new InvalidOperationException("Module not initialized.");
            return _hostWindow.DetachEmbeddedMainView();
        }

        public FrameworkElement? CreateSideDrawer() => null;

        public FrameworkElement? CreateSettingsView() => _hostWindow?.DetachEmbeddedSettingsView();

        public void ApplyTheme(bool isLight) => _hostWindow?.ApplyEmbeddedTheme(isLight);

        public void SetCompactMode(bool isCompact) => _hostWindow?.SetEmbeddedCompactMode(isCompact);

        public void OnHeaderPillClicked() => _hostWindow?.InvokeEmbeddedHeaderPillClick();

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _hostWindow?.DisposeEmbeddedHost();
            _hostWindow = null;
        }
    }
}
