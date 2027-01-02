using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

namespace TimePulse
{
    public sealed class MainWindow : Window
    {
        private const double ShadowMarginDip = 10.0;
        private const double MinCardWidthDip = 340.0;
        private const double MaxCardWidthDip = 760.0;
        private const double MinCardHeightDip = 230.0;

        private readonly WidgetSettings _settings;
        private readonly WeatherService _weather;
        private readonly TimerEngine _timer;
        private readonly HotkeyManager _hotkeys;
        private readonly TrayIconManager? _tray;
        private readonly bool _isSelfTest;
        private readonly bool _isEmbeddedHost;
        private Grid? _embeddedMainHost;
        private Grid? _embeddedSettingsHost;

        public event Action<int, string?, string?, bool>? EmbeddedBadgeChanged;
        public event Action? EmbeddedCloseSettingsRequested;
        public event Action<string, string?, Action?, int>? EmbeddedToastRequested;

        private readonly DispatcherTimer _tickTimer;
        private readonly DispatcherTimer _weatherPollTimer;
        private readonly DispatcherTimer _savePosTimer;
        private readonly DispatcherTimer _toastTimer;
        private readonly DispatcherTimer _geoDebounceTimer;

        private readonly ScaleTransform _uiScale = new ScaleTransform(1.0, 1.0);
        private string _activeMonitorKey = @"\\.\DISPLAY1";
        private int _currentScalePercent = 100;

        private IntPtr _hwnd;
        private HwndSource? _wndSource;
        private bool _isRestoringPosition;
        private bool _isMovingWindow;
        private bool _isResizing;
        private bool _isLightTheme;
        private bool _settingsOpen;
        private double _lockedMainHeightDip = 266.0;
        private bool _allowClose;
        private bool _nativeInitialized;
        private bool _backgroundServicesStarted;
        private bool _pulsePhase;
        private int _tickCounter;
        private string _lastZoneMetaSignature = string.Empty;
        private string _lastRenderSignature = string.Empty;
        private TrayIconVisualState? _lastTrayState;
        private string _lastTrayTooltip = string.Empty;

        private CancellationTokenSource _weatherCts = new CancellationTokenSource();
        private CancellationTokenSource? _geoCts;

        // Undo payload
        private (TimerPreset Preset, int Index)? _undoDeletedPreset;

        // Resize session
        [Flags]
        private enum ResizeEdge
        {
            None = 0,
            Left = 1,
            Right = 2,
            Top = 4,
            Bottom = 8
        }

        private sealed class ResizeDragSession
        {
            public ResizeEdge Edges { get; init; }
            public POINT StartCursorPx { get; init; }
            public RECT StartRectPx { get; init; }
            public RECT WorkAreaPx { get; init; }
            public double StartWidthDip { get; init; }
            public double StartHeightDip { get; init; }
            public double DpiScaleX { get; init; }
            public double DpiScaleY { get; init; }
            public double UiScale { get; init; }
        }

        private ResizeDragSession? _activeResize;
        private Path? _resizeGripVisual;

        // Root & card chrome
        private Grid _rootContainer = null!;
        private Border _mainCard = null!;
        private DropShadowEffect _cardShadow = null!;

        // Header elements
        private Grid _titleDragArea = null!;
        private Ellipse _statusDot = null!;
        private Button _headerPillBtn = null!;
        private Ellipse _headerPillDot = null!;
        private TextBlock _headerPillText = null!;
        private Button _pinBtn = null!;
        private Path _pinBtnIcon = null!;
        private Button _settingsBtn = null!;
        private Path _settingsBtnIcon = null!;

        // Main view & Settings subview (shared outer ScrollViewer matching AudioRoute, CamTune & CalQuick)
        private ScrollViewer _mainScroll = null!;
        private Grid _mainContentGrid = null!;
        private Border _zonesHostBorder = null!;
        private Grid _zonesHostGrid = null!;
        private readonly List<TextBlock> _liveClockTexts = new List<TextBlock>();

        // 96x96 Visual Timer Dial elements
        private Button _timerDialBtn = null!;
        private Ellipse _timerDialBg = null!;
        private Path _timerRingArc = null!;
        private TextBlock _timerDigitsText = null!;
        private TextBlock _timerSubText = null!;
        private WrapPanel _presetsWrap = null!;
        private Grid _mainViewRootGrid = null!;
        private Border _timerCard = null!;
        private Grid _timerGrid = null!;
        private ColumnDefinition _timerGridSpacerCol = null!;
        private Grid _timerRightStack = null!;
        private StackPanel _compactTimerBtns = null!;
        private bool _embeddedCompactMode;
        private Button? _weatherCreditBtn;

        // Locked-Height Settings subview (outer card sits inside _mainScroll so scrollbar renders outside the Settings card)
        private Border _settingsView = null!;
        private StackPanel _settingsBodyPanel = null!;

        // Layer 20 Floating Popover Scrim
        private Border _overlayScrim = null!;
        private Grid _overlayHost = null!;
        private string? _activeModalKind; // null | "zone" | "preset" | "color"
        private int _editingZoneIndex;
        private TimeZoneSlot? _zoneDraft;
        private string _zoneSearchQuery = string.Empty;
        private List<CityCatalogEntry> _onlineGeoResults = new List<CityCatalogEntry>();
        private StackPanel? _zoneResultsPanel;
        private TextBox? _zoneAliasBox;

        private TimerPreset? _presetDraft;
        private bool _presetIsNew;
        private bool _presetPomodoroEnabled;

        // Layer 30 Floating Toast Overlay
        private Border _toastBorder = null!;
        private TextBlock _toastMsgText = null!;
        private StackPanel _toastActionsPanel = null!;

        private static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        private static readonly Style KeyboardFocusStyle = CreateKeyboardFocusStyle();

        // Crisp 24x24 vector icon paths (AudioRoute / CamTune / CalQuick parity)
        private const string GeoPin = "M12,17 L12,22 M9,10.8 C9,11.6 8.5,12.2 7.9,12.5 L6.1,13.4 C5.4,13.8 5,14.5 5,15.2 L5,16 L19,16 L19,15.2 C19,14.5 18.6,13.8 17.9,13.4 L16.1,12.5 C15.5,12.2 15,11.6 15,10.8 L15,6 L16,5 L16,4 L8,4 L8,5 L9,6 Z";
        private const string GeoGear = "M12,8.8 A3.2,3.2 0 1,0 12,15.2 A3.2,3.2 0 1,0 12,8.8 Z M19.4,15 a1.65,1.65 0 0,0 .33,1.82 l.06,.06 a2,2 0 1,1 -2.83,2.83 l-.06,-.06 a1.65,1.65 0 0,0 -1.82,-.33 a1.65,1.65 0 0,0 -1,1.51 V21 a2,2 0 1,1 -4,0 v-.09 A1.65,1.65 0 0,0 9,19.4 a1.65,1.65 0 0,0 -1.82,.33 l-.06,.06 a2,2 0 1,1 -2.83,-2.83 l.06,-.06 a1.65,1.65 0 0,0 .33,-1.82 a1.65,1.65 0 0,0 -1.51,-1 H3 a2,2 0 1,1 0,-4 h.09 A1.65,1.65 0 0,0 4.6,9 a1.65,1.65 0 0,0 -.33,-1.82 l-.06,-.06 a2,2 0 1,1 2.83,-2.83 l.06,.06 a1.65,1.65 0 0,0 1.82,.33 h.01 a1.65,1.65 0 0,0 1,-1.51 V3 a2,2 0 1,1 4,0 v.09 a1.65,1.65 0 0,0 1,1.51 h.01 a1.65,1.65 0 0,0 1.82,-.33 l.06,-.06 a2,2 0 1,1 2.83,2.83 l-.06,.06 a1.65,1.65 0 0,0 -.33,1.82 v.01 a1.65,1.65 0 0,0 1.51,1 H21 a2,2 0 1,1 0,4 h-.09 a1.65,1.65 0 0,0 -1.51,1 Z";
        private const string GeoMin = "M6,12 L18,12";
        private const string GeoReset = "M3,12 A9,9 0 1,0 6,5.3 L3,8 M3,3 V8 H8";
        private const string GeoSun = "M12,8 A4,4 0 1,0 12,16 A4,4 0 1,0 12,8 Z M12,2 V4 M12,20 V22 M4.9,4.9 L6.3,6.3 M17.7,17.7 L19.1,19.1 M2,12 H4 M20,12 H22 M6.3,17.7 L4.9,19.1 M19.1,4.9 L17.7,6.3";
        private const string GeoMoon = "M21,12.8 A9,9 0 1,1 11.2,3 A7,7 0 0,0 21,12.8 Z";
        private const string GeoCloud = "M6.5,19 H17.5 A4,4 0 0,0 18,11 A5.5,5.5 0 0,0 7.4,9.6 A3.7,3.7 0 0,0 6.5,19 Z";
        private const string GeoPartly = "M12,2 V4 M4.9,4.9 L6.3,6.3 M20,12 H22 M19.1,4.9 L17.7,6.3 M7,19 H17 A4,4 0 0,0 17.5,11 A5,5 0 0,0 7.9,9.7 A3.5,3.5 0 0,0 7,19 Z";
        private const string GeoRain = "M6,15 H17 A4,4 0 0,0 17.5,7 A5.2,5.2 0 0,0 7.4,5.7 A3.5,3.5 0 0,0 6,15 Z M8,19 L7,21 M12,19 L11,21 M16,19 L15,21";
        private const string GeoSnow = "M6,15 H17 A4,4 0 0,0 17.5,7 A5.2,5.2 0 0,0 7.4,5.7 A3.5,3.5 0 0,0 6,15 Z M8,19 V21 M12,19 V21 M16,19 V21";
        private const string GeoFog = "M4,10 H20 M6,14 H18 M4,18 H18";
        private const string GeoStorm = "M6,15 H17 A4,4 0 0,0 17.5,7 A5.2,5.2 0 0,0 7.4,5.7 A3.5,3.5 0 0,0 6,15 Z M13,15 L11,19 H14 L12.5,22.5";

        #region Win32 Multi-Monitor Interop

        private const uint MonitorDefaultToNearest = 2;
        private const uint SwpNoSize = 0x0001;
        private const uint SwpNoZOrder = 0x0004;
        private const uint SwpNoActivate = 0x0010;
        private const int WmEnterSizeMove = 0x0231;
        private const int WmExitSizeMove = 0x0232;
        private const int WmSysCommand = 0x0112;
        private const int ScMaximize = 0xF030;
        private const int WmNcLButtonDblClk = 0x00A3;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MONITORINFOEX
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szDevice;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        #endregion

        internal static bool ComputeShouldStartMinimized(bool startMinimized, bool lastWindowVisible) =>
            startMinimized || !lastWindowVisible;

        public bool ShouldStartMinimized =>
            ComputeShouldStartMinimized(_settings.StartMinimized, _settings.LastWindowVisible);

        public MainWindow() : this(isSelfTest: false, isEmbeddedHost: false) { }

        internal MainWindow(bool isSelfTest, bool isEmbeddedHost = false)
        {
            _isSelfTest = isSelfTest;
            _isEmbeddedHost = isEmbeddedHost;
            if (isSelfTest)
            {
                _settings = new WidgetSettings();
                SettingsManager.Normalize(_settings);
            }
            else
            {
                _settings = SettingsManager.Load();
            }

            _weather = new WeatherService();
            var initPreset = GetActivePreset();
            _timer = new TimerEngine(initPreset);
            _timer.PhaseCompleted += OnTimerPhaseCompleted;

            _hotkeys = new HotkeyManager();
            _tray = (isSelfTest || isEmbeddedHost) ? null : new TrayIconManager();

            _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _tickTimer.Tick += OnTick;

            _weatherPollTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
            _weatherPollTimer.Tick += (_, _) => { if (_settings.ShowWeather) _ = RefreshWeatherAsync(manual: false); };

            _savePosTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _savePosTimer.Tick += (_, _) => { _savePosTimer.Stop(); SavePhysicalPosition(); };

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2300) };
            _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); HideToast(); };

            _geoDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _geoDebounceTimer.Tick += (_, _) => { _geoDebounceTimer.Stop(); _ = RunOnlineGeoSearchAsync(); };

            ConfigureWindow();
            ApplyTheme();
            ApplyScrollBarResources();
            BuildVisualTree();
            WireEvents();
            RefreshMainView();
        }

        private void ConfigureWindow()
        {
            Title = "TimePulse";
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = _settings.AlwaysOnTop;
            FontFamily = UiFont;

            if (_settings.HasPosition && !double.IsNaN(_settings.Left) && !double.IsNaN(_settings.Top))
            {
                Left = _settings.Left;
                Top = _settings.Top;
            }

            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimePulse.assets.timepulse.png");
                if (s != null) Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch { }
        }

        public void StartHiddenInTray()
        {
            EnsureNativeWindowInitialized();
            EnsureBackgroundServicesStarted();
            Visibility = Visibility.Hidden;
            if (!_isSelfTest && _settings.LastWindowVisible)
            {
                _settings.LastWindowVisible = false;
                SettingsManager.Save(_settings);
            }
        }

        public void BringToFront()
        {
            bool wasHidden = Visibility != Visibility.Visible;
            if (wasHidden) Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Topmost = _settings.AlwaysOnTop;
            if (wasHidden) RestorePositionAndMonitorScale();
            Activate();
            ClampToActiveMonitorWorkArea();
            if (!_isSelfTest && !_settings.LastWindowVisible)
            {
                _settings.LastWindowVisible = true;
                SettingsManager.Save(_settings);
            }
        }

        public void ToggleVisibility()
        {
            if (Visibility == Visibility.Visible) HideToTray();
            else BringToFront();
        }

        private void HideToTray()
        {
            SavePhysicalPosition();
            if (!_isSelfTest)
            {
                _settings.LastWindowVisible = false;
                SettingsManager.Save(_settings);
            }
            Hide();
        }

        public void PrepareShutdown()
        {
            _allowClose = true;
            if (!_isSelfTest && !_isEmbeddedHost)
            {
                _settings.LastWindowVisible = Visibility == Visibility.Visible;
                SavePhysicalPosition();
                SettingsManager.Save(_settings);
            }
            CleanupResources();
        }

        internal FrameworkElement DetachEmbeddedMainView()
        {
            if (_embeddedMainHost != null) return _embeddedMainHost;

            if (_mainContentGrid.Parent is Panel p1) p1.Children.Remove(_mainContentGrid);
            if (_overlayScrim.Parent is Panel p2) p2.Children.Remove(_overlayScrim);
            if (_toastBorder.Parent is Panel p3) p3.Children.Remove(_toastBorder);

            _embeddedMainHost = new Grid();
            TextElement.SetFontFamily(_embeddedMainHost, UiFont);
            _embeddedMainHost.Children.Add(_mainContentGrid);
            _embeddedMainHost.Children.Add(_overlayScrim);
            _embeddedMainHost.Children.Add(_toastBorder);
            ThemePalette.ApplyToResources(_embeddedMainHost.Resources, _isLightTheme);

            EnsureBackgroundServicesStarted();
            RefreshMainView();
            return _embeddedMainHost;
        }

        internal FrameworkElement DetachEmbeddedSettingsView()
        {
            if (_embeddedSettingsHost != null) return _embeddedSettingsHost;

            if (_settingsView.Parent is Panel p) p.Children.Remove(_settingsView);
            _settingsView.Visibility = Visibility.Visible;
            RebuildSettingsBody();

            _embeddedSettingsHost = new Grid();
            TextElement.SetFontFamily(_embeddedSettingsHost, UiFont);
            _embeddedSettingsHost.Children.Add(_settingsView);
            ThemePalette.ApplyToResources(_embeddedSettingsHost.Resources, _isLightTheme);
            return _embeddedSettingsHost;
        }

        internal void ApplyEmbeddedTheme(bool isLight)
        {
            _isLightTheme = isLight;
            ThemePalette.ApplyToResources(Resources, isLight);
            if (_embeddedMainHost != null) ThemePalette.ApplyToResources(_embeddedMainHost.Resources, isLight);
            if (_embeddedSettingsHost != null) ThemePalette.ApplyToResources(_embeddedSettingsHost.Resources, isLight);
            _lastRenderSignature = string.Empty;
            RefreshMainView();
            if (_embeddedSettingsHost != null) RebuildSettingsBody();
        }

        internal void SetEmbeddedCompactMode(bool isCompact)
        {
            if (!_isEmbeddedHost) return;
            bool changed = _embeddedCompactMode != isCompact;
            _embeddedCompactMode = isCompact;
            ApplyMainViewCompactLayout();
            if (changed)
                RebuildZoneCards();
        }

        private void ApplyMainViewCompactLayout()
        {
            if (_mainViewRootGrid == null || _zonesHostBorder == null || _timerCard == null) return;

            _mainViewRootGrid.ColumnDefinitions.Clear();
            _mainViewRootGrid.RowDefinitions.Clear();

            if (_embeddedCompactMode)
            {
                // Single-row compact layout preserving exact city tile aspect ratio:
                // [Local City Tile (fixed ~116 DIP, vertically centered)] [8] [Timer Card (*, circle + -1m/+1m/Reset centered)]
                _mainViewRootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                _mainViewRootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                _mainViewRootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _mainViewRootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Grid.SetRow(_zonesHostBorder, 0);
                Grid.SetColumn(_zonesHostBorder, 0);
                _zonesHostBorder.Width = 116;
                _zonesHostBorder.VerticalAlignment = VerticalAlignment.Center;

                Grid.SetRow(_timerCard, 0);
                Grid.SetColumn(_timerCard, 2);
                _timerCard.Padding = new Thickness(8, 6, 8, 6);
                if (_timerGrid != null) _timerGrid.HorizontalAlignment = HorizontalAlignment.Center;

                if (_timerGridSpacerCol != null) _timerGridSpacerCol.Width = new GridLength(8);
                if (_timerRightStack != null) _timerRightStack.Visibility = Visibility.Collapsed;
                if (_compactTimerBtns != null) _compactTimerBtns.Visibility = Visibility.Visible;
            }
            else
            {
                _mainViewRootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                _mainViewRootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _mainViewRootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
                _mainViewRootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                Grid.SetRow(_zonesHostBorder, 0);
                Grid.SetColumn(_zonesHostBorder, 0);
                _zonesHostBorder.Width = double.NaN;
                _zonesHostBorder.VerticalAlignment = VerticalAlignment.Top;

                Grid.SetRow(_timerCard, 2);
                Grid.SetColumn(_timerCard, 0);
                _timerCard.Padding = new Thickness(10);
                if (_timerGrid != null) _timerGrid.HorizontalAlignment = HorizontalAlignment.Stretch;

                if (_timerGridSpacerCol != null) _timerGridSpacerCol.Width = new GridLength(12);
                if (_timerRightStack != null) _timerRightStack.Visibility = Visibility.Visible;
                if (_compactTimerBtns != null) _compactTimerBtns.Visibility = Visibility.Collapsed;
            }
            UpdateWeatherCredit();
        }

        // Open-Meteo's licence (CC BY 4.0) asks for a link next to any place its data is shown.
        // Full view: in the gap between the clocks and the timer. Compact view: under the city tile.
        private void UpdateWeatherCredit()
        {
            if (_weatherCreditBtn?.Parent is Panel oldParent) oldParent.Children.Remove(_weatherCreditBtn);
            _weatherCreditBtn = null;

            bool show = _settings.ShowWeather;
            if (!_embeddedCompactMode)
                _mainViewRootGrid.RowDefinitions[1].Height = new GridLength(show ? 15 : 8);
            if (!show) return;

            var label = new TextBlock
            {
                Text = _embeddedCompactMode ? "Open-Meteo.com" : "Weather data by Open-Meteo.com",
                FontSize = 9,
                TextDecorations = TextDecorations.Underline
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");

            _weatherCreditBtn = CreateFlatButton(new CornerRadius(4), new Thickness(4, 0, 4, 0));
            _weatherCreditBtn.Background = Brushes.Transparent;
            _weatherCreditBtn.BorderBrush = Brushes.Transparent;
            _weatherCreditBtn.BorderThickness = new Thickness(0);
            _weatherCreditBtn.Content = label;
            _weatherCreditBtn.ToolTip = "Open open-meteo.com";
            _weatherCreditBtn.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Automation.AutomationProperties.SetName(_weatherCreditBtn, "Weather data by Open-Meteo.com");
            _weatherCreditBtn.Click += (_, _) => SettingsManager.OpenWithWindows("https://open-meteo.com/");

            Grid.SetRow(_weatherCreditBtn, 1);
            if (_embeddedCompactMode)
            {
                _weatherCreditBtn.HorizontalAlignment = HorizontalAlignment.Center;
                _weatherCreditBtn.Margin = new Thickness(0, 3, 0, -3);
                _zonesHostGrid.Children.Add(_weatherCreditBtn);
            }
            else
            {
                _weatherCreditBtn.HorizontalAlignment = HorizontalAlignment.Right;
                _weatherCreditBtn.Margin = new Thickness(0, 0, 6, 0);
                _mainViewRootGrid.Children.Add(_weatherCreditBtn);
            }
        }

        internal void InvokeEmbeddedHeaderPillClick()
        {
            if (_timer.Status == TimerStatus.Done) ResetTimer();
            else ToggleStartPause();
        }

        internal void DisposeEmbeddedHost()
        {
            _allowClose = true;
            CleanupResources();
            try { Close(); } catch { }
        }

        private void CleanupResources()
        {
            try { _weatherCts.Cancel(); } catch { }
            try { _geoCts?.Cancel(); } catch { }
            _tickTimer.Stop();
            _weatherPollTimer.Stop();
            _savePosTimer.Stop();
            _toastTimer.Stop();
            _geoDebounceTimer.Stop();
            SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            if (_wndSource != null)
            {
                try { _wndSource.RemoveHook(WndProc); } catch { }
                _wndSource = null;
            }
            ChimeSynthesizer.Stop();
            _hotkeys.Dispose();
            _tray?.Dispose();
            _weather.Dispose();
        }

        private void WireEvents()
        {
            SourceInitialized += OnSourceInitialized;
            Loaded += (_, _) =>
            {
                if (_isSelfTest)
                {
                    ApplyMonitorConstraints();
                    RefreshMainView();
                    return;
                }
                EnsureNativeWindowInitialized();
                EnsureBackgroundServicesStarted();
                RestorePositionAndMonitorScale();
                if (!_settings.LastWindowVisible && Visibility == Visibility.Visible)
                {
                    _settings.LastWindowVisible = true;
                    SettingsManager.Save(_settings);
                }
                RefreshMainView();
            };
            LocationChanged += (_, _) =>
            {
                if (_isSelfTest || !IsLoaded || _isRestoringPosition || _isResizing || !IsVisible) return;
                UpdateMonitorScaleForCurrentWindow();
                _savePosTimer.Stop();
                _savePosTimer.Start();
            };
            Closing += (_, e) =>
            {
                if (!_allowClose)
                {
                    e.Cancel = true;
                    HideToTray();
                    return;
                }
                if (!_isSelfTest) SavePhysicalPosition();
                CleanupResources();
            };
            PreviewKeyDown += OnWindowPreviewKeyDown;

            _hotkeys.HotkeyPressed += id =>
            {
                if (id == HotkeyManager.HotkeyToggleShow) ToggleVisibility();
            };

            if (_tray != null)
            {
                _tray.ToggleShowRequested += ToggleVisibility;
                _tray.QuickStartPresetRequested += id =>
                {
                    var p = _settings.TimerPresets.FirstOrDefault(x => x.Id == id);
                    if (p != null) QuickStartPreset(p);
                };
                _tray.ToggleTimerPauseRequested += ToggleStartPause;
                _tray.ResetTimerRequested += ResetTimer;
                _tray.RefreshWeatherRequested += () => _ = RefreshWeatherAsync(manual: true);
                _tray.ToggleTopmostRequested += ToggleTopmost;
                _tray.ToggleStartupRequested += () =>
                {
                    bool next = !SettingsManager.IsStartWithWindowsEnabled();
                    bool ok = SettingsManager.SetStartWithWindows(next);
                    if (!ok && next && SettingsManager.IsStartupBlockedByWindows())
                        SettingsManager.OpenWindowsStartupSettings();
                    if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
                };
                _tray.ResetPositionAndSizeRequested += ResetPositionAndSize;
                _tray.ExitRequested += () =>
                {
                    PrepareShutdown();
                    Application.Current?.Shutdown();
                };
                _tray.GetZonesSummary = BuildCompactZonesSummary;
                _tray.GetPresets = () => _settings.TimerPresets;
                _tray.GetTimerSnapshot = () => _timer.GetSnapshot();
                _tray.GetTopmostState = () => _settings.AlwaysOnTop;
                _tray.GetStartupState = SettingsManager.IsStartWithWindowsEnabled;
            }

            SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        private void EnsureBackgroundServicesStarted()
        {
            if (_backgroundServicesStarted || _isSelfTest) return;
            _backgroundServicesStarted = true;
            _tickTimer.Start();
            _weatherPollTimer.Start();
            if (_settings.ShowWeather) _ = RefreshWeatherAsync(manual: false);
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            EnsureNativeWindowInitialized();
        }

        private void EnsureNativeWindowInitialized()
        {
            if (_nativeInitialized) return;
            _nativeInitialized = true;

            var helper = new WindowInteropHelper(this);
            _hwnd = helper.EnsureHandle();
            _wndSource = HwndSource.FromHwnd(_hwnd);
            _wndSource?.AddHook(WndProc);

            if (_isSelfTest) return;

            _hotkeys.Attach(this);
            var failed = _hotkeys.SetEnabled(_settings.HotkeysEnabled);
            if (failed.Count > 0)
                ShowToast($"Hotkey conflict: {string.Join(", ", failed)}", null, 3500);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WmNcLButtonDblClk ||
                (msg == WmSysCommand && (wParam.ToInt64() & 0xFFF0) == ScMaximize))
            {
                handled = true;
                return IntPtr.Zero;
            }
            if (msg == WmEnterSizeMove) _isMovingWindow = true;
            else if (msg == WmExitSizeMove)
            {
                _isMovingWindow = false;
                ClampToActiveMonitorWorkArea();
                SavePhysicalPosition();
            }
            return IntPtr.Zero;
        }

        private void OnSystemPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category == UserPreferenceCategory.General &&
                string.Equals(_settings.ThemePreference, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                Dispatcher.BeginInvoke(() =>
                {
                    ApplyTheme();
                    RefreshMainView();
                    if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
                });
            }
        }

        private void OnDisplaySettingsChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(ClampToActiveMonitorWorkArea);
        }

        private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _timer.Tick();
                    UpdateLiveTimerAndClocks();
                    if (_settings.ShowWeather) _ = RefreshWeatherAsync(manual: false);
                });
            }
        }

        private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_activeModalKind != null) { CloseModal(); e.Handled = true; return; }
                if (_settingsOpen) { ToggleSettings(); e.Handled = true; return; }
            }

            // not with Alt: Ctrl+Alt is AltGr, which types characters such as } and ~
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == ModifierKeys.Control)
            {
                if (e.Key == Key.OemPlus || e.Key == Key.Add) { AdjustMonitorScale(+10); e.Handled = true; return; }
                if (e.Key == Key.OemMinus || e.Key == Key.Subtract) { AdjustMonitorScale(-10); e.Handled = true; return; }
                if (e.Key == Key.D0 || e.Key == Key.NumPad0) { SetMonitorScale(100); e.Handled = true; return; }
                if (e.Key == Key.R && _activeModalKind == null && !_settingsOpen) { ResetTimer(); e.Handled = true; return; }
            }

            if (e.Key == Key.Space && _activeModalKind == null && !_settingsOpen &&
                Keyboard.FocusedElement is not TextBox)
            {
                ToggleStartPause();
                e.Handled = true;
            }
        }

        private void ApplyTheme()
        {
            _isLightTheme = ThemePalette.ResolveIsLight(_settings.ThemePreference);
            var set = ThemePalette.ApplyToResources(Resources, _isLightTheme);
            if (_cardShadow != null) _cardShadow.Opacity = set.ShadowOpacity;
            _lastRenderSignature = string.Empty;
        }

        #region Visual Tree Construction

        private void BuildVisualTree()
        {
            _rootContainer = new Grid
            {
                Margin = new Thickness(ShadowMarginDip),
                LayoutTransform = _uiScale
            };

            _cardShadow = new DropShadowEffect
            {
                BlurRadius = 20,
                ShadowDepth = 5,
                Direction = 270,
                Color = Colors.Black,
                Opacity = 0.58
            };

            _mainCard = new Border
            {
                Width = _settings.WidthDip,
                Height = _settings.CustomHeightDip ?? double.NaN,
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                Effect = _cardShadow,
                SnapsToDevicePixels = true
            };
            _mainCard.SetResourceReference(Border.BackgroundProperty, "BrushCardBg");
            _mainCard.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");

            var cardLayers = new Grid();

            // Layer 0: Header + Shared Outer ScrollViewer (Main View OR Locked-Height Settings Card)
            var layer0 = new Grid { Margin = new Thickness(12, 10, 12, 12) };
            layer0.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layer0.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = BuildHeaderBar();
            Grid.SetRow(header, 0);
            layer0.Children.Add(header);

            _mainScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                MaxHeight = 560
            };

            var bodyHost = new StackPanel();
            _mainContentGrid = BuildMainView();
            _settingsView = BuildSettingsView();
            _settingsView.Visibility = Visibility.Collapsed;

            bodyHost.Children.Add(_mainContentGrid);
            bodyHost.Children.Add(_settingsView);
            _mainScroll.Content = bodyHost;

            Grid.SetRow(_mainScroll, 1);
            layer0.Children.Add(_mainScroll);

            cardLayers.Children.Add(layer0);

            // Layer 20: Floating Popover Scrim
            _overlayScrim = new Border
            {
                CornerRadius = new CornerRadius(14),
                Visibility = Visibility.Collapsed,
                Padding = new Thickness(12)
            };
            _overlayScrim.SetResourceReference(Border.BackgroundProperty, "BrushScrimBg");
            _overlayScrim.MouseDown += (_, e) =>
            {
                if (e.OriginalSource == _overlayScrim) CloseModal();
            };

            _overlayHost = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            _overlayScrim.Child = _overlayHost;
            Panel.SetZIndex(_overlayScrim, 20);
            cardLayers.Children.Add(_overlayScrim);

            // Layer 30: Non-Resizing Floating Toast Overlay
            _toastBorder = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(12, 0, 12, 10),
                VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Collapsed
            };
            _toastBorder.SetResourceReference(Border.BackgroundProperty, "BrushToastBg");
            _toastBorder.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");

            var toastDock = new DockPanel { LastChildFill = true };
            _toastActionsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_toastActionsPanel, Dock.Right);
            toastDock.Children.Add(_toastActionsPanel);

            _toastMsgText = new TextBlock
            {
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            _toastMsgText.SetResourceReference(TextBlock.ForegroundProperty, "BrushToastText");
            toastDock.Children.Add(_toastMsgText);
            _toastBorder.Child = toastDock;
            Panel.SetZIndex(_toastBorder, 30);
            cardLayers.Children.Add(_toastBorder);

            // Layer 40: Free 2-Axis Resize Thumbs + Bottom-Right Visual Cue
            AttachResizeThumbs(cardLayers);

            _mainCard.Child = cardLayers;
            _rootContainer.Children.Add(_mainCard);
            Content = _rootContainer;
        }

        private Grid BuildHeaderBar()
        {
            var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _titleDragArea = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
            _titleDragArea.MouseLeftButtonDown += (_, e) =>
            {
                if (_headerPillBtn != null && _headerPillBtn.Visibility == Visibility.Visible && _headerPillBtn.IsMouseOver)
                    return;
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try
                    {
                        DragMove();
                        ClampToActiveMonitorWorkArea();
                        SavePhysicalPosition();
                    }
                    catch { }
                }
            };

            var leftRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            // 22x20 Icon Host with 20x20 Fluent Layered Glass icon + 8x8 live status dot
            var iconHost = new Grid { Width = 22, Height = 20, Margin = new Thickness(0, 0, 7, 0) };
            var logoImg = new Image
            {
                Width = 20,
                Height = 20,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(logoImg, BitmapScalingMode.HighQuality);
            try
            {
                using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("TimePulse.assets.timepulse.png");
                if (s != null) logoImg.Source = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch { }
            iconHost.Children.Add(logoImg);

            _statusDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                StrokeThickness = 1.5
            };
            _statusDot.SetResourceReference(Shape.FillProperty, "BrushSuccess");
            _statusDot.SetResourceReference(Shape.StrokeProperty, "BrushCardBg");
            iconHost.Children.Add(_statusDot);
            leftRow.Children.Add(iconHost);

            var titleTb = new TextBlock
            {
                Text = "TimePulse",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            leftRow.Children.Add(titleTb);

            // Live clickable timer pill (exact Height=20 + CornerRadius=10 -> crisp flat-edged stadium pill in WPF)
            _headerPillBtn = CreateFlatButton(new CornerRadius(10), new Thickness(8, 0, 8, 0));
            _headerPillBtn.Height = 20;
            _headerPillBtn.VerticalAlignment = VerticalAlignment.Center;
            _headerPillBtn.Margin = new Thickness(8, 0, 0, 0);
            _headerPillBtn.Visibility = Visibility.Collapsed;
            _headerPillBtn.ToolTip = "Click to Pause / Resume active timer";
            _headerPillBtn.Click += (_, _) =>
            {
                if (_timer.Status == TimerStatus.Done) ResetTimer();
                else ToggleStartPause();
            };

            var pillSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _headerPillDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _headerPillText = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Typography.SetNumeralAlignment(_headerPillText, FontNumeralAlignment.Tabular);
            pillSp.Children.Add(_headerPillDot);
            pillSp.Children.Add(_headerPillText);
            _headerPillBtn.Content = pillSp;
            leftRow.Children.Add(_headerPillBtn);

            _titleDragArea.Children.Add(leftRow);
            Grid.SetColumn(_titleDragArea, 0);
            header.Children.Add(_titleDragArea);

            // 3 Crisp 32x32 DIP AudioRoute-Parity Header Buttons: Pin, Smooth 8-Tooth Gear, Hide
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            (_pinBtn, _pinBtnIcon) = CreateHeaderIconButton(GeoPin, "Always on Top", ToggleTopmost);
            (_settingsBtn, _settingsBtnIcon) = CreateHeaderIconButton(GeoGear, "Settings", ToggleSettings);
            var (minBtn, _) = CreateHeaderIconButton(GeoMin, "Hide to System Tray (Ctrl+Alt+T)", HideToTray);

            _pinBtn.Margin = new Thickness(0, 0, 2, 0);
            _settingsBtn.Margin = new Thickness(0, 0, 2, 0);

            actions.Children.Add(_pinBtn);
            actions.Children.Add(_settingsBtn);
            actions.Children.Add(minBtn);

            Grid.SetColumn(actions, 1);
            header.Children.Add(actions);

            return header;
        }

        private Grid BuildMainView()
        {
            _mainViewRootGrid = new Grid();
            var g = _mainViewRootGrid;
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Card: Space-Optimized 3 World Clocks + Live Weather (zero redundant header!)
            _zonesHostBorder = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6)
            };
            _zonesHostBorder.SetResourceReference(Border.BackgroundProperty, "BrushSystemSectionBg");
            _zonesHostBorder.SetResourceReference(Border.BorderBrushProperty, "BrushSectionBorder");
            _zonesHostGrid = new Grid();
            _zonesHostBorder.Child = _zonesHostGrid;
            Grid.SetRow(_zonesHostBorder, 0);
            g.Children.Add(_zonesHostBorder);

            // Bottom Card: Prominent 96x96 DIP Visual Timer Dial + Right-Hand Controls & 1-Tap Presets
            _timerCard = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10)
            };
            var timerCard = _timerCard;
            timerCard.SetResourceReference(Border.BackgroundProperty, "BrushSectionBg");
            timerCard.SetResourceReference(Border.BorderBrushProperty, "BrushSectionBorder");

            _timerGrid = new Grid();
            var timerGrid = _timerGrid;
            timerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _timerGridSpacerCol = new ColumnDefinition { Width = new GridLength(12) };
            timerGrid.ColumnDefinitions.Add(_timerGridSpacerCol);
            timerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left: 96x96 Radial Visual Timer Dial
            _timerDialBtn = CreateFlatButton(new CornerRadius(48), new Thickness(0));
            _timerDialBtn.Width = 96;
            _timerDialBtn.Height = 96;
            _timerDialBtn.BorderThickness = new Thickness(0);
            _timerDialBtn.ToolTip = "Click dial to Start / Pause timer";
            _timerDialBtn.Click += (_, _) => ToggleStartPause();

            var dialCanvas = new Grid { Width = 96, Height = 96 };
            _timerDialBg = new Ellipse { Width = 96, Height = 96 };
            dialCanvas.Children.Add(_timerDialBg);

            var trackCircle = new Ellipse
            {
                Width = 82,
                Height = 82,
                StrokeThickness = 6.5,
                Opacity = 0.65
            };
            trackCircle.SetResourceReference(Shape.StrokeProperty, "BrushControlBorder");
            dialCanvas.Children.Add(trackCircle);

            _timerRingArc = new Path
            {
                Width = 96,
                Height = 96,
                StrokeThickness = 6.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            dialCanvas.Children.Add(_timerRingArc);

            var centerStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _timerDigitsText = new TextBlock
            {
                FontSize = 19,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Typography.SetNumeralAlignment(_timerDigitsText, FontNumeralAlignment.Tabular);
            _timerDigitsText.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");

            _timerSubText = new TextBlock
            {
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                MaxWidth = 70,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0)
            };

            centerStack.Children.Add(_timerDigitsText);
            centerStack.Children.Add(_timerSubText);
            dialCanvas.Children.Add(centerStack);

            _timerDialBtn.Content = dialCanvas;
            Grid.SetColumn(_timerDialBtn, 0);
            timerGrid.Children.Add(_timerDialBtn);

            // Right: Full-Mode Transport Controls + 1-Tap Presets
            _timerRightStack = new Grid();
            var rightStack = _timerRightStack;
            rightStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rightStack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            rightStack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var transportDock = new DockPanel { LastChildFill = false };

            var sub1mBtn = CreateControlButton("−1m", "Subtract 1 minute", () => ExtendTimer(-60));
            sub1mBtn.Margin = new Thickness(0, 0, 4, 0);
            transportDock.Children.Add(sub1mBtn);

            var add1mBtn = CreateControlButton("+1m", "Add +1 minute", () => ExtendTimer(60));
            add1mBtn.Margin = new Thickness(0, 0, 4, 0);
            transportDock.Children.Add(add1mBtn);

            var resetBtn = CreateFlatButton(new CornerRadius(8), new Thickness(0));
            resetBtn.Width = 28;
            resetBtn.Height = 26;
            resetBtn.ToolTip = "Reset timer (Ctrl+R)";
            resetBtn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
            resetBtn.SetResourceReference(Control.BorderBrushProperty, "BrushControlBorder");
            resetBtn.BorderThickness = new Thickness(1);
            var resetIcon = MakeVectorIcon(GeoReset, 13, 1.8);
            resetIcon.SetResourceReference(Shape.StrokeProperty, "BrushTextSecondary");
            resetBtn.Content = resetIcon;
            resetBtn.Click += (_, _) => ResetTimer();
            transportDock.Children.Add(resetBtn);

            var newPresetBtn = CreateFlatButton(new CornerRadius(8), new Thickness(8, 4, 8, 4));
            newPresetBtn.SetResourceReference(Control.BackgroundProperty, "BrushAccentBg");
            newPresetBtn.SetResourceReference(Control.BorderBrushProperty, "BrushAccent");
            newPresetBtn.BorderThickness = new Thickness(1);
            var newLbl = new TextBlock { Text = "+ New", FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            newLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");
            newPresetBtn.Content = newLbl;
            newPresetBtn.ToolTip = "Create a new productivity timer preset";
            newPresetBtn.Click += (_, _) => OpenPresetModal(null);
            DockPanel.SetDock(newPresetBtn, Dock.Right);
            transportDock.Children.Add(newPresetBtn);

            Grid.SetRow(transportDock, 0);
            rightStack.Children.Add(transportDock);

            var presetsBorder = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 6, 0, 0)
            };
            presetsBorder.SetResourceReference(Border.BorderBrushProperty, "BrushSectionBorder");
            _presetsWrap = new WrapPanel { Orientation = Orientation.Horizontal };
            presetsBorder.Child = _presetsWrap;
            Grid.SetRow(presetsBorder, 2);
            rightStack.Children.Add(presetsBorder);

            Grid.SetColumn(rightStack, 2);
            timerGrid.Children.Add(rightStack);

            // Compact-Mode Side Controls (stacked -1m / +1m / Reset beside tappable circle)
            _compactTimerBtns = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                Width = 46,
                Visibility = Visibility.Collapsed
            };
            var cSubBtn = CreateControlButton("−1m", "Subtract 1 minute", () => ExtendTimer(-60));
            cSubBtn.Height = 26;
            cSubBtn.Padding = new Thickness(4, 0, 4, 0);
            cSubBtn.Margin = new Thickness(0, 0, 0, 4);
            _compactTimerBtns.Children.Add(cSubBtn);

            var cAddBtn = CreateControlButton("+1m", "Add +1 minute", () => ExtendTimer(60));
            cAddBtn.Height = 26;
            cAddBtn.Padding = new Thickness(4, 0, 4, 0);
            cAddBtn.Margin = new Thickness(0, 0, 0, 4);
            _compactTimerBtns.Children.Add(cAddBtn);

            var cResetBtn = CreateFlatButton(new CornerRadius(8), new Thickness(0));
            cResetBtn.Height = 26;
            cResetBtn.ToolTip = "Reset timer (Ctrl+R)";
            cResetBtn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
            cResetBtn.SetResourceReference(Control.BorderBrushProperty, "BrushControlBorder");
            cResetBtn.BorderThickness = new Thickness(1);
            var cResetIcon = MakeVectorIcon(GeoReset, 13, 1.8);
            cResetIcon.SetResourceReference(Shape.StrokeProperty, "BrushTextSecondary");
            cResetBtn.Content = cResetIcon;
            cResetBtn.Click += (_, _) => ResetTimer();
            _compactTimerBtns.Children.Add(cResetBtn);

            Grid.SetColumn(_compactTimerBtns, 2);
            timerGrid.Children.Add(_compactTimerBtns);

            timerCard.Child = timerGrid;
            Grid.SetRow(timerCard, 2);
            g.Children.Add(timerCard);

            return g;
        }

        private Border BuildSettingsView()
        {
            var outer = new Border
            {
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 3, 0)
            };
            outer.SetResourceReference(Border.BackgroundProperty, "BrushSectionBg");
            outer.SetResourceReference(Border.BorderBrushProperty, "BrushSectionBorder");

            var stack = new StackPanel();

            // Top Bar: <- Back | SETTINGS (exact AudioRoute / CamTune / CalQuick parity)
            var topBar = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

            var backBtn = CreateFlatButton(new CornerRadius(6), new Thickness(8, 4, 8, 4));
            backBtn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
            backBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
            backBtn.ToolTip = "Return to TimePulse (Esc)";
            var backLbl = new TextBlock { Text = "← Back", FontSize = 11.5, FontWeight = FontWeights.Medium };
            backLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            backBtn.Content = backLbl;
            backBtn.Click += (_, _) => ToggleSettings();
            Grid.SetColumn(backBtn, 0);
            topBar.Children.Add(backBtn);

            var title = new TextBlock
            {
                Text = "SETTINGS",
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            Grid.SetColumn(title, 1);
            topBar.Children.Add(title);
            stack.Children.Add(topBar);

            _settingsBodyPanel = new StackPanel();
            stack.Children.Add(_settingsBodyPanel);

            outer.Child = stack;
            return outer;
        }

        #endregion

        #region Rendering & Live Updates

        private void RefreshMainView()
        {
            UpdateHeaderButtons();
            RebuildZoneCards();
            RebuildPresetChips();
            UpdateLiveTimerAndClocks();
        }

        private void UpdateHeaderButtons()
        {
            ApplyHeaderToggleStyle(_pinBtn, _pinBtnIcon, _settings.AlwaysOnTop);
            ApplyHeaderToggleStyle(_settingsBtn, _settingsBtnIcon, _settingsOpen);
        }

        private void ApplyHeaderToggleStyle(Button btn, Path icon, bool active)
        {
            if (active)
            {
                btn.SetResourceReference(Control.BackgroundProperty, "BrushAccentBg");
                btn.SetResourceReference(Control.BorderBrushProperty, "BrushAccent");
                icon.SetResourceReference(Shape.StrokeProperty, "BrushAccent");
            }
            else
            {
                btn.Background = Brushes.Transparent;
                btn.BorderBrush = Brushes.Transparent;
                icon.SetResourceReference(Shape.StrokeProperty, "BrushTextSecondary");
            }
        }

        private void RebuildZoneCards()
        {
            _zonesHostGrid.Children.Clear();
            _zonesHostGrid.ColumnDefinitions.Clear();
            _zonesHostGrid.RowDefinitions.Clear();
            _liveClockTexts.Clear();

            var utcNow = DateTimeOffset.UtcNow;
            var home = GetHomeZone();
            _lastZoneMetaSignature = ComputeZoneMetaSignature(utcNow, _settings.TimeZones);
            _lastRenderSignature = string.Empty;
            bool isRows = string.Equals(_settings.ClockLayout, "Rows", StringComparison.OrdinalIgnoreCase);

            if (_embeddedCompactMode)
            {
                int homeIdx = _settings.TimeZones.IndexOf(home);
                if (homeIdx < 0) homeIdx = 0;
                var tileCard = BuildZoneTileElement(home, homeIdx, utcNow, home);
                tileCard.VerticalAlignment = VerticalAlignment.Center;
                _zonesHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _zonesHostGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                _zonesHostGrid.Children.Add(tileCard);
            }
            else if (isRows)
            {
                var stack = new StackPanel();
                for (int i = 0; i < _settings.TimeZones.Count; i++)
                {
                    int idx = i;
                    var z = _settings.TimeZones[i];
                    var rowCard = BuildZoneRowElement(z, idx, utcNow, home);
                    if (i > 0) rowCard.Margin = new Thickness(0, 5, 0, 0);
                    stack.Children.Add(rowCard);
                }
                _zonesHostGrid.Children.Add(stack);
            }
            else
            {
                for (int i = 0; i < _settings.TimeZones.Count; i++)
                {
                    if (i > 0) _zonesHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
                    _zonesHostGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                }

                for (int i = 0; i < _settings.TimeZones.Count; i++)
                {
                    int idx = i;
                    var tile = BuildZoneTileElement(_settings.TimeZones[i], idx, utcNow, home);
                    Grid.SetColumn(tile, i * 2);
                    _zonesHostGrid.Children.Add(tile);
                }
            }
            UpdateWeatherCredit();
        }

        private Border BuildZoneTileElement(TimeZoneSlot z, int index, DateTimeOffset utcNow, TimeZoneSlot home)
        {
            var local = WorldClockService.GetTimeInZone(utcNow, z);
            bool isDay = local.Hour >= 6 && local.Hour < 18;
            var (offsetLabel, dayBadge) = WorldClockService.ComputeRelativeOffset(utcNow, z, home);
            var weather = _settings.ShowWeather ? _weather.GetCached(z) : null;

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 6, 7, 6),
                Cursor = Cursors.Hand,
                ToolTip = BuildZoneTooltip(z, weather)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BrushControlBg");
            card.SetResourceReference(Border.BorderBrushProperty, z.IsHomeReference ? "BrushAccent" : "BrushControlBorder");
            card.MouseLeftButtonUp += (_, _) => OpenZoneModal(index);

            var stack = new StackPanel();

            // Row 1: ● City + compact offset (no weather icon here so city name never truncates!)
            var row1 = new DockPanel { LastChildFill = true };
            var offsetTb = new TextBlock
            {
                Text = offsetLabel,
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            };
            Typography.SetNumeralAlignment(offsetTb, FontNumeralAlignment.Tabular);
            offsetTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            DockPanel.SetDock(offsetTb, Dock.Right);
            row1.Children.Add(offsetTb);

            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            nameRow.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = ThemePalette.BrushFromHex(z.ColorHex),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var aliasTb = new TextBlock
            {
                Text = z.Alias,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            aliasTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            nameRow.Children.Add(aliasTb);
            row1.Children.Add(nameRow);
            stack.Children.Add(row1);

            // Row 2: Full-width tabular hero clock
            var timeTb = new TextBlock
            {
                Text = WorldClockService.FormatClock(local, _settings.Use24HourClock, _settings.ShowSeconds),
                FontSize = (_settings.ShowSeconds || !_settings.Use24HourClock) ? 14.5 : 18.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 3, 0, 3)
            };
            Typography.SetNumeralAlignment(timeTb, FontNumeralAlignment.Tabular);
            timeTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            _liveClockTexts.Add(timeTb);
            stack.Children.Add(timeTb);

            // Row 3: Balanced Weather Chip (clickable to toggle °C/°F) opposite Date or +1d/-1d badge
            var row3 = new DockPanel { LastChildFill = false };
            var weatherWidget = BuildWeatherChip(weather, isDay, includeConditionLabel: false);
            DockPanel.SetDock(weatherWidget, Dock.Left);
            row3.Children.Add(weatherWidget);

            if (!string.IsNullOrEmpty(dayBadge))
            {
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(4, 0, 4, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badge.SetResourceReference(Border.BackgroundProperty, "BrushAccentBg");
                var bText = new TextBlock { Text = dayBadge, FontSize = 9.5, FontWeight = FontWeights.SemiBold };
                bText.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");
                badge.Child = bText;
                DockPanel.SetDock(badge, Dock.Right);
                row3.Children.Add(badge);
            }
            else
            {
                var dateTb = new TextBlock
                {
                    Text = local.ToString("ddd d", CultureInfo.InvariantCulture),
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center
                };
                dateTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                DockPanel.SetDock(dateTb, Dock.Right);
                row3.Children.Add(dateTb);
            }

            stack.Children.Add(row3);
            card.Child = stack;
            return card;
        }

        private Border BuildZoneRowElement(TimeZoneSlot z, int index, DateTimeOffset utcNow, TimeZoneSlot home)
        {
            var local = WorldClockService.GetTimeInZone(utcNow, z);
            bool isDay = local.Hour >= 6 && local.Hour < 18;
            var (offsetLabel, dayBadge) = WorldClockService.ComputeRelativeOffset(utcNow, z, home);
            var weather = _settings.ShowWeather ? _weather.GetCached(z) : null;

            var card = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 6, 9, 6),
                Cursor = Cursors.Hand,
                ToolTip = BuildZoneTooltip(z, weather)
            };
            card.SetResourceReference(Border.BackgroundProperty, "BrushControlBg");
            card.SetResourceReference(Border.BorderBrushProperty, z.IsHomeReference ? "BrushAccent" : "BrushControlBorder");
            card.MouseLeftButtonUp += (_, _) => OpenZoneModal(index);

            var dock = new DockPanel { LastChildFill = true };

            var rightGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            var chip = BuildWeatherChip(weather, isDay, includeConditionLabel: true);
            chip.Margin = new Thickness(0, 0, 8, 0);
            rightGroup.Children.Add(chip);

            var timeTb = new TextBlock
            {
                Text = WorldClockService.FormatClock(local, _settings.Use24HourClock, _settings.ShowSeconds),
                FontSize = (_settings.ShowSeconds || !_settings.Use24HourClock) ? 13.5 : 15.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            Typography.SetNumeralAlignment(timeTb, FontNumeralAlignment.Tabular);
            timeTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            _liveClockTexts.Add(timeTb);
            rightGroup.Children.Add(timeTb);

            DockPanel.SetDock(rightGroup, Dock.Right);
            dock.Children.Add(rightGroup);

            var leftGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            leftGroup.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = ThemePalette.BrushFromHex(z.ColorHex),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            var aliasTb = new TextBlock
            {
                Text = z.Alias,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            aliasTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            leftGroup.Children.Add(aliasTb);

            var metaTb = new TextBlock
            {
                Text = $"{offsetLabel} · {local.ToString("ddd d", CultureInfo.InvariantCulture)}",
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            metaTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            leftGroup.Children.Add(metaTb);

            if (!string.IsNullOrEmpty(dayBadge))
            {
                var badge = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(4, 0, 4, 0),
                    Margin = new Thickness(5, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badge.SetResourceReference(Border.BackgroundProperty, "BrushAccentBg");
                var bText = new TextBlock { Text = dayBadge, FontSize = 9.5, FontWeight = FontWeights.SemiBold };
                bText.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");
                badge.Child = bText;
                leftGroup.Children.Add(badge);
            }

            dock.Children.Add(leftGroup);
            card.Child = dock;
            return card;
        }

        private FrameworkElement BuildWeatherChip(ZoneWeatherSnapshot? weather, bool isDay, bool includeConditionLabel)
        {
            var sp = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            if (weather != null)
            {
                var (kind, label) = WeatherService.MapWmoCode(weather.WmoCode);
                var (geo, brushKey) = GetWeatherGlyph(kind, weather.IsDay);
                var icon = MakeVectorIcon(geo, 12, 1.8);
                icon.SetResourceReference(Shape.StrokeProperty, brushKey);
                icon.Margin = new Thickness(0, 0, 3, 0);
                sp.Children.Add(icon);

                var tempTb = new TextBlock
                {
                    Text = WeatherService.FormatTemp(weather.TemperatureC, _settings.TemperatureUnit, includeUnitLetter: false),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Typography.SetNumeralAlignment(tempTb, FontNumeralAlignment.Tabular);
                tempTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                sp.Children.Add(tempTb);

                if (includeConditionLabel)
                {
                    var condTb = new TextBlock
                    {
                        Text = " " + label,
                        FontSize = 10,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    condTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                    sp.Children.Add(condTb);
                }

                var btn = new Border
                {
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand,
                    ToolTip = "Click to toggle °C / °F",
                    Child = sp
                };
                btn.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    ToggleTemperatureUnit();
                };
                return btn;
            }

            // Offline / coordinate-less fallback: crisp Sun/Moon day-night cue
            var fallbackIcon = MakeVectorIcon(isDay ? GeoSun : GeoMoon, 11, 1.8);
            fallbackIcon.SetResourceReference(Shape.StrokeProperty, isDay ? "BrushWarning" : "BrushNight");
            fallbackIcon.Margin = new Thickness(0, 0, 3, 0);
            sp.Children.Add(fallbackIcon);

            var dayTb = new TextBlock
            {
                Text = isDay ? "Day" : "Night",
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center
            };
            dayTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            sp.Children.Add(dayTb);
            return sp;
        }

        private static (string Geo, string BrushKey) GetWeatherGlyph(WeatherConditionKind kind, bool isDay) => kind switch
        {
            WeatherConditionKind.Clear => (isDay ? GeoSun : GeoMoon, isDay ? "BrushWarning" : "BrushNight"),
            WeatherConditionKind.PartlyCloudy => (isDay ? GeoPartly : GeoMoon, isDay ? "BrushWarning" : "BrushNight"),
            WeatherConditionKind.Rain => (GeoRain, "BrushAccent"),
            WeatherConditionKind.Snow => (GeoSnow, "BrushAccent"),
            WeatherConditionKind.Storm => (GeoStorm, "BrushWarning"),
            WeatherConditionKind.Fog => (GeoFog, "BrushTextSecondary"),
            _ => (GeoCloud, "BrushTextSecondary")
        };

        private string BuildZoneTooltip(TimeZoneSlot z, ZoneWeatherSnapshot? w)
        {
            if (w == null) return $"{z.Alias} ({z.IanaId}) — Click to change city";
            var (_, label) = WeatherService.MapWmoCode(w.WmoCode);
            string u = _settings.TemperatureUnit;
            return $"{z.Alias} · {WeatherService.FormatTemp(w.TemperatureC, u, true)} " +
                   $"(Feels {WeatherService.FormatTemp(w.FeelsLikeC, u, true)}) · {label} · " +
                   $"H {WeatherService.FormatTemp(w.HighC, u, false)} / L {WeatherService.FormatTemp(w.LowC, u, false)} · Click to change";
        }

        private void RebuildPresetChips()
        {
            _presetsWrap.Children.Clear();
            string activeId = _timer.ActivePreset.Id;

            foreach (var p in _settings.TimerPresets)
            {
                var preset = p;
                bool isActive = string.Equals(preset.Id, activeId, StringComparison.OrdinalIgnoreCase);

                var chip = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(7, 3, 4, 3),
                    Margin = new Thickness(0, 0, 5, 5),
                    Cursor = Cursors.Hand,
                    ToolTip = $"Left-click to {(_settings.AutoStartOnPresetClick ? "start" : "load")} {preset.Name} · Right-click to edit"
                };
                chip.SetResourceReference(Border.BackgroundProperty, isActive ? "BrushAccentBg" : "BrushControlBg");
                chip.SetResourceReference(Border.BorderBrushProperty, isActive ? "BrushAccent" : "BrushControlBorder");
                chip.MouseLeftButtonUp += (_, _) => QuickStartPreset(preset);
                chip.MouseRightButtonUp += (_, _) => OpenPresetModal(preset);

                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new Ellipse
                {
                    Width = 6,
                    Height = 6,
                    Fill = ThemePalette.BrushFromHex(preset.ColorHex),
                    Margin = new Thickness(0, 0, 5, 0)
                });

                var lbl = new TextBlock
                {
                    Text = preset.Name,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium,
                    VerticalAlignment = VerticalAlignment.Center
                };
                lbl.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "BrushAccent" : "BrushTextPrimary");
                sp.Children.Add(lbl);

                var delBtn = new Button
                {
                    Content = "×",
                    FontSize = 11,
                    Width = 15,
                    Height = 15,
                    Margin = new Thickness(3, 0, 0, 0),
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Opacity = 0.55,
                    ToolTip = "Remove preset"
                };
                delBtn.SetResourceReference(Control.ForegroundProperty, isActive ? "BrushAccent" : "BrushTextSecondary");
                delBtn.Click += (_, e) => { e.Handled = true; DeletePreset(preset.Id); };
                sp.Children.Add(delBtn);

                chip.Child = sp;
                _presetsWrap.Children.Add(chip);
            }
        }

        internal static string ComputeZoneMetaSignature(DateTimeOffset utcNow, IReadOnlyList<TimeZoneSlot> zones)
        {
            if (zones == null || zones.Count == 0) return string.Empty;
            var home = zones.FirstOrDefault(z => z.IsHomeReference) ?? zones[0];
            var parts = new string[zones.Count];
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                var local = WorldClockService.GetTimeInZone(utcNow, z);
                var (off, badge) = WorldClockService.ComputeRelativeOffset(utcNow, z, home);
                bool isDay = local.Hour >= 6 && local.Hour < 18;
                parts[i] = $"{z.Id}|{local:yyyyMMdd}|{off}|{badge}|{(isDay ? 'D' : 'N')}";
            }
            return string.Join(";", parts);
        }

        private void OnTick(object? sender, EventArgs e)
        {
            _timer.Tick();
            _tickCounter++;
            if ((_tickCounter & 1) == 0) _pulsePhase = !_pulsePhase; // smooth ~500ms half-period breathing pulse
            UpdateLiveTimerAndClocks();
        }

        private void UpdateLiveTimerAndClocks()
        {
            var utcNow = DateTimeOffset.UtcNow;

            // Detect midnight / +1d / DST / day-night boundary rollovers and rebuild zone badges automatically
            if (!_settingsOpen)
            {
                string metaSig = ComputeZoneMetaSignature(utcNow, _settings.TimeZones);
                if (!string.Equals(metaSig, _lastZoneMetaSignature, StringComparison.Ordinal))
                {
                    RebuildZoneCards();
                }
                else if (_embeddedCompactMode && _liveClockTexts.Count == 1)
                {
                    var local = WorldClockService.GetTimeInZone(utcNow, GetHomeZone());
                    string formatted = WorldClockService.FormatClock(local, _settings.Use24HourClock, _settings.ShowSeconds);
                    if (!string.Equals(_liveClockTexts[0].Text, formatted, StringComparison.Ordinal))
                        _liveClockTexts[0].Text = formatted;
                }
                else if (_liveClockTexts.Count == _settings.TimeZones.Count)
                {
                    for (int i = 0; i < _settings.TimeZones.Count; i++)
                    {
                        var local = WorldClockService.GetTimeInZone(utcNow, _settings.TimeZones[i]);
                        string formatted = WorldClockService.FormatClock(local, _settings.Use24HourClock, _settings.ShowSeconds);
                        if (!string.Equals(_liveClockTexts[i].Text, formatted, StringComparison.Ordinal))
                            _liveClockTexts[i].Text = formatted;
                    }
                }
            }

            var snap = _timer.GetSnapshot(utcNow);
            var vc = TimerEngine.EvaluateVisualColor(snap, _isLightTheme);

            // Skip redundant brush & PathGeometry allocations when visually unchanged (e.g., idle between minutes)
            int quantizedRatio = snap.Status == TimerStatus.Running
                ? (int)Math.Round(snap.RemainingRatio * 1000.0)
                : 1000;
            bool pulseDim = vc.Pulse && _pulsePhase;
            string renderSig = $"{snap.PresetId}|{snap.PresetName}|{(int)snap.Status}|{(int)snap.Phase}|" +
                               $"{snap.RemainingSeconds}|{snap.OvertimeSeconds}|{quantizedRatio}|" +
                               $"{vc.R},{vc.G},{vc.B}|{(pulseDim ? 1 : 0)}|{(_isLightTheme ? 1 : 0)}|{(_settings.CountOvertime ? 1 : 0)}";

            if (!string.Equals(renderSig, _lastRenderSignature, StringComparison.Ordinal))
            {
                _lastRenderSignature = renderSig;

                var strokeBrush = ThemePalette.Freeze(255, vc.R, vc.G, vc.B);
                var fillBrush = ThemePalette.Freeze(vc.FillAlpha, vc.R, vc.G, vc.B);

                // Header status dot & live countdown pill
                _statusDot.Fill = snap.Status == TimerStatus.Idle
                    ? (Brush)Resources["BrushSuccess"]
                    : strokeBrush;

                if (snap.Status != TimerStatus.Idle)
                {
                    _headerPillBtn.Visibility = Visibility.Visible;
                    _headerPillBtn.Background = fillBrush;
                    _headerPillBtn.BorderBrush = strokeBrush;
                    _headerPillBtn.BorderThickness = new Thickness(1);
                    _headerPillDot.Fill = strokeBrush;
                    _headerPillText.Foreground = strokeBrush;

                    string shortName = ShortPresetLabel(snap.PresetName);
                    _headerPillText.Text = snap.Status switch
                    {
                        TimerStatus.Done => $"Done · {shortName}",
                        TimerStatus.Paused => $"⏸ {TimerEngine.FormatCountdown(snap.RemainingSeconds)}",
                        _ => $"{TimerEngine.FormatCountdown(snap.RemainingSeconds)} · {shortName}"
                    };
                }
                else
                {
                    _headerPillBtn.Visibility = Visibility.Collapsed;
                }

                // 96x96 Radial Visual Timer Dial
                double fillRatio = snap.Status == TimerStatus.Done || snap.Status == TimerStatus.Idle
                    ? 1.0
                    : snap.RemainingRatio;

                _timerDialBg.Fill = fillBrush;
                _timerDialBtn.Opacity = pulseDim ? 0.72 : 1.0;
                _timerRingArc.Stroke = strokeBrush;
                _timerRingArc.Data = BuildArcGeometry(48, 48, 41, fillRatio);

                _timerDigitsText.Text = TimerEngine.FormatCountdown(snap.RemainingSeconds);
                _timerDigitsText.FontSize = snap.RemainingSeconds >= 3600 ? 15.5 : 19.0;
                if (snap.Status == TimerStatus.Done) _timerDigitsText.Foreground = strokeBrush;
                else _timerDigitsText.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");

                _timerSubText.Foreground = strokeBrush;
                string phaseLbl = snap.Phase == TimerPhase.Break ? "Break" : ShortPresetLabel(snap.PresetName);
                _timerSubText.Text = snap.Status switch
                {
                    TimerStatus.Done => _settings.CountOvertime ? $"+{TimerEngine.FormatCountdown(snap.OvertimeSeconds)}" : "↺ Done",
                    TimerStatus.Paused => "▶ Paused",
                    TimerStatus.Running => $"❚❚ {phaseLbl}",
                    _ => $"▶ {phaseLbl}"
                };
            }

            // Tri-state system tray icon + live tooltip (only push to NotifyIcon when changed)
            var trayState = snap.Status switch
            {
                TimerStatus.Done or TimerStatus.Paused => TrayIconVisualState.Alert,
                TimerStatus.Running => snap.RemainingRatio <= 0.22 ? TrayIconVisualState.Alert : TrayIconVisualState.Active,
                _ => TrayIconVisualState.Normal
            };
            string tip = snap.Status switch
            {
                TimerStatus.Running => $"TimePulse — {TimerEngine.FormatCountdown(snap.RemainingSeconds)} ({snap.PresetName})",
                TimerStatus.Paused => $"TimePulse — Paused {TimerEngine.FormatCountdown(snap.RemainingSeconds)}",
                TimerStatus.Done => $"TimePulse — Done ({snap.PresetName})",
                _ => BuildCompactZonesSummary()
            };
            if (_lastTrayState != trayState || !string.Equals(_lastTrayTooltip, tip, StringComparison.Ordinal))
            {
                _lastTrayState = trayState;
                _lastTrayTooltip = tip;
                _tray?.UpdateStatus(trayState, tip);

                if (_isEmbeddedHost)
                {
                    int sev = snap.Status switch
                    {
                        TimerStatus.Done => 3,
                        TimerStatus.Paused => 2,
                        TimerStatus.Running => snap.RemainingRatio <= 0.22 ? 2 : 1,
                        _ => 0
                    };
                    string? pill = snap.Status switch
                    {
                        TimerStatus.Running => TimerEngine.FormatCountdown(snap.RemainingSeconds),
                        TimerStatus.Paused => $"Paused {TimerEngine.FormatCountdown(snap.RemainingSeconds)}",
                        TimerStatus.Done => "Done!",
                        _ => null
                    };
                    EmbeddedBadgeChanged?.Invoke(sev, pill, tip, snap.Status == TimerStatus.Done);
                }
            }
        }

        private static Geometry BuildArcGeometry(double cx, double cy, double r, double fraction)
        {
            double clamped = Math.Clamp(fraction, 0.0, 1.0);
            if (clamped <= 0.001) return Geometry.Empty;
            if (clamped >= 0.999)
            {
                var full = new EllipseGeometry(new Point(cx, cy), r, r);
                full.Freeze();
                return full;
            }

            double startAngle = -Math.PI / 2.0;
            double sweepAngle = clamped * 2.0 * Math.PI;
            double endAngle = startAngle + sweepAngle;

            var startPt = new Point(cx + r * Math.Cos(startAngle), cy + r * Math.Sin(startAngle));
            var endPt = new Point(cx + r * Math.Cos(endAngle), cy + r * Math.Sin(endAngle));

            var fig = new PathFigure { StartPoint = startPt, IsClosed = false };
            fig.Segments.Add(new ArcSegment(
                endPt,
                new Size(r, r),
                0,
                isLargeArc: clamped > 0.5,
                SweepDirection.Clockwise,
                isStroked: true));

            var geo = new PathGeometry(new[] { fig });
            geo.Freeze();
            return geo;
        }

        private static string ShortPresetLabel(string name)
        {
            string s = (name ?? string.Empty).Trim();
            int sp = s.IndexOf(' ');
            if (sp > 0 && sp < s.Length - 1 && char.IsDigit(s[0]))
                return s.Substring(sp + 1).Trim();
            return s;
        }

        private string BuildCompactZonesSummary()
        {
            var utcNow = DateTimeOffset.UtcNow;
            var parts = new List<string>();
            foreach (var z in _settings.TimeZones)
            {
                var local = WorldClockService.GetTimeInZone(utcNow, z);
                string clk = WorldClockService.FormatClock(local, _settings.Use24HourClock, showSeconds: false);
                var w = _settings.ShowWeather ? _weather.GetCached(z) : null;
                parts.Add(w != null
                    ? $"{z.Code} {clk} {WeatherService.FormatTemp(w.TemperatureC, _settings.TemperatureUnit, false)}"
                    : $"{z.Code} {clk}");
            }
            return string.Join(" · ", parts);
        }

        #endregion

        #region Timer & Weather Actions

        private TimerPreset GetActivePreset()
        {
            return _settings.TimerPresets.FirstOrDefault(p =>
                string.Equals(p.Id, _settings.ActivePresetId, StringComparison.OrdinalIgnoreCase))
                ?? _settings.TimerPresets[0];
        }

        private TimeZoneSlot GetHomeZone()
        {
            return _settings.TimeZones.FirstOrDefault(z => z.IsHomeReference) ?? _settings.TimeZones[0];
        }

        private void ToggleStartPause()
        {
            _timer.ToggleStartPause();
            UpdateLiveTimerAndClocks();
        }

        private void ResetTimer()
        {
            _timer.Reset();
            HideToast();
            UpdateLiveTimerAndClocks();
        }

        private void ExtendTimer(int deltaSec)
        {
            if (deltaSec == 0) return;
            if (deltaSec > 0)
            {
                _timer.Extend(deltaSec);
                HideToast();
                ShowToast($"Added +{Math.Max(1, deltaSec / 60)}m to timer", null, 2200);
            }
            else
            {
                _timer.Adjust(deltaSec);
                HideToast();
                ShowToast($"Subtracted −{Math.Max(1, Math.Abs(deltaSec) / 60)}m from timer", null, 2200);
            }
            UpdateLiveTimerAndClocks();
        }

        private void QuickStartPreset(TimerPreset preset)
        {
            _settings.ActivePresetId = preset.Id;
            SettingsManager.Save(_settings);
            _timer.LoadPreset(preset, _settings.AutoStartOnPresetClick);
            if (_settingsOpen) ToggleSettings();
            RebuildPresetChips();
            UpdateLiveTimerAndClocks();
            ShowToast(_settings.AutoStartOnPresetClick ? $"Started {preset.Name}" : $"Loaded {preset.Name}", null, 2000);
        }

        private void OnTimerPhaseCompleted(TimerPreset preset, TimerPhase finishedPhase)
        {
            Dispatcher.BeginInvoke(() =>
            {
                string sound = string.Equals(_settings.DefaultSound, "Off", StringComparison.OrdinalIgnoreCase)
                    ? "Off"
                    : (string.IsNullOrWhiteSpace(preset.Sound) ? _settings.DefaultSound : preset.Sound);
                ChimeSynthesizer.Play(sound);

                string msg = finishedPhase == TimerPhase.Break
                    ? "Break complete — back to Focus!"
                    : $"{preset.Name} complete!";

                ShowToast(msg, new[]
                {
                    ("+5m", false, (Action)(() => ExtendTimer(300))),
                    ("Restart", true, (Action)(() => { _timer.LoadPreset(preset, true); HideToast(); UpdateLiveTimerAndClocks(); }))
                }, 9000);

                UpdateLiveTimerAndClocks();
            });
        }

        private void DeletePreset(string presetId)
        {
            if (_settings.TimerPresets.Count <= 1)
            {
                ShowToast("Keep at least 1 timer preset", null, 2300);
                return;
            }
            int idx = _settings.TimerPresets.FindIndex(p => p.Id == presetId);
            if (idx < 0) return;
            var removed = _settings.TimerPresets[idx];
            _settings.TimerPresets.RemoveAt(idx);
            _undoDeletedPreset = (removed, idx);

            if (string.Equals(_settings.ActivePresetId, presetId, StringComparison.OrdinalIgnoreCase))
            {
                _settings.ActivePresetId = _settings.TimerPresets[0].Id;
                _timer.LoadPreset(_settings.TimerPresets[0], autoStart: false);
            }
            SettingsManager.Save(_settings);
            RebuildPresetChips();
            if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
            UpdateLiveTimerAndClocks();

            ShowToast($"Deleted \"{removed.Name}\"", new[]
            {
                ("Undo", true, (Action)UndoDeletedPreset)
            }, 4500);
        }

        private void UndoDeletedPreset()
        {
            if (!_undoDeletedPreset.HasValue) return;
            var (preset, idx) = _undoDeletedPreset.Value;
            _undoDeletedPreset = null;
            int insertAt = Math.Clamp(idx, 0, _settings.TimerPresets.Count);
            _settings.TimerPresets.Insert(insertAt, preset);
            SettingsManager.Save(_settings);
            HideToast();
            RebuildPresetChips();
            if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
        }

        private void ToggleTemperatureUnit()
        {
            _settings.TemperatureUnit = string.Equals(_settings.TemperatureUnit, "C", StringComparison.OrdinalIgnoreCase) ? "F" : "C";
            SettingsManager.Save(_settings);
            RebuildZoneCards();
            if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
            ShowToast($"Temperature unit: °{_settings.TemperatureUnit}", null, 1800);
        }

        private async Task RefreshWeatherAsync(bool manual)
        {
            try
            {
                bool ok = await _weather.RefreshZonesAsync(_settings.TimeZones, _weatherCts.Token).ConfigureAwait(false);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (ok)
                    {
                        RebuildZoneCards();
                        if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
                        if (manual) ShowToast("Weather synced via Open-Meteo", null, 2100);
                    }
                    else if (manual)
                    {
                        ShowToast("Weather offline — using cached values", null, 2300);
                    }
                });
            }
            catch { }
        }

        private void ToggleTopmost()
        {
            _settings.AlwaysOnTop = !_settings.AlwaysOnTop;
            Topmost = _settings.AlwaysOnTop;
            SettingsManager.Save(_settings);
            UpdateHeaderButtons();
            ShowToast(_settings.AlwaysOnTop ? "Always on Top: ON" : "Always on Top: OFF", null, 1800);
        }

        #endregion

        #region Strict Locked-Height Scrollable Settings (DeltaH = 0 px)

        private void ToggleSettings()
        {
            CloseModal();
            if (_isEmbeddedHost)
            {
                EmbeddedCloseSettingsRequested?.Invoke();
                return;
            }
            if (!_settingsOpen)
            {
                // Lock _mainCard.Height to exact current height BEFORE swapping to Settings so DeltaH == 0 px
                // and Window (SizeToContent = WidthAndHeight) can never expand/maximize.
                double maxCardH = GetMaxLogicalCardHeightDip();
                double currentCardH = _mainCard.ActualHeight > 120
                    ? _mainCard.ActualHeight
                    : (_mainContentGrid.ActualHeight > 100 ? _mainContentGrid.ActualHeight + 64.0 : _lockedMainHeightDip);
                if (!_settings.CustomHeightDip.HasValue)
                    _lockedMainHeightDip = Math.Clamp(currentCardH, MinCardHeightDip, maxCardH);

                double lockedCardH = _settings.CustomHeightDip.HasValue
                    ? Math.Clamp(_settings.CustomHeightDip.Value, MinCardHeightDip, maxCardH)
                    : _lockedMainHeightDip;

                _mainCard.Height = lockedCardH;
                _mainScroll.Height = double.NaN;
                _mainScroll.MaxHeight = double.PositiveInfinity;

                _settingsOpen = true;
                _mainContentGrid.Visibility = Visibility.Collapsed;
                _settingsView.Visibility = Visibility.Visible;
                RebuildSettingsBody();
                _mainScroll.ScrollToTop();
            }
            else
            {
                _settingsOpen = false;
                _settingsView.Visibility = Visibility.Collapsed;
                _mainContentGrid.Visibility = Visibility.Visible;
                _mainCard.Height = _settings.CustomHeightDip ?? double.NaN;
                _mainScroll.Height = double.NaN;
                ApplyMonitorConstraints();
                _mainScroll.ScrollToTop();
                RebuildZoneCards();
                RebuildPresetChips();
            }
            UpdateHeaderButtons();
        }

        private void RebuildSettingsBody()
        {
            _settingsBodyPanel.Children.Clear();

            // 1. World Time Zones Card (BrushAccent header + BrushControlBg card — sibling parity)
            var tzStack = new StackPanel();
            tzStack.Children.Add(CreateSettingsHeader("WORLD TIME ZONES", "BrushAccent", $"{_settings.TimeZones.Count} slots"));
            for (int i = 0; i < _settings.TimeZones.Count; i++)
            {
                if (i > 0) tzStack.Children.Add(CreateHairline());
                int idx = i;
                var z = _settings.TimeZones[i];
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), LastChildFill = true };

                var changeBtn = CreateSubtleActionButton("Change", "Pick city & time zone", () => OpenZoneModal(idx));
                DockPanel.SetDock(changeBtn, Dock.Right);
                row.Children.Add(changeBtn);

                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var swatchBtn = CreateColorDotButton(z.ColorHex, () => OpenColorModal("zone", z.Id));
                left.Children.Add(swatchBtn);

                var info = new StackPanel { Margin = new Thickness(8, 0, 6, 0) };
                var l1 = new TextBlock
                {
                    Text = $"Slot {i + 1}: {z.Alias}" + (z.IsHomeReference ? " (Home)" : ""),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium
                };
                l1.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                var w = _weather.GetCached(z);
                string wSub = w != null ? $" · {WeatherService.FormatTemp(w.TemperatureC, _settings.TemperatureUnit, true)}" : "";
                var l2 = new TextBlock { Text = $"{z.IanaId}{wSub}", FontSize = 10 };
                l2.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                info.Children.Add(l1);
                info.Children.Add(l2);
                left.Children.Add(info);
                row.Children.Add(left);
                tzStack.Children.Add(row);
            }
            _settingsBodyPanel.Children.Add(WrapSettingsCard(tzStack));

            // 2. Productivity Timer Presets Card (BrushSuccess header + Accent + New button)
            var presetStack = new StackPanel();
            var presetHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            presetHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            presetHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var pTitle = new TextBlock
            {
                Text = "TIMER PRESETS",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            pTitle.SetResourceReference(TextBlock.ForegroundProperty, "BrushSuccess");
            Grid.SetColumn(pTitle, 0);
            presetHdr.Children.Add(pTitle);

            var addPLbl = new TextBlock { Text = "+ New", FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            addPLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccent");
            var addP = CreateFlatButton(new CornerRadius(6), new Thickness(8, 3, 8, 3));
            addP.SetResourceReference(Control.BackgroundProperty, "BrushAccentBg");
            addP.SetResourceReference(Control.BorderBrushProperty, "BrushAccent");
            addP.Content = addPLbl;
            addP.ToolTip = "Create a new timer preset";
            addP.Click += (_, _) => OpenPresetModal(null);
            Grid.SetColumn(addP, 1);
            presetHdr.Children.Add(addP);
            presetStack.Children.Add(presetHdr);

            for (int i = 0; i < _settings.TimerPresets.Count; i++)
            {
                if (i > 0) presetStack.Children.Add(CreateHairline());
                var preset = _settings.TimerPresets[i];
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), LastChildFill = true };
                var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var editBtn = CreateSubtleActionButton("Edit", "Edit preset", () => OpenPresetModal(preset));
                editBtn.Margin = new Thickness(0, 0, 4, 0);
                var delBtn = CreateSubtleActionButton("×", "Delete preset", () => DeletePreset(preset.Id));
                rightBtns.Children.Add(editBtn);
                rightBtns.Children.Add(delBtn);
                DockPanel.SetDock(rightBtns, Dock.Right);
                row.Children.Add(rightBtns);

                var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                left.Children.Add(CreateColorDotButton(preset.ColorHex, () => OpenColorModal("preset", preset.Id)));
                var pInfo = new StackPanel { Margin = new Thickness(8, 0, 6, 0) };
                var nameTb = new TextBlock
                {
                    Text = preset.Name,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Medium
                };
                nameTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                string meta = TimerEngine.FormatCountdown(preset.DurationSeconds) +
                              (preset.BreakSeconds > 0 ? $" · {preset.BreakSeconds / 60}m break · {preset.Cycles}×" : "");
                var metaTb = new TextBlock { Text = meta, FontSize = 10 };
                Typography.SetNumeralAlignment(metaTb, FontNumeralAlignment.Tabular);
                metaTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                pInfo.Children.Add(nameTb);
                pInfo.Children.Add(metaTb);
                left.Children.Add(pInfo);
                row.Children.Add(left);
                presetStack.Children.Add(row);
            }
            _settingsBodyPanel.Children.Add(WrapSettingsCard(presetStack));

            // 3. Clocks, Weather & Timers Card (Full-row clickable Fluent switches + hairlines + sibling pill selectors)
            var optsStack = new StackPanel();
            optsStack.Children.Add(CreateSettingsHeader("CLOCKS, WEATHER & TIMERS", "BrushAccent", null));

            optsStack.Children.Add(BuildPillChoiceRow("City Cards Layout", new[] { ("Grid", "3-Col Grid"), ("Rows", "3-Row Strip") }, _settings.ClockLayout, val =>
            {
                _settings.ClockLayout = val;
                SettingsManager.Save(_settings);
                RebuildSettingsBody();
            }));
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildFluentSwitchRow("Show Weather", "Live Open-Meteo temperatures & icons", _settings.ShowWeather, v =>
            {
                _settings.ShowWeather = v;
                SettingsManager.Save(_settings);
                if (v) _ = RefreshWeatherAsync(manual: false);
                RebuildSettingsBody();
            }));
            if (_settings.ShowWeather)
            {
                optsStack.Children.Add(BuildPillChoiceRow(null, new[] { ("C", "°C Celsius"), ("F", "°F Fahrenheit") }, _settings.TemperatureUnit, val =>
                {
                    _settings.TemperatureUnit = val;
                    SettingsManager.Save(_settings);
                    RebuildSettingsBody();
                }));
            }
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildFluentSwitchRow("24-Hour Clock", null, _settings.Use24HourClock, v => { _settings.Use24HourClock = v; SettingsManager.Save(_settings); RebuildSettingsBody(); }));
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildFluentSwitchRow("Show Seconds on Clocks", null, _settings.ShowSeconds, v => { _settings.ShowSeconds = v; SettingsManager.Save(_settings); RebuildSettingsBody(); }));
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildFluentSwitchRow("Auto-Start on Preset Click", "Start countdown immediately on 1 tap", _settings.AutoStartOnPresetClick, v => { _settings.AutoStartOnPresetClick = v; SettingsManager.Save(_settings); RebuildSettingsBody(); }));
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildFluentSwitchRow("Count Overtime After Done", "Show +MM:SS elapsed after 00:00", _settings.CountOvertime, v => { _settings.CountOvertime = v; SettingsManager.Save(_settings); RebuildSettingsBody(); }));
            optsStack.Children.Add(CreateHairline());

            optsStack.Children.Add(BuildPillChoiceRow("Completion Sound", new[] { ("Chime", "Chime"), ("Bell", "Bell"), ("Pulse", "Pulse"), ("Off", "Off") }, _settings.DefaultSound, val =>
            {
                _settings.DefaultSound = val;
                SettingsManager.Save(_settings);
                ChimeSynthesizer.Play(val);
                RebuildSettingsBody();
            }));

            if (!_isEmbeddedHost)
            {
                optsStack.Children.Add(CreateHairline());

                optsStack.Children.Add(BuildFluentSwitchRow("Start with Windows", null, SettingsManager.IsStartWithWindowsEnabled(), v =>
                {
                    bool ok = SettingsManager.SetStartWithWindows(v);
                    bool actual = SettingsManager.IsStartWithWindowsEnabled();
                    if (!ok && v && SettingsManager.IsStartupBlockedByWindows())
                    {
                        ShowToast("Turned off in Windows. Turn TimePulse on under Startup apps.", null, 4000);
                        SettingsManager.OpenWindowsStartupSettings();
                    }
                    else
                    {
                        ShowToast(ok ? (actual ? "Start with Windows enabled" : "Start with Windows disabled") : "Failed updating Windows startup", null, 2200);
                    }
                    RebuildSettingsBody();
                }));
                optsStack.Children.Add(CreateHairline());

                optsStack.Children.Add(BuildFluentSwitchRow("Start Minimized to Tray", "Start hidden in tray; otherwise remember last state", _settings.StartMinimized, v =>
                {
                    _settings.StartMinimized = v;
                    SettingsManager.Save(_settings);
                    ShowToast(v ? "Start minimized enabled" : "Start minimized disabled", null, 2000);
                    RebuildSettingsBody();
                }));
                optsStack.Children.Add(CreateHairline());

                optsStack.Children.Add(BuildFluentSwitchRow("Global Hotkey", "Ctrl+Alt+T show / hide", _settings.HotkeysEnabled, v =>
                {
                    _settings.HotkeysEnabled = v;
                    SettingsManager.Save(_settings);
                    var failed = _hotkeys.SetEnabled(v);
                    if (failed.Count > 0) ShowToast($"Hotkey conflict: {string.Join(", ", failed)}", null, 3000);
                    RebuildSettingsBody();
                }));
            }
            _settingsBodyPanel.Children.Add(WrapSettingsCard(optsStack));

            if (!_isEmbeddedHost)
            {
                // 4. UI Size (This Monitor) — exact AudioRoute / CamTune / CalQuick parity
                var scaleStack = new StackPanel();
                scaleStack.Children.Add(CreateSettingsHeader("UI SIZE (THIS MONITOR)", "BrushAccent", FormatMonitorLabel(_activeMonitorKey)));

                var stepperGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
                stepperGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
                stepperGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                stepperGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });

                var minusLbl = new TextBlock { Text = "−", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                minusLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                var minusBtn = CreateFlatButton(new CornerRadius(7), new Thickness(0, 3, 0, 3));
                minusBtn.SetResourceReference(Control.BackgroundProperty, "BrushSectionBg");
                minusBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
                minusBtn.ToolTip = "Smaller (Ctrl -)";
                minusBtn.Content = minusLbl;
                minusBtn.Click += (_, _) => AdjustMonitorScale(-10);

                var pctTb = new TextBlock { Text = $"{_currentScalePercent}%", FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                Typography.SetNumeralAlignment(pctTb, FontNumeralAlignment.Tabular);
                pctTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                var resetScaleBtn = CreateFlatButton(new CornerRadius(7), new Thickness(0, 5, 0, 5));
                resetScaleBtn.Margin = new Thickness(6, 0, 6, 0);
                resetScaleBtn.Background = Brushes.Transparent;
                resetScaleBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
                resetScaleBtn.ToolTip = "Tap to reset to 100% (Ctrl 0)";
                resetScaleBtn.Content = pctTb;
                resetScaleBtn.Click += (_, _) => SetMonitorScale(100);

                var plusLbl = new TextBlock { Text = "+", FontSize = 15, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
                plusLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                var plusBtn = CreateFlatButton(new CornerRadius(7), new Thickness(0, 3, 0, 3));
                plusBtn.SetResourceReference(Control.BackgroundProperty, "BrushSectionBg");
                plusBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
                plusBtn.ToolTip = "Larger (Ctrl +)";
                plusBtn.Content = plusLbl;
                plusBtn.Click += (_, _) => AdjustMonitorScale(+10);

                Grid.SetColumn(minusBtn, 0);
                Grid.SetColumn(resetScaleBtn, 1);
                Grid.SetColumn(plusBtn, 2);
                stepperGrid.Children.Add(minusBtn);
                stepperGrid.Children.Add(resetScaleBtn);
                stepperGrid.Children.Add(plusBtn);
                scaleStack.Children.Add(stepperGrid);

                scaleStack.Children.Add(BuildPillChoiceRow(null, new[] { ("100", "100% Normal"), ("125", "125% Touch"), ("145", "145% Large") }, _currentScalePercent.ToString(CultureInfo.InvariantCulture), val =>
                {
                    if (int.TryParse(val, out int p)) SetMonitorScale(p);
                }));
                _settingsBodyPanel.Children.Add(WrapSettingsCard(scaleStack));

                // 5. Appearance (Theme Sync) — exact AudioRoute / CamTune / CalQuick parity
                string pref = SettingsManager.NormalizeThemePreference(_settings.ThemePreference);
                string themeTag = pref == "Auto" ? $"Windows {(_isLightTheme ? "Light" : "Dark")}" : pref;
                var themeStack = new StackPanel();
                themeStack.Children.Add(CreateSettingsHeader("APPEARANCE", "BrushAccent", themeTag));
                themeStack.Children.Add(BuildPillChoiceRow(null, new[] { ("Auto", "Auto"), ("Dark", "Dark"), ("Light", "Light") }, pref, val =>
                {
                    _settings.ThemePreference = val;
                    SettingsManager.Save(_settings);
                    ApplyTheme();
                    UpdateLiveTimerAndClocks();
                    string detail = val == "Auto" ? $"Auto ({(_isLightTheme ? "Light" : "Dark")})" : val;
                    ShowToast($"Theme: {detail}", null, 1800);
                    RebuildSettingsBody();
                }));
                _settingsBodyPanel.Children.Add(WrapSettingsCard(themeStack));

                // 6. Utility Footer Row — exact 50/50 AudioRoute / CamTune / CalQuick parity
                var utilGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 2) };

                var resetLbl = new TextBlock { Text = "Reset Position & Size", FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center };
                resetLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                var resetPosBtn = CreateFlatButton(new CornerRadius(7), new Thickness(6, 6, 6, 6));
                resetPosBtn.Margin = new Thickness(0, 0, 4, 0);
                resetPosBtn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
                resetPosBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
                resetPosBtn.ToolTip = "Restore 380px width & Auto-fit height";
                resetPosBtn.Content = resetLbl;
                resetPosBtn.Click += (_, _) => ResetPositionAndSize();

                var quitLbl = new TextBlock { Text = "Quit App", FontSize = 11.5, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Center };
                quitLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushError");
                var quitBtn = CreateFlatButton(new CornerRadius(7), new Thickness(6, 6, 6, 6));
                quitBtn.Margin = new Thickness(4, 0, 0, 0);
                quitBtn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
                quitBtn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
                quitBtn.Content = quitLbl;
                quitBtn.Click += (_, _) => { PrepareShutdown(); Application.Current?.Shutdown(); };

                utilGrid.Children.Add(resetPosBtn);
                utilGrid.Children.Add(quitBtn);
                _settingsBodyPanel.Children.Add(utilGrid);
            }
            else
            {
                var hostNote = new TextBlock
                {
                    Text = "Window behavior, appearance, hotkeys, and UI size are managed in PopDeck Settings.",
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(2, 2, 2, 4)
                };
                hostNote.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                _settingsBodyPanel.Children.Add(hostNote);
            }
            _settingsBodyPanel.Children.Add(CreateVersionLine());
        }

        /// <summary>Last line of Settings: the version that is running.</summary>
        private static string VersionText => $"TimePulse version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";

        private static TextBlock CreateVersionLine()
        {
            var line = new TextBlock
            {
                Text = VersionText,
                FontSize = 10.5,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            line.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            return line;
        }

        private static string FormatMonitorLabel(string deviceName)
        {
            if (string.IsNullOrWhiteSpace(deviceName)) return "Display 1";
            string upper = deviceName.Trim().ToUpperInvariant();
            int idx = upper.IndexOf("DISPLAY", StringComparison.Ordinal);
            if (idx >= 0)
            {
                string suffix = upper.Substring(idx + "DISPLAY".Length).Trim();
                if (!string.IsNullOrEmpty(suffix)) return $"Display {suffix}";
            }
            return deviceName;
        }

        private Grid CreateSettingsHeader(string title, string titleBrushKey, string? rightTag)
        {
            var hdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tb = new TextBlock
            {
                Text = title,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, titleBrushKey);
            Grid.SetColumn(tb, 0);
            hdr.Children.Add(tb);

            if (!string.IsNullOrEmpty(rightTag))
            {
                var rt = new TextBlock
                {
                    Text = rightTag,
                    FontSize = 10.5,
                    VerticalAlignment = VerticalAlignment.Center
                };
                rt.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                Grid.SetColumn(rt, 1);
                hdr.Children.Add(rt);
            }
            return hdr;
        }

        private Border WrapSettingsCard(UIElement child)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 8, 10, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Child = child
            };
            b.SetResourceReference(Border.BackgroundProperty, "BrushControlBg");
            b.SetResourceReference(Border.BorderBrushProperty, "BrushSectionBorder");
            return b;
        }

        private Border CreateHairline()
        {
            var b = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 2) };
            b.SetResourceReference(Border.BackgroundProperty, "BrushSectionBorder");
            return b;
        }

        private Button CreateSubtleActionButton(string text, string tooltip, Action onClick)
        {
            var btn = CreateFlatButton(new CornerRadius(6), new Thickness(7, 3, 7, 3));
            btn.ToolTip = tooltip;
            btn.SetResourceReference(Control.BackgroundProperty, "BrushSectionBg");
            btn.SetResourceReference(Control.BorderBrushProperty, "BrushSectionBorder");
            var tb = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Medium };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            btn.Content = tb;
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private Button BuildFluentSwitchRow(string label, string? sublabel, bool isOn, Action<bool> onChanged)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var textCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            var mainTb = new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.Medium };
            mainTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            textCol.Children.Add(mainTb);
            if (!string.IsNullOrEmpty(sublabel))
            {
                var subTb = new TextBlock { Text = sublabel, FontSize = 10 };
                subTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
                textCol.Children.Add(subTb);
            }
            Grid.SetColumn(textCol, 0);
            grid.Children.Add(textCol);

            var track = new Border
            {
                Width = 38,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center
            };
            track.SetResourceReference(Border.BackgroundProperty, isOn ? "BrushAccent" : "BrushSwitchTrackOff");
            track.SetResourceReference(Border.BorderBrushProperty, isOn ? "BrushAccent" : "BrushSwitchBorderOff");

            var knob = new Ellipse
            {
                Width = 14,
                Height = 14,
                HorizontalAlignment = isOn ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0)
            };
            knob.SetResourceReference(Shape.FillProperty, isOn ? "BrushAccentFg" : "BrushSwitchKnobOff");
            track.Child = knob;
            Grid.SetColumn(track, 1);
            grid.Children.Add(track);

            var rowBtn = CreateFlatButton(new CornerRadius(6), new Thickness(2, 5, 2, 5));
            rowBtn.Background = Brushes.Transparent;
            rowBtn.BorderBrush = Brushes.Transparent;
            rowBtn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            rowBtn.Content = grid;
            rowBtn.Click += (_, _) => onChanged(!isOn);
            return rowBtn;
        }

        private StackPanel BuildPillChoiceRow(string? label, (string Key, string Label)[] options, string current, Action<string> onSelect)
        {
            var wrap = new StackPanel { Margin = new Thickness(0, string.IsNullOrEmpty(label) ? 2 : 4, 0, 4) };
            if (!string.IsNullOrEmpty(label))
            {
                var lbl = new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeights.Medium, Margin = new Thickness(2, 0, 0, 5) };
                lbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                wrap.Children.Add(lbl);
            }

            var grid = new UniformGrid { Rows = 1, Columns = options.Length };
            for (int i = 0; i < options.Length; i++)
            {
                var opt = options[i];
                bool active = string.Equals(opt.Key, current, StringComparison.OrdinalIgnoreCase);
                string key = opt.Key;
                var b = CreateFlatButton(new CornerRadius(6), new Thickness(4, 4, 4, 4));
                b.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == options.Length - 1 ? 0 : 3, 0);
                b.SetResourceReference(Control.BackgroundProperty, active ? "BrushAccentBg" : "BrushSectionBg");
                b.SetResourceReference(Control.BorderBrushProperty, active ? "BrushAccent" : "BrushSectionBorder");

                var t = new TextBlock
                {
                    Text = opt.Label,
                    FontSize = 10.5,
                    FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                t.SetResourceReference(TextBlock.ForegroundProperty, active ? "BrushAccent" : "BrushTextSecondary");
                b.Content = t;
                b.Click += (_, _) => onSelect(key);
                grid.Children.Add(b);
            }
            wrap.Children.Add(grid);
            return wrap;
        }

        #endregion

        #region Layer 20 Floating Popovers

        private void CloseModal()
        {
            _activeModalKind = null;
            _overlayHost.Children.Clear();
            _overlayScrim.Visibility = Visibility.Collapsed;
        }

        private void ShowModalCard(UIElement content)
        {
            // Dynamically parent _overlayScrim into whichever embedded view is currently visible (SD-04)
            if (_isEmbeddedHost)
            {
                Grid? targetHost = (_embeddedSettingsHost != null && _embeddedSettingsHost.IsVisible)
                    ? _embeddedSettingsHost
                    : _embeddedMainHost;
                if (targetHost != null && !ReferenceEquals(_overlayScrim.Parent, targetHost))
                {
                    if (_overlayScrim.Parent is Panel oldP) oldP.Children.Remove(_overlayScrim);
                    targetHost.Children.Add(_overlayScrim);
                }
            }
            double maxCardH = Math.Max(210, (_mainCard.ActualHeight > 100 ? _mainCard.ActualHeight : 266) - 24);
            var modalScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                PanningMode = PanningMode.VerticalOnly,
                Content = content
            };
            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Child = modalScroll,
                MaxHeight = maxCardH
            };
            card.SetResourceReference(Border.BackgroundProperty, "BrushPopoverBg");
            card.SetResourceReference(Border.BorderBrushProperty, "BrushCardBorder");

            _overlayHost.Children.Clear();
            _overlayHost.Children.Add(card);
            _overlayScrim.Visibility = Visibility.Visible;
        }

        private void OpenZoneModal(int slotIndex)
        {
            _activeModalKind = "zone";
            _editingZoneIndex = slotIndex;
            _zoneDraft = _settings.TimeZones[slotIndex].Clone();
            _zoneSearchQuery = string.Empty;
            _onlineGeoResults.Clear();

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var closeBtn = CreateControlButton("✕", "Close", CloseModal);
            DockPanel.SetDock(closeBtn, Dock.Right);
            hdr.Children.Add(closeBtn);
            var hTitle = new TextBlock { Text = $"Pick City & Zone (Slot {slotIndex + 1})", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            hTitle.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            hdr.Children.Add(hTitle);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            var searchBox = CreateStyledTextBox(_zoneSearchQuery, "Search 60+ offline cities or any city online…");
            searchBox.Margin = new Thickness(0, 0, 0, 6);
            searchBox.TextChanged += (_, _) =>
            {
                _zoneSearchQuery = searchBox.Text;
                RebuildZoneSearchList();
                _geoDebounceTimer.Stop();
                if (_zoneSearchQuery.Trim().Length >= 3) _geoDebounceTimer.Start();
            };
            Grid.SetRow(searchBox, 1);
            root.Children.Add(searchBox);

            var listScroll = new ScrollViewer
            {
                MaxHeight = 110,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _zoneResultsPanel = new StackPanel();
            listScroll.Content = _zoneResultsPanel;
            Grid.SetRow(listScroll, 2);
            root.Children.Add(listScroll);

            var footer = new StackPanel();
            var aliasRow = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var homeCb = new CheckBox
            {
                Content = "Home",
                IsChecked = _zoneDraft.IsHomeReference,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            homeCb.SetResourceReference(Control.ForegroundProperty, "BrushTextPrimary");
            homeCb.Checked += (_, _) => _zoneDraft.IsHomeReference = true;
            homeCb.Unchecked += (_, _) => _zoneDraft.IsHomeReference = false;
            DockPanel.SetDock(homeCb, Dock.Right);
            aliasRow.Children.Add(homeCb);

            _zoneAliasBox = CreateStyledTextBox(_zoneDraft.Alias, "Short label (max 12 chars)");
            _zoneAliasBox.MaxLength = 12;
            _zoneAliasBox.TextChanged += (_, _) => _zoneDraft.Alias = _zoneAliasBox.Text;
            aliasRow.Children.Add(_zoneAliasBox);
            footer.Children.Add(aliasRow);

            var btnRow = new DockPanel();
            var saveBtn = CreateAccentButton("Save City", SaveZoneModal);
            DockPanel.SetDock(saveBtn, Dock.Right);
            btnRow.Children.Add(saveBtn);
            btnRow.Children.Add(BuildInlineSwatchStrip(_zoneDraft.ColorHex, hex => _zoneDraft.ColorHex = hex));
            footer.Children.Add(btnRow);

            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            RebuildZoneSearchList();
            ShowModalCard(root);
            searchBox.Focus();
        }

        private void RebuildZoneSearchList()
        {
            if (_zoneResultsPanel == null || _zoneDraft == null) return;
            _zoneResultsPanel.Children.Clear();

            var combined = new List<CityCatalogEntry>();
            combined.AddRange(WorldClockService.SearchOffline(_zoneSearchQuery, 18));
            foreach (var r in _onlineGeoResults)
            {
                if (!combined.Any(c => string.Equals(c.City, r.City, StringComparison.OrdinalIgnoreCase) &&
                                       string.Equals(c.IanaId, r.IanaId, StringComparison.OrdinalIgnoreCase)))
                {
                    combined.Add(r);
                }
            }

            foreach (var entry in combined)
            {
                var item = entry;
                bool selected = string.Equals(item.IanaId, _zoneDraft.IanaId, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(item.City, _zoneDraft.Alias, StringComparison.OrdinalIgnoreCase);

                var btn = CreateFlatButton(new CornerRadius(7), new Thickness(7, 4, 7, 4));
                btn.Margin = new Thickness(0, 0, 0, 3);
                btn.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                btn.BorderThickness = new Thickness(1);
                btn.SetResourceReference(Control.BackgroundProperty, selected ? "BrushAccentBg" : "BrushControlBg");
                btn.SetResourceReference(Control.BorderBrushProperty, selected ? "BrushAccent" : "BrushControlBorder");

                var dp = new DockPanel();
                var tag = new TextBlock
                {
                    Text = item.IsOnlineResult ? "Online" : item.Code,
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center
                };
                tag.SetResourceReference(TextBlock.ForegroundProperty, item.IsOnlineResult ? "BrushAccent" : "BrushTextSecondary");
                DockPanel.SetDock(tag, Dock.Right);
                dp.Children.Add(tag);

                var mainTb = new TextBlock { Text = $"{item.City} — {item.Region}", FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
                mainTb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                dp.Children.Add(mainTb);

                btn.Content = dp;
                btn.Click += (_, _) =>
                {
                    _zoneDraft.IanaId = item.IanaId;
                    _zoneDraft.WindowsTimeZoneId = item.WindowsTimeZoneId;
                    _zoneDraft.Alias = item.City.Length > 12 ? item.City.Substring(0, 12) : item.City;
                    _zoneDraft.Code = item.Code;
                    _zoneDraft.Latitude = item.Latitude;
                    _zoneDraft.Longitude = item.Longitude;
                    if (_zoneAliasBox != null) _zoneAliasBox.Text = _zoneDraft.Alias;
                    RebuildZoneSearchList();
                };
                _zoneResultsPanel.Children.Add(btn);
            }
        }

        private async Task RunOnlineGeoSearchAsync()
        {
            string q = _zoneSearchQuery.Trim();
            if (q.Length < 3 || _activeModalKind != "zone") return;

            _geoCts?.Cancel();
            _geoCts = new CancellationTokenSource();
            var ct = _geoCts.Token;

            var hits = await _weather.SearchCitiesOnlineAsync(q, ct).ConfigureAwait(false);
            if (ct.IsCancellationRequested) return;

            await Dispatcher.InvokeAsync(() =>
            {
                if (_activeModalKind != "zone" || !string.Equals(_zoneSearchQuery.Trim(), q, StringComparison.OrdinalIgnoreCase))
                    return;
                _onlineGeoResults = hits;
                RebuildZoneSearchList();
            });
        }

        private void SaveZoneModal()
        {
            if (_zoneDraft == null) return;
            string alias = (_zoneDraft.Alias ?? "Zone").Trim();
            if (string.IsNullOrWhiteSpace(alias)) alias = "Zone";
            if (alias.Length > 12) alias = alias.Substring(0, 12);
            _zoneDraft.Alias = alias;

            if (_zoneDraft.IsHomeReference)
            {
                foreach (var z in _settings.TimeZones) z.IsHomeReference = false;
            }
            _settings.TimeZones[_editingZoneIndex] = _zoneDraft;
            if (!_settings.TimeZones.Any(z => z.IsHomeReference))
                _settings.TimeZones[0].IsHomeReference = true;

            SettingsManager.Save(_settings);
            CloseModal();
            RebuildZoneCards();
            if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
            ShowToast($"Slot {_editingZoneIndex + 1} set to {alias}", null, 2200);
            if (_settings.ShowWeather) _ = RefreshWeatherAsync(manual: false);
        }

        private void OpenPresetModal(TimerPreset? existing)
        {
            _activeModalKind = "preset";
            _presetIsNew = existing == null;
            _presetDraft = existing != null
                ? existing.Clone()
                : new TimerPreset
                {
                    Id = "preset-" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    Name = "15m Sprint",
                    DurationSeconds = 15 * 60,
                    BreakSeconds = 0,
                    Cycles = 1,
                    Sound = _settings.DefaultSound,
                    ColorHex = "#60CDFF"
                };
            _presetPomodoroEnabled = _presetDraft.BreakSeconds > 0;

            var stack = new StackPanel();

            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var closeBtn = CreateControlButton("✕", "Close", CloseModal);
            DockPanel.SetDock(closeBtn, Dock.Right);
            hdr.Children.Add(closeBtn);
            var hTitle = new TextBlock { Text = _presetIsNew ? "New Timer Preset" : "Edit Timer Preset", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            hTitle.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            hdr.Children.Add(hTitle);
            stack.Children.Add(hdr);

            var nameBox = CreateStyledTextBox(_presetDraft.Name, "Preset name (e.g., 15m Sprint)");
            nameBox.MaxLength = 20;
            nameBox.Margin = new Thickness(0, 0, 0, 6);
            nameBox.TextChanged += (_, _) => _presetDraft.Name = nameBox.Text;
            stack.Children.Add(nameBox);

            // Quick duration chips (including 1m for instant short-timer testing!)
            var minsBox = CreateStyledTextBox((_presetDraft.DurationSeconds / 60).ToString(CultureInfo.InvariantCulture), "Min");
            var secsBox = CreateStyledTextBox((_presetDraft.DurationSeconds % 60).ToString(CultureInfo.InvariantCulture), "Sec");

            var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            foreach (int m in new[] { 1, 5, 10, 15, 25, 45, 60 })
            {
                int mins = m;
                var qBtn = CreateControlButton($"{mins}m", $"Set {mins} minutes", () =>
                {
                    minsBox.Text = mins.ToString(CultureInfo.InvariantCulture);
                    secsBox.Text = "0";
                    if (_presetIsNew)
                    {
                        string tag = mins <= 1 ? "Quick" : mins <= 5 ? "Break" : mins <= 15 ? "Sprint" : mins <= 30 ? "Focus" : "Deep";
                        nameBox.Text = $"{mins}m {tag}";
                    }
                });
                qBtn.Margin = new Thickness(0, 0, 4, 4);
                quickRow.Children.Add(qBtn);
            }
            stack.Children.Add(quickRow);

            var numGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            numGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            numGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            numGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var minPanel = new DockPanel();
            var mLbl = new TextBlock { Text = "Min ", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            mLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            DockPanel.SetDock(mLbl, Dock.Left);
            minPanel.Children.Add(mLbl);
            minPanel.Children.Add(minsBox);
            Grid.SetColumn(minPanel, 0);
            numGrid.Children.Add(minPanel);

            var secPanel = new DockPanel();
            var sLbl = new TextBlock { Text = "Sec ", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            sLbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextSecondary");
            DockPanel.SetDock(sLbl, Dock.Left);
            secPanel.Children.Add(sLbl);
            secPanel.Children.Add(secsBox);
            Grid.SetColumn(secPanel, 2);
            numGrid.Children.Add(secPanel);
            stack.Children.Add(numGrid);

            int pomBreakSec = _presetDraft.BreakSeconds > 0 ? _presetDraft.BreakSeconds : 5 * 60;
            int pomCycles = _presetDraft.BreakSeconds > 0 ? Math.Clamp(_presetDraft.Cycles, 2, 8) : 4;

            var pomCb = new CheckBox
            {
                Content = $"Pomodoro Break ({pomBreakSec / 60}m break · {pomCycles}× cycles)",
                IsChecked = _presetPomodoroEnabled,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 6)
            };
            pomCb.SetResourceReference(Control.ForegroundProperty, "BrushTextPrimary");

            var pomConfigRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(18, 0, 0, 8),
                Visibility = _presetPomodoroEnabled ? Visibility.Visible : Visibility.Collapsed
            };
            void RebuildPomConfigRow()
            {
                pomCb.Content = $"Pomodoro Break ({pomBreakSec / 60}m break · {pomCycles}× cycles)";
                pomConfigRow.Visibility = _presetPomodoroEnabled ? Visibility.Visible : Visibility.Collapsed;
                pomConfigRow.Children.Clear();
                foreach (var (bMin, cyc) in new[] { (5, 4), (10, 2), (5, 2), (10, 4) })
                {
                    int bm = bMin, cy = cyc;
                    bool active = pomBreakSec == bm * 60 && pomCycles == cy;
                    var chip = CreateFlatButton(new CornerRadius(6), new Thickness(6, 2, 6, 2));
                    chip.Margin = new Thickness(0, 0, 4, 0);
                    chip.SetResourceReference(Control.BackgroundProperty, active ? "BrushAccentBg" : "BrushSectionBg");
                    chip.SetResourceReference(Control.BorderBrushProperty, active ? "BrushAccent" : "BrushSectionBorder");
                    var lbl = new TextBlock { Text = $"{bm}m · {cy}×", FontSize = 10, FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal };
                    lbl.SetResourceReference(TextBlock.ForegroundProperty, active ? "BrushAccent" : "BrushTextSecondary");
                    chip.Content = lbl;
                    chip.Click += (_, _) => { pomBreakSec = bm * 60; pomCycles = cy; RebuildPomConfigRow(); };
                    pomConfigRow.Children.Add(chip);
                }
            }
            RebuildPomConfigRow();

            pomCb.Checked += (_, _) => { _presetPomodoroEnabled = true; RebuildPomConfigRow(); };
            pomCb.Unchecked += (_, _) => { _presetPomodoroEnabled = false; RebuildPomConfigRow(); };
            stack.Children.Add(pomCb);
            stack.Children.Add(pomConfigRow);

            var foot = new DockPanel();
            var actBtns = new StackPanel { Orientation = Orientation.Horizontal };
            void CommitPreset(bool andStart)
            {
                int mVal = int.TryParse(minsBox.Text, out int pm) ? Math.Clamp(pm, 0, 180) : 0;
                int sVal = int.TryParse(secsBox.Text, out int ps) ? Math.Clamp(ps, 0, 59) : 0;
                int total = Math.Max(10, mVal * 60 + sVal);
                _presetDraft.DurationSeconds = total;
                _presetDraft.BreakSeconds = _presetPomodoroEnabled ? pomBreakSec : 0;
                _presetDraft.Cycles = _presetPomodoroEnabled ? pomCycles : 1;
                string cleanName = (_presetDraft.Name ?? "").Trim();
                if (string.IsNullOrWhiteSpace(cleanName)) cleanName = $"{Math.Max(1, total / 60)}m Timer";
                _presetDraft.Name = cleanName.Length > 20 ? cleanName.Substring(0, 20) : cleanName;

                int existingIdx = _settings.TimerPresets.FindIndex(x => x.Id == _presetDraft.Id);
                if (existingIdx >= 0) _settings.TimerPresets[existingIdx] = _presetDraft;
                else _settings.TimerPresets.Add(_presetDraft);

                SettingsManager.Save(_settings);
                CloseModal();
                if (andStart) QuickStartPreset(_presetDraft);
                else
                {
                    RebuildPresetChips();
                    if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
                    ShowToast($"Saved preset \"{_presetDraft.Name}\"", null, 2200);
                }
            }

            var saveOnly = CreateControlButton("Save", "Save preset", () => CommitPreset(false));
            saveOnly.Margin = new Thickness(0, 0, 5, 0);
            var saveStart = CreateAccentButton("Save & Start", () => CommitPreset(true));
            actBtns.Children.Add(saveOnly);
            actBtns.Children.Add(saveStart);
            DockPanel.SetDock(actBtns, Dock.Right);
            foot.Children.Add(actBtns);
            foot.Children.Add(BuildInlineSwatchStrip(_presetDraft.ColorHex, hex => _presetDraft.ColorHex = hex));
            stack.Children.Add(foot);

            ShowModalCard(stack);
            nameBox.Focus();
        }

        private void OpenColorModal(string target, string id)
        {
            _activeModalKind = "color";
            var stack = new StackPanel();
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            var closeBtn = CreateControlButton("✕", "Close", CloseModal);
            DockPanel.SetDock(closeBtn, Dock.Right);
            hdr.Children.Add(closeBtn);
            var title = new TextBlock { Text = "Choose Accent Dot", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            hdr.Children.Add(title);
            stack.Children.Add(hdr);

            var grid = new UniformGrid { Columns = 4, Rows = 2 };
            foreach (var sw in ThemePalette.Swatches)
            {
                string hex = sw.Hex;
                var b = CreateFlatButton(new CornerRadius(7), new Thickness(6, 5, 6, 5));
                b.Margin = new Thickness(2);
                b.BorderThickness = new Thickness(1);
                b.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
                b.SetResourceReference(Control.BorderBrushProperty, "BrushControlBorder");

                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                sp.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = ThemePalette.BrushFromHex(hex), Margin = new Thickness(0, 0, 5, 0) });
                var lbl = new TextBlock { Text = sw.Name, FontSize = 11 };
                lbl.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
                sp.Children.Add(lbl);
                b.Content = sp;
                b.Click += (_, _) =>
                {
                    if (target == "zone")
                    {
                        var z = _settings.TimeZones.FirstOrDefault(x => x.Id == id);
                        if (z != null) z.ColorHex = hex;
                    }
                    else
                    {
                        var p = _settings.TimerPresets.FirstOrDefault(x => x.Id == id);
                        if (p != null) p.ColorHex = hex;
                    }
                    SettingsManager.Save(_settings);
                    CloseModal();
                    RebuildZoneCards();
                    RebuildPresetChips();
                    if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
                };
                grid.Children.Add(b);
            }
            stack.Children.Add(grid);
            ShowModalCard(stack);
        }

        private StackPanel BuildInlineSwatchStrip(string selectedHex, Action<string> onPick)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var dots = new List<(string Hex, Border Ring)>();
            foreach (var sw in ThemePalette.Swatches)
            {
                string hex = sw.Hex;
                var ring = new Border
                {
                    Width = 16,
                    Height = 16,
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(0, 0, 3, 0),
                    BorderThickness = new Thickness(string.Equals(hex, selectedHex, StringComparison.OrdinalIgnoreCase) ? 2 : 0),
                    Cursor = Cursors.Hand,
                    ToolTip = sw.Name,
                    Child = new Ellipse { Width = 11, Height = 11, Fill = ThemePalette.BrushFromHex(hex) }
                };
                ring.SetResourceReference(Border.BorderBrushProperty, "BrushTextPrimary");
                ring.MouseLeftButtonUp += (_, _) =>
                {
                    onPick(hex);
                    foreach (var d in dots)
                        d.Ring.BorderThickness = new Thickness(string.Equals(d.Hex, hex, StringComparison.OrdinalIgnoreCase) ? 2 : 0);
                };
                dots.Add((hex, ring));
                sp.Children.Add(ring);
            }
            return sp;
        }

        #endregion

        #region Floating Non-Resizing Toast

        private void ShowToast(string message, (string Label, bool Primary, Action OnClick)[]? actions, int durationMs)
        {
            if (_isEmbeddedHost && EmbeddedToastRequested != null)
            {
                string? actLabel = actions != null && actions.Length > 0 ? actions[0].Label : null;
                Action? actCb = actions != null && actions.Length > 0 ? actions[0].OnClick : null;
                EmbeddedToastRequested.Invoke(message, actLabel, actCb, durationMs);
                return;
            }
            _toastMsgText.Text = message;
            _toastActionsPanel.Children.Clear();
            if (actions != null)
            {
                foreach (var act in actions)
                {
                    var cb = act.OnClick;
                    var b = act.Primary
                        ? CreateAccentButton(act.Label, cb)
                        : CreateControlButton(act.Label, act.Label, cb);
                    b.Margin = new Thickness(4, 0, 0, 0);
                    _toastActionsPanel.Children.Add(b);
                }
            }
            _toastBorder.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Interval = TimeSpan.FromMilliseconds(durationMs);
            _toastTimer.Start();
        }

        private void HideToast()
        {
            _toastTimer.Stop();
            _toastBorder.Visibility = Visibility.Collapsed;
        }

        #endregion

        #region Multi-Monitor Positioning, Scaling & Free 2-Axis Thumb Resizing

        private void AttachResizeThumbs(Grid layerGrid)
        {
            Thumb MakeThumb(ResizeEdge edges, Cursor cursor, HorizontalAlignment ha, VerticalAlignment va, double w, double h, Thickness margin)
            {
                var t = new Thumb
                {
                    Width = w,
                    Height = h,
                    HorizontalAlignment = ha,
                    VerticalAlignment = va,
                    Margin = margin,
                    Cursor = cursor,
                    Opacity = 0.01
                };
                t.DragStarted += (_, _) => BeginResize(edges);
                t.DragDelta += (_, _) => ContinueResize();
                t.DragCompleted += (_, _) => EndResize();
                if ((edges & ResizeEdge.Bottom) != 0)
                {
                    t.MouseDoubleClick += (_, _) =>
                    {
                        _settings.CustomHeightDip = null;
                        if (_settingsOpen)
                        {
                            double maxH = GetMaxLogicalCardHeightDip();
                            _mainCard.Height = Math.Clamp(_lockedMainHeightDip, MinCardHeightDip, maxH);
                            _mainScroll.Height = double.NaN;
                            _mainScroll.MaxHeight = double.PositiveInfinity;
                        }
                        else
                        {
                            _mainCard.Height = double.NaN;
                            ApplyMonitorConstraints();
                        }
                        SettingsManager.Save(_settings);
                        ShowToast("Height reset to Auto-fit", null, 2000);
                    };
                }
                Panel.SetZIndex(t, 40);
                return t;
            }

            // 4 Edges (7 DIP, inset 12 DIP from corners)
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Left, Cursors.SizeWE, HorizontalAlignment.Left, VerticalAlignment.Stretch, 7, double.NaN, new Thickness(0, 12, 0, 12)));
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Right, Cursors.SizeWE, HorizontalAlignment.Right, VerticalAlignment.Stretch, 7, double.NaN, new Thickness(0, 12, 0, 12)));
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Top, Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Top, double.NaN, 7, new Thickness(12, 0, 12, 0)));
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Bottom, Cursors.SizeNS, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, double.NaN, 7, new Thickness(12, 0, 12, 0)));

            // 4 Corners (12x12 DIP)
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Left | ResizeEdge.Top, Cursors.SizeNWSE, HorizontalAlignment.Left, VerticalAlignment.Top, 12, 12, new Thickness(0)));
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Right | ResizeEdge.Top, Cursors.SizeNESW, HorizontalAlignment.Right, VerticalAlignment.Top, 12, 12, new Thickness(0)));
            layerGrid.Children.Add(MakeThumb(ResizeEdge.Left | ResizeEdge.Bottom, Cursors.SizeNESW, HorizontalAlignment.Left, VerticalAlignment.Bottom, 12, 12, new Thickness(0)));
            var se = MakeThumb(ResizeEdge.Right | ResizeEdge.Bottom, Cursors.SizeNWSE, HorizontalAlignment.Right, VerticalAlignment.Bottom, 12, 12, new Thickness(0));
            layerGrid.Children.Add(se);

            // Subtle 10x10 two-stroke bottom-right grip visual cue
            _resizeGripVisual = new Path
            {
                Data = Geometry.Parse("M2,10 L10,2 M6,10 L10,6"),
                Width = 10,
                Height = 10,
                StrokeThickness = 1.3,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 4, 4),
                IsHitTestVisible = false,
                Opacity = 0.45
            };
            _resizeGripVisual.SetResourceReference(Shape.StrokeProperty, "BrushTextSecondary");
            Panel.SetZIndex(_resizeGripVisual, 39);
            layerGrid.Children.Add(_resizeGripVisual);
        }

        private void BeginResize(ResizeEdge edges)
        {
            if (_hwnd == IntPtr.Zero) return;
            GetCursorPos(out var cur);
            GetWindowRect(_hwnd, out var rect);
            var mon = GetMonitorInfoForWindow();
            var dpi = VisualTreeHelper.GetDpi(this);

            _isResizing = true;
            _activeResize = new ResizeDragSession
            {
                Edges = edges,
                StartCursorPx = cur,
                StartRectPx = rect,
                WorkAreaPx = mon.rcWork,
                StartWidthDip = _mainCard.ActualWidth > 0 ? _mainCard.ActualWidth : _settings.WidthDip,
                StartHeightDip = _mainCard.ActualHeight > 0 ? _mainCard.ActualHeight : 266.0,
                DpiScaleX = dpi.DpiScaleX,
                DpiScaleY = dpi.DpiScaleY,
                UiScale = _currentScalePercent / 100.0
            };
        }

        private void ContinueResize()
        {
            if (_activeResize == null || _hwnd == IntPtr.Zero) return;
            GetCursorPos(out var cur);
            var s = _activeResize;
            double dxDip = (cur.X - s.StartCursorPx.X) / (s.DpiScaleX * s.UiScale);
            double dyDip = (cur.Y - s.StartCursorPx.Y) / (s.DpiScaleY * s.UiScale);

            double workW = (s.WorkAreaPx.Right - s.WorkAreaPx.Left) / s.DpiScaleX;
            double workH = (s.WorkAreaPx.Bottom - s.WorkAreaPx.Top) / s.DpiScaleY;
            double maxW = Math.Min(MaxCardWidthDip, Math.Max(MinCardWidthDip, (workW - 24) / s.UiScale));
            double maxH = Math.Max(MinCardHeightDip, (workH - 24) / s.UiScale);

            double newW = s.StartWidthDip;
            double newH = s.StartHeightDip;
            int newLeftPx = s.StartRectPx.Left;
            int newTopPx = s.StartRectPx.Top;

            if ((s.Edges & ResizeEdge.Right) != 0)
                newW = Math.Clamp(s.StartWidthDip + dxDip, MinCardWidthDip, maxW);
            if ((s.Edges & ResizeEdge.Left) != 0)
            {
                newW = Math.Clamp(s.StartWidthDip - dxDip, MinCardWidthDip, maxW);
                newLeftPx = s.StartRectPx.Left + (int)Math.Round((s.StartWidthDip - newW) * s.UiScale * s.DpiScaleX);
            }
            if ((s.Edges & ResizeEdge.Bottom) != 0)
                newH = Math.Clamp(s.StartHeightDip + dyDip, MinCardHeightDip, maxH);
            if ((s.Edges & ResizeEdge.Top) != 0)
            {
                newH = Math.Clamp(s.StartHeightDip - dyDip, MinCardHeightDip, maxH);
                newTopPx = s.StartRectPx.Top + (int)Math.Round((s.StartHeightDip - newH) * s.UiScale * s.DpiScaleY);
            }

            _mainCard.Width = Math.Round(newW);
            if ((s.Edges & (ResizeEdge.Top | ResizeEdge.Bottom)) != 0)
            {
                _mainScroll.Height = double.NaN;
                _mainScroll.MaxHeight = double.PositiveInfinity;
                _mainCard.Height = Math.Round(newH);
            }

            if ((s.Edges & (ResizeEdge.Left | ResizeEdge.Top)) != 0)
                SetWindowPos(_hwnd, IntPtr.Zero, newLeftPx, newTopPx, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        private void EndResize()
        {
            if (_activeResize == null) return;
            var edges = _activeResize.Edges;
            _activeResize = null;
            _isResizing = false;

            _settings.WidthDip = Math.Clamp(_mainCard.Width, MinCardWidthDip, MaxCardWidthDip);
            if ((edges & (ResizeEdge.Top | ResizeEdge.Bottom)) != 0 && !double.IsNaN(_mainCard.Height))
            {
                double maxH = GetMaxLogicalCardHeightDip();
                _settings.CustomHeightDip = Math.Clamp(_mainCard.Height, MinCardHeightDip, Math.Min(900.0, maxH));
                _mainCard.Height = _settings.CustomHeightDip.Value;
                _lockedMainHeightDip = _settings.CustomHeightDip.Value;
            }
            ClampToActiveMonitorWorkArea();
            SavePhysicalPosition();
            SettingsManager.Save(_settings);
        }

        private double GetMaxLogicalCardHeightDip()
        {
            double safeScale = Math.Max(0.85, _currentScalePercent / 100.0);
            double workH = SystemParameters.WorkArea.Height;
            if (_hwnd != IntPtr.Zero)
            {
                var mon = GetMonitorInfoForWindow();
                var dpi = VisualTreeHelper.GetDpi(this);
                double dpiY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
                double monWorkH = (mon.rcWork.Bottom - mon.rcWork.Top) / dpiY;
                if (monWorkH > 100) workH = monWorkH;
            }
            return Math.Max(MinCardHeightDip, (workH - 28.0) / safeScale);
        }

        private void ApplyMonitorConstraints()
        {
            if (_mainCard == null || _mainScroll == null) return;
            double maxCardH = GetMaxLogicalCardHeightDip();
            _mainCard.MaxHeight = maxCardH;

            if (_settingsOpen)
            {
                double targetH = _settings.CustomHeightDip.HasValue
                    ? Math.Clamp(_settings.CustomHeightDip.Value, MinCardHeightDip, maxCardH)
                    : Math.Clamp(_lockedMainHeightDip, MinCardHeightDip, maxCardH);
                _mainCard.Height = targetH;
                _mainScroll.Height = double.NaN;
                _mainScroll.MaxHeight = double.PositiveInfinity;
            }
            else if (_settings.CustomHeightDip.HasValue)
            {
                _mainCard.Height = Math.Clamp(_settings.CustomHeightDip.Value, MinCardHeightDip, maxCardH);
                _mainScroll.Height = double.NaN;
                _mainScroll.MaxHeight = double.PositiveInfinity;
            }
            else
            {
                _mainCard.Height = double.NaN;
                _mainScroll.Height = double.NaN;
                _mainScroll.MaxHeight = Math.Clamp(maxCardH - 64.0, 160.0, 680.0);
            }
        }

        private void RestorePositionAndMonitorScale()
        {
            if (_hwnd == IntPtr.Zero) return;
            _savePosTimer.Stop();
            _isRestoringPosition = true;
            try
            {
                _mainCard.Width = _settings.WidthDip;
                if (!_settingsOpen)
                    _mainCard.Height = _settings.CustomHeightDip ?? double.NaN;

                if (_settings.HasPixelPosition)
                {
                    int targetX = _settings.LeftPx;
                    int targetY = _settings.TopPx;
                    SetWindowPos(_hwnd, IntPtr.Zero, targetX, targetY, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
                    UpdateMonitorScaleForCurrentWindow();
                    ApplyMonitorConstraints();
                    UpdateLayout();
                    SetWindowPos(_hwnd, IntPtr.Zero, targetX, targetY, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
                    ClampToActiveMonitorWorkArea();
                }
                else if (_settings.HasPosition && !double.IsNaN(_settings.Left) && !double.IsNaN(_settings.Top))
                {
                    Left = _settings.Left;
                    Top = _settings.Top;
                    UpdateMonitorScaleForCurrentWindow();
                    ApplyMonitorConstraints();
                    UpdateLayout();
                    ClampToActiveMonitorWorkArea();
                }
                else
                {
                    UpdateMonitorScaleForCurrentWindow();
                    ApplyMonitorConstraints();
                    UpdateLayout();
                    var mon = GetMonitorInfoForWindow();
                    GetWindowRect(_hwnd, out var r);
                    int w = r.Right - r.Left;
                    int x = mon.rcWork.Right - w - 16;
                    int y = mon.rcWork.Top + 16;
                    SetWindowPos(_hwnd, IntPtr.Zero, x, y, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
                    ClampToActiveMonitorWorkArea();
                }
            }
            finally
            {
                _isRestoringPosition = false;
            }
        }

        private void UpdateMonitorScaleForCurrentWindow()
        {
            if (_hwnd == IntPtr.Zero) return;
            var mon = GetMonitorInfoForWindow();
            string key = string.IsNullOrWhiteSpace(mon.szDevice) ? @"\\.\DISPLAY1" : mon.szDevice;
            _activeMonitorKey = key;

            int pct = _settings.MonitorScalePercent.TryGetValue(key, out int saved) ? Math.Clamp(saved, 85, 160) : 100;
            if (_currentScalePercent != pct)
            {
                _currentScalePercent = pct;
                _uiScale.ScaleX = pct / 100.0;
                _uiScale.ScaleY = pct / 100.0;
            }
            ApplyMonitorConstraints();
        }

        private void AdjustMonitorScale(int delta) => SetMonitorScale(_currentScalePercent + delta);

        private void SetMonitorScale(int pct)
        {
            int clamped = Math.Clamp(pct, 85, 160);
            _currentScalePercent = clamped;
            _uiScale.ScaleX = clamped / 100.0;
            _uiScale.ScaleY = clamped / 100.0;
            _settings.MonitorScalePercent[_activeMonitorKey] = clamped;
            SettingsManager.Save(_settings);
            ApplyMonitorConstraints();
            ClampToActiveMonitorWorkArea();
            if (_settingsOpen || _isEmbeddedHost) RebuildSettingsBody();
            ShowToast($"UI Size: {clamped}%", null, 1600);
        }

        private void ResetPositionAndSize()
        {
            _settings.WidthDip = 380.0;
            _settings.CustomHeightDip = null;
            _settings.HasPixelPosition = false;
            _settings.HasPosition = false;
            _settings.MonitorScalePercent[_activeMonitorKey] = 100;
            _currentScalePercent = 100;
            _uiScale.ScaleX = 1.0;
            _uiScale.ScaleY = 1.0;
            if (_settingsOpen) ToggleSettings();
            _mainCard.Width = 380.0;
            _mainCard.Height = double.NaN;
            ApplyMonitorConstraints();
            SettingsManager.Save(_settings);
            RestorePositionAndMonitorScale();
            ShowToast("Position & Size reset (380 × Auto-fit)", null, 2200);
        }

        private void ClampToActiveMonitorWorkArea()
        {
            if (_hwnd == IntPtr.Zero || _isMovingWindow) return;
            var mon = GetMonitorInfoForWindow();
            GetWindowRect(_hwnd, out var r);
            int w = r.Right - r.Left;
            int h = r.Bottom - r.Top;
            int minX = mon.rcWork.Left;
            int maxX = Math.Max(minX, mon.rcWork.Right - w);
            int minY = mon.rcWork.Top;
            int maxY = Math.Max(minY, mon.rcWork.Bottom - h);
            int nx = Math.Clamp(r.Left, minX, maxX);
            int ny = Math.Clamp(r.Top, minY, maxY);
            if (nx != r.Left || ny != r.Top)
                SetWindowPos(_hwnd, IntPtr.Zero, nx, ny, 0, 0, SwpNoSize | SwpNoZOrder | SwpNoActivate);
        }

        private void SavePhysicalPosition()
        {
            if (_hwnd == IntPtr.Zero || _isRestoringPosition || _isResizing || !IsVisible || WindowState == WindowState.Minimized)
                return;

            bool updated = false;
            if (GetWindowRect(_hwnd, out var r) &&
                r.Left > -30000 && r.Top > -30000 &&
                (r.Right - r.Left) > 50 && (r.Bottom - r.Top) > 50)
            {
                _settings.LeftPx = r.Left;
                _settings.TopPx = r.Top;
                _settings.HasPixelPosition = true;
                updated = true;
            }
            if (!double.IsNaN(Left) && !double.IsNaN(Top))
            {
                _settings.Left = Left;
                _settings.Top = Top;
                _settings.HasPosition = true;
                updated = true;
            }
            if (updated)
                SettingsManager.Save(_settings);
        }

        private MONITORINFOEX GetMonitorInfoForWindow()
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            IntPtr hMon = MonitorFromWindow(_hwnd, MonitorDefaultToNearest);
            GetMonitorInfo(hMon, ref info);
            return info;
        }

        #endregion

        #region Fluent UI Helpers

        private (Button Btn, Path Icon) CreateHeaderIconButton(string geoPath, string tooltip, Action onClick)
        {
            var btn = CreateFlatButton(new CornerRadius(8), new Thickness(0));
            btn.Width = 32;
            btn.Height = 32;
            btn.BorderThickness = new Thickness(1);
            btn.ToolTip = tooltip;
            var icon = MakeVectorIcon(geoPath, 14, 1.45);
            icon.SetResourceReference(Shape.StrokeProperty, "BrushTextSecondary");
            btn.Content = icon;
            btn.Click += (_, _) => onClick();
            return (btn, icon);
        }

        private static Path MakeVectorIcon(string geometry, double sizeDip, double strokeThickness)
        {
            var path = new Path
            {
                Data = Geometry.Parse(geometry),
                Width = sizeDip,
                Height = sizeDip,
                Stretch = Stretch.Uniform,
                StrokeThickness = strokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            return path;
        }

        private Button CreateFlatButton(CornerRadius radius, Thickness padding)
        {
            string cr = radius.TopLeft.ToString(CultureInfo.InvariantCulture);
            string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>" +
                "<Border x:Name='bd' CornerRadius='" + cr + "' Background='{TemplateBinding Background}' " +
                "BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' SnapsToDevicePixels='True'>" +
                "  <Grid>" +
                "    <Border x:Name='ov' CornerRadius='" + cr + "' Background='Transparent' IsHitTestVisible='False'/>" +
                "    <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>" +
                "  </Grid>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "  <Trigger Property='IsMouseOver' Value='True'>" +
                "    <Setter TargetName='ov' Property='Background' Value='{DynamicResource BrushHoverOverlay}'/>" +
                "  </Trigger>" +
                "  <Trigger Property='IsPressed' Value='True'>" +
                "    <Setter TargetName='ov' Property='Background' Value='{DynamicResource BrushPressOverlay}'/>" +
                "  </Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>";

            return new Button
            {
                Padding = padding,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                FocusVisualStyle = KeyboardFocusStyle,
                Template = (ControlTemplate)XamlReader.Parse(xaml)
            };
        }

        private static Style CreateKeyboardFocusStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Control'>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate>" +
                "        <Rectangle Margin='-2' RadiusX='8' RadiusY='8' StrokeThickness='1.5' Stroke='{DynamicResource BrushFocusRing}' SnapsToDevicePixels='True'/>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }

        private void ApplyScrollBarResources()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "  <Setter Property='Width' Value='8'/>" +
                "  <Setter Property='MinWidth' Value='8'/>" +
                "  <Setter Property='Background' Value='Transparent'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Grid Background='Transparent' Margin='2,2,0,2'>" +
                "          <Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>" +
                "            </Track.IncreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb Focusable='False'>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Border x:Name='ThumbBd' Background='{DynamicResource BrushScrollThumb}' CornerRadius='3' Margin='1,0'/>" +
                "                    <ControlTemplate.Triggers>" +
                "                      <Trigger Property='IsMouseOver' Value='True'>" +
                "                        <Setter TargetName='ThumbBd' Property='Background' Value='{DynamicResource BrushScrollThumbHover}'/>" +
                "                      </Trigger>" +
                "                      <Trigger Property='IsDragging' Value='True'>" +
                "                        <Setter TargetName='ThumbBd' Property='Background' Value='{DynamicResource BrushScrollThumbDrag}'/>" +
                "                      </Trigger>" +
                "                    </ControlTemplate.Triggers>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            Resources[typeof(ScrollBar)] = (Style)XamlReader.Parse(xaml);
        }

        private Button CreateControlButton(string text, string tooltip, Action onClick)
        {
            var btn = CreateFlatButton(new CornerRadius(7), new Thickness(8, 4, 8, 4));
            btn.ToolTip = tooltip;
            btn.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
            btn.SetResourceReference(Control.BorderBrushProperty, "BrushControlBorder");
            var tb = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.Medium };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "BrushTextPrimary");
            btn.Content = tb;
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private Button CreateAccentButton(string text, Action onClick)
        {
            var btn = CreateFlatButton(new CornerRadius(7), new Thickness(10, 4, 10, 4));
            btn.SetResourceReference(Control.BackgroundProperty, "BrushAccent");
            btn.SetResourceReference(Control.BorderBrushProperty, "BrushAccent");
            var tb = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "BrushAccentFg");
            btn.Content = tb;
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private Button CreateColorDotButton(string hex, Action onClick)
        {
            var btn = CreateFlatButton(new CornerRadius(7), new Thickness(0));
            btn.Width = 14;
            btn.Height = 14;
            btn.ToolTip = "Pick accent color";
            btn.Background = ThemePalette.BrushFromHex(hex);
            btn.SetResourceReference(Control.BorderBrushProperty, "BrushCardBorder");
            btn.Click += (_, _) => onClick();
            return btn;
        }

        private TextBox CreateStyledTextBox(string initialText, string placeholder)
        {
            const string xaml =
                "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'>" +
                "  <Border x:Name='bd' CornerRadius='6' Background='{TemplateBinding Background}' " +
                "          BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' SnapsToDevicePixels='True'>" +
                "    <Grid Margin='{TemplateBinding Padding}'>" +
                "      <ScrollViewer x:Name='PART_ContentHost' Margin='0' VerticalAlignment='Center'/>" +
                "      <TextBlock x:Name='ph' Text='{TemplateBinding Tag}' Foreground='{DynamicResource BrushTextSecondary}' " +
                "                 Opacity='0.65' IsHitTestVisible='False' VerticalAlignment='Center' " +
                "                 TextTrimming='CharacterEllipsis' Margin='2,0,0,0' Visibility='Collapsed'/>" +
                "    </Grid>" +
                "  </Border>" +
                "  <ControlTemplate.Triggers>" +
                "    <Trigger Property='Text' Value=''>" +
                "      <Setter TargetName='ph' Property='Visibility' Value='Visible'/>" +
                "    </Trigger>" +
                "    <Trigger Property='IsKeyboardFocused' Value='True'>" +
                "      <Setter TargetName='bd' Property='BorderBrush' Value='{DynamicResource BrushAccent}'/>" +
                "    </Trigger>" +
                "  </ControlTemplate.Triggers>" +
                "</ControlTemplate>";

            var tb = new TextBox
            {
                Text = initialText ?? string.Empty,
                Tag = placeholder ?? string.Empty,
                FontSize = 11.5,
                Padding = new Thickness(7, 4, 7, 4),
                BorderThickness = new Thickness(1),
                ToolTip = placeholder,
                Template = (ControlTemplate)XamlReader.Parse(xaml)
            };
            tb.SetResourceReference(Control.BackgroundProperty, "BrushControlBg");
            tb.SetResourceReference(Control.ForegroundProperty, "BrushTextPrimary");
            tb.SetResourceReference(Control.BorderBrushProperty, "BrushControlBorder");
            tb.SetResourceReference(TextBoxBase.CaretBrushProperty, "BrushAccent");
            return tb;
        }

        private static T? FindVisualChild<T>(DependencyObject parent, Func<T, bool>? predicate = null) where T : FrameworkElement
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T typed && (predicate == null || predicate(typed)))
                    return typed;
                var nested = FindVisualChild(child, predicate);
                if (nested != null) return nested;
            }
            return null;
        }

        internal static (int Failures, string Report) RunWpfLayoutSelfTest()
        {
            var sb = new System.Text.StringBuilder();
            int failures = 0;

            void Check(bool cond, string name)
            {
                sb.AppendLine($"{(cond ? "PASS" : "FAIL")} - {name}");
                if (!cond) failures++;
            }

            MainWindow? win = null;
            try
            {
                win = new MainWindow(isSelfTest: true)
                {
                    ShowActivated = false,
                    Opacity = 0.01,
                    Topmost = false,
                    Left = -10000,
                    Top = -10000
                };
                win.Show();
                win.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                win.UpdateLayout();

                double mainCardH = win._mainCard.ActualHeight;
                double mainWinH = win.ActualHeight;
                Check(mainCardH >= MinCardHeightDip && mainCardH <= 360.0,
                    $"Main card auto-fit height is compact ({mainCardH:F1} DIP, win={mainWinH:F1} DIP)");

                // Open Settings
                win.ToggleSettings();
                win.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);
                win.UpdateLayout();

                Check(win._settingsBodyPanel.Children.OfType<TextBlock>().LastOrDefault()?.Text == VersionText, $"Settings ends with the version ({VersionText})");
                double settingsCardH = win._mainCard.ActualHeight;
                double settingsWinH = win.ActualHeight;
                double extentH = win._mainScroll.ExtentHeight;
                double viewportH = win._mainScroll.ViewportHeight;
                double scrollableH = win._mainScroll.ScrollableHeight;
                var computedVis = win._mainScroll.ComputedVerticalScrollBarVisibility;

                Check(Math.Abs(settingsCardH - mainCardH) <= 1.5 && Math.Abs(settingsWinH - mainWinH) <= 1.5,
                    $"Settings locks exact window height without expanding (main={mainCardH:F1}, settings={settingsCardH:F1}, win={settingsWinH:F1})");
                Check(extentH > viewportH + 100.0 && scrollableH > 100.0,
                    $"Settings scroll viewport constrains tall content (viewport={viewportH:F1}, extent={extentH:F1}, scrollable={scrollableH:F1})");
                Check(computedVis == Visibility.Visible,
                    $"Settings outer ScrollViewer shows vertical scrollbar (computed={computedVis})");

                var vBar = FindVisualChild<ScrollBar>(win._mainScroll, b => b.Orientation == Orientation.Vertical);
                var thumb = vBar != null ? FindVisualChild<Thumb>(vBar) : null;
                Check(vBar != null && vBar.Visibility == Visibility.Visible && vBar.ActualWidth >= 6.0 && vBar.ActualHeight > 100.0,
                    $"Vertical ScrollBar renders visibly (found={vBar != null}, name={vBar?.Name}, w={vBar?.ActualWidth:F1}, h={vBar?.ActualHeight:F1})");
                Check(thumb != null && thumb.ActualWidth >= 4.0 && thumb.ActualHeight >= 10.0,
                    $"ScrollBar Thumb renders visibly (found={thumb != null}, w={thumb?.ActualWidth:F1}, h={thumb?.ActualHeight:F1})");

                if (vBar != null)
                {
                    var cardRight = win._settingsView.TranslatePoint(new Point(win._settingsView.ActualWidth, 0), win._mainCard).X;
                    var barLeft = vBar.TranslatePoint(new Point(0, 0), win._mainCard).X;
                    Check(barLeft >= cardRight - 0.5,
                        $"ScrollBar sits cleanly OUTSIDE the Settings card border (cardRight={cardRight:F1}, barLeft={barLeft:F1})");
                }

                // Close Settings and confirm Auto-fit restores cleanly
                win.ToggleSettings();
                win.UpdateLayout();
                double closedCardH = win._mainCard.ActualHeight;
                Check(double.IsNaN(win._mainCard.Height) && Math.Abs(closedCardH - mainCardH) <= 1.5,
                    $"Closing Settings restores Auto-fit height cleanly (closed={closedCardH:F1})");

                // Open-Meteo link is shown with the weather and leaves no gap when the weather is off
                bool linkShown = win._weatherCreditBtn is { IsVisible: true } link
                    && link.TranslatePoint(new Point(0, 0), win._zonesHostBorder).Y >= win._zonesHostBorder.ActualHeight - 0.5
                    && link.TranslatePoint(new Point(0, link.ActualHeight), win._timerCard).Y <= 0.5;
                win._settings.ShowWeather = false;
                win.RebuildZoneCards();
                win.UpdateLayout();
                Check(linkShown && win._weatherCreditBtn == null && Math.Abs(closedCardH - win._mainCard.ActualHeight - 7.0) <= 1.0,
                    $"Open-Meteo link sits between clocks and timer only while weather is on (shown={linkShown}, height {closedCardH:F1} to {win._mainCard.ActualHeight:F1})");
            }
            catch (Exception ex)
            {
                failures++;
                sb.AppendLine($"FAIL - WPF layout self-test exception: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                if (win != null)
                {
                    try
                    {
                        win._allowClose = true;
                        win.CleanupResources();
                        win.Close();
                    }
                    catch { }
                }
            }

            return (failures, sb.ToString());
        }

        #endregion
    }
}
