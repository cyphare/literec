using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using Rectangle = System.Drawing.Rectangle;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LiteRec
{
    public sealed class MainWindow : Window
    {
        private const int HK_REC = 9001;
        private const int HK_PAUSE = 9002;
        private const int HK_DRAW = 9003;
        private const int HK_SHOT = 9004;

        private readonly AppSettings _settings;
        private readonly AudioEngine _audioEngine;
        private readonly InputOverlayTracker _inputTracker;
        private readonly RecordingEngine _recorder;

        private CaptureTargetMode _targetMode;
        private int _selectedMonitorIndex;
        private Rectangle _customRegionBounds;
        private DesktopWindowInfo _selectedWindow;

        // Overlays & Tray
        private WebcamOverlayWindow _webcamWindow;
        private RegionBorderWindow _regionBorder;
        private AnnotationOverlayWindow _annotationWindow;
        private RecordingHudWindow _hudWindow;
        private Forms.NotifyIcon _trayIcon;
        private HwndSource _hwndSource;
        private bool _exitingApp;

        // Timers
        private readonly DispatcherTimer _uiTimer;
        private readonly DispatcherTimer _previewTimer;
        private readonly DispatcherTimer _toastTimer;

        // UI Controls
        private System.Windows.Controls.Image _previewImage;
        private TextBlock _previewBadgeText;
        private Button _reselectTargetBtn;
        private Button _modeFullBtn;
        private Button _modeRegionBtn;
        private Button _modeWindowBtn;
        private ComboBox _monitorCombo;

        private ToggleButton _sysAudioToggle;
        private ComboBox _sysAudioCombo;
        private Border _sysMeterFill;
        private Slider _sysGainSlider;

        private ToggleButton _micAudioToggle;
        private ComboBox _micAudioCombo;
        private Border _micMeterFill;
        private Slider _micGainSlider;

        private ToggleButton _chipCursor;
        private ToggleButton _chipRipples;
        private ToggleButton _chipHalo;
        private ToggleButton _chipKeys;
        private ToggleButton _chipWebcam;
        private ToggleButton _chipFrame;
        private ToggleButton _chipCountdown;
        private ToggleButton _chipHideUi;

        private ComboBox _formatCombo;
        private ComboBox _fpsCombo;
        private ComboBox _qualityCombo;
        private ComboBox _autoStopCombo;
        private Button _recordCtaBtn;
        private TextBlock _recordCtaLabel;

        private TextBlock _outputPathText;
        private StackPanel _libraryStack;
        private TextBlock _libraryCountText;
        private Border _toastBanner;
        private TextBlock _toastText;

        private List<AudioDeviceInfo> _renderDevices;
        private List<AudioDeviceInfo> _captureDevices;
        private WriteableBitmap _previewWb;
        private byte[] _previewPixels;
        private bool _loadingUi;

        public MainWindow()
        {
            _settings = AppSettings.Load();
            _audioEngine = new AudioEngine();
            _inputTracker = new InputOverlayTracker();
            _recorder = new RecordingEngine(_audioEngine, _inputTracker);
            _recorder.RecordingStopped += OnRecordingStoppedFromWorker;
            _recorder.AutoStopReached += OnAutoStopReached;

            _targetMode = CaptureTargetMode.FullScreen;
            _selectedMonitorIndex = 0;
            Forms.Screen primary = Forms.Screen.PrimaryScreen;
            _customRegionBounds = new Rectangle(
                primary.Bounds.X + 120,
                primary.Bounds.Y + 80,
                Math.Min(960, primary.Bounds.Width - 200),
                Math.Min(540, primary.Bounds.Height - 160));

            Title = "LiteRec — Lightweight Screen Recorder";
            Width = 900;
            Height = 560;
            MinWidth = 780;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Bg;
            Foreground = Theme.TextPrimary;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");

            WindowChrome chrome = new WindowChrome();
            chrome.CaptionHeight = 38;
            chrome.CornerRadius = new CornerRadius(8);
            chrome.GlassFrameThickness = new Thickness(0);
            chrome.ResizeBorderThickness = new Thickness(5);
            WindowChrome.SetWindowChrome(this, chrome);

            BuildLayout();
            PopulateHardwareLists();
            ApplySettingsToUi();
            SetupTrayIcon();

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _uiTimer.Tick += OnUiTick;
            _uiTimer.Start();

            _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _previewTimer.Tick += OnPreviewTick;
            _previewTimer.Start();

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.0) };
            _toastTimer.Tick += delegate
            {
                _toastTimer.Stop();
                _toastBanner.Visibility = Visibility.Collapsed;
            };

            Loaded += delegate
            {
                RegisterGlobalHotkeys();
                SyncAudioMonitoring();
                if (_settings.ShowWebcam)
                {
                    ToggleWebcamOverlay(true);
                }
                RefreshLibrary();
                RefreshPreviewFrame();
            };

            Closing += OnWindowClosing;
            Closed += OnWindowClosed;
        }

        private void BuildLayout()
        {
            Border outer = new Border
            {
                Background = Theme.Bg,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1)
            };

            Grid shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) }); // Titlebar
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Studio Content

            // === Custom Titlebar ===
            Border titleBar = BuildTitleBar();
            Grid.SetRow(titleBar, 0);
            shell.Children.Add(titleBar);

            // === Two-Column Main Body ===
            Grid body = new Grid { Margin = new Thickness(12, 8, 12, 12) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.26, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            UIElement leftCol = BuildLeftStudioColumn();
            Grid.SetColumn(leftCol, 0);
            body.Children.Add(leftCol);

            UIElement rightCol = BuildRightLibraryColumn();
            Grid.SetColumn(rightCol, 2);
            body.Children.Add(rightCol);

            // Toast notification banner overlay
            _toastText = new TextBlock
            {
                Foreground = Theme.TextPrimary,
                FontSize = 12,
                FontWeight = FontWeights.Medium
            };
            _toastBanner = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 30, 58, 95)),
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(12, 6, 12, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 10),
                Visibility = Visibility.Collapsed,
                Child = _toastText,
                IsHitTestVisible = false
            };
            Grid.SetColumnSpan(_toastBanner, 3);
            body.Children.Add(_toastBanner);

            Grid.SetRow(body, 1);
            shell.Children.Add(body);

            outer.Child = shell;
            Content = outer;
        }

        private Border BuildTitleBar()
        {
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Border dotBadge = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(5),
                Background = Theme.Elevated,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                Child = Theme.CreateIcon(IconKind.Record, 9, Theme.Primary)
            };
            brand.Children.Add(dotBadge);
            brand.Children.Add(new TextBlock
            {
                Text = "LiteRec",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            });
            brand.Children.Add(new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1, 6, 2),
                Child = new TextBlock
                {
                    Text = "Ctrl+Shift+R Rec  |  Ctrl+Shift+P Pause  |  Ctrl+Shift+D Draw  |  Ctrl+Shift+S Shot",
                    FontSize = 10.5,
                    Foreground = Theme.TextMuted
                }
            });
            Grid.SetColumn(brand, 0);
            g.Children.Add(brand);

            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            WindowChrome.SetIsHitTestVisibleInChrome(winBtns, true);

            Button trayBtn = MakeCaptionBtn(IconKind.Hide, "Minimize to System Tray");
            trayBtn.Click += delegate { Hide(); ShowToast("LiteRec is running in the System Tray."); };
            winBtns.Children.Add(trayBtn);

            Button minBtn = MakeCaptionBtn(IconKind.Minimize, "Minimize");
            minBtn.Click += delegate { WindowState = WindowState.Minimized; };
            winBtns.Children.Add(minBtn);

            Button maxBtn = MakeCaptionBtn(IconKind.Maximize, "Maximize / Restore");
            maxBtn.Click += delegate
            {
                WindowState = (WindowState == WindowState.Maximized) ? WindowState.Normal : WindowState.Maximized;
            };
            winBtns.Children.Add(maxBtn);

            Button closeBtn = MakeCaptionBtn(IconKind.Close, "Close LiteRec");
            closeBtn.Click += delegate { _exitingApp = true; Close(); };
            winBtns.Children.Add(closeBtn);

            Grid.SetColumn(winBtns, 1);
            g.Children.Add(winBtns);

            return new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = g
            };
        }

        private Button MakeCaptionBtn(IconKind icon, string tip)
        {
            Button b = new Button
            {
                Width = 30,
                Height = 26,
                ToolTip = tip,
                Content = Theme.CreateIcon(icon, 11.5, Theme.TextMuted),
                Margin = new Thickness(1, 0, 1, 0)
            };
            b.Style = (Style)Application.Current.FindResource("IconFlatButton");
            return b;
        }

        private UIElement BuildLeftStudioColumn()
        {
            Grid col = new Grid();
            col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Live Preview
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Target Bar
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Audio Card
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Overlays Card
            col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Record Dock

            // 1. Live Source Preview Stage
            Border previewCard = new Border
            {
                Background = Brushes.Black,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                MinHeight = 148
            };
            Grid pGrid = new Grid();
            _previewImage = new System.Windows.Controls.Image { Stretch = Stretch.Uniform };
            pGrid.Children.Add(_previewImage);

            _previewBadgeText = new TextBlock
            {
                Text = "Full Screen",
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 11,
                Foreground = Theme.TextPrimary
            };
            Border badge = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(205, 11, 15, 23)),
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
                Child = _previewBadgeText
            };
            pGrid.Children.Add(badge);

            _reselectTargetBtn = new Button
            {
                Content = "Adjust Target",
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
                Padding = new Thickness(8, 3, 8, 3),
                FontSize = 11,
                Visibility = Visibility.Collapsed
            };
            _reselectTargetBtn.Click += delegate
            {
                if (_targetMode == CaptureTargetMode.CustomRegion) OpenRegionSelector();
                else if (_targetMode == CaptureTargetMode.Window) OpenWindowPicker();
            };
            pGrid.Children.Add(_reselectTargetBtn);

            _monitorCombo = new ComboBox
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(8),
                Width = 175,
                Visibility = Visibility.Collapsed
            };
            _monitorCombo.SelectionChanged += delegate
            {
                if (_monitorCombo.SelectedIndex >= 0)
                {
                    _selectedMonitorIndex = _monitorCombo.SelectedIndex;
                    UpdateTargetVisuals();
                }
            };
            pGrid.Children.Add(_monitorCombo);

            previewCard.Child = pGrid;
            Grid.SetRow(previewCard, 0);
            col.Children.Add(previewCard);

            // 2. Capture Target Selector Bar
            Grid targetBar = new Grid { Margin = new Thickness(0, 8, 0, 8) };
            for (int i = 0; i < 4; i++) targetBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _modeFullBtn = MakeTargetButton(IconKind.Monitor, "Full Screen");
            _modeFullBtn.Margin = new Thickness(0, 0, 5, 0);
            _modeFullBtn.Click += delegate { _targetMode = CaptureTargetMode.FullScreen; UpdateTargetVisuals(); };
            Grid.SetColumn(_modeFullBtn, 0);
            targetBar.Children.Add(_modeFullBtn);

            _modeRegionBtn = MakeTargetButton(IconKind.Region, "Region");
            _modeRegionBtn.Margin = new Thickness(0, 0, 5, 0);
            _modeRegionBtn.Click += delegate { OpenRegionSelector(); };
            Grid.SetColumn(_modeRegionBtn, 1);
            targetBar.Children.Add(_modeRegionBtn);

            _modeWindowBtn = MakeTargetButton(IconKind.AppWindow, "Window");
            _modeWindowBtn.Margin = new Thickness(0, 0, 5, 0);
            _modeWindowBtn.Click += delegate { OpenWindowPicker(); };
            Grid.SetColumn(_modeWindowBtn, 2);
            targetBar.Children.Add(_modeWindowBtn);

            Button shotBtn = MakeTargetButton(IconKind.Camera, "Screenshot");
            shotBtn.ToolTip = "Capture selected target to PNG + Clipboard (Ctrl+Shift+S)";
            shotBtn.Click += delegate { TakeInstantScreenshot(); };
            Grid.SetColumn(shotBtn, 3);
            targetBar.Children.Add(shotBtn);

            Grid.SetRow(targetBar, 1);
            col.Children.Add(targetBar);

            // 3. Audio Mixer Card
            Border audioCard = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 8)
            };
            StackPanel audioStack = new StackPanel();
            audioStack.Children.Add(BuildAudioRow(true, out _sysAudioToggle, out _sysAudioCombo, out _sysMeterFill, out _sysGainSlider));
            audioStack.Children.Add(BuildAudioRow(false, out _micAudioToggle, out _micAudioCombo, out _micMeterFill, out _micGainSlider));
            audioCard.Child = audioStack;
            Grid.SetRow(audioCard, 2);
            col.Children.Add(audioCard);

            // 4. Visual Overlays & Workflow Chips Card
            Border overlayCard = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 8, 5),
                Margin = new Thickness(0, 0, 0, 8)
            };
            WrapPanel chips = new WrapPanel();
            _chipCursor = MakeChip(IconKind.Cursor, "Cursor", "Show real mouse pointer in recording");
            _chipRipples = MakeChip(IconKind.Ripple, "Clicks", "Animated left/right mouse click ripples");
            _chipHalo = MakeChip(IconKind.Halo, "Halo", "Soft highlight ring around mouse cursor");
            _chipKeys = MakeChip(IconKind.Keyboard, "Keys OSD", "Show pressed keyboard shortcuts on screen");
            _chipWebcam = MakeChip(IconKind.Webcam, "Webcam", "Floating draggable Webcam PiP overlay");
            _chipFrame = MakeChip(IconKind.Frame, "Frame", "Capture-invisible recording region border");
            _chipCountdown = MakeChip(IconKind.Timer, "3s Timer", "Show 3-2-1 countdown before recording");
            _chipHideUi = MakeChip(IconKind.Hide, "Hide UI", "Hide LiteRec main window while recording");

            chips.Children.Add(_chipCursor);
            chips.Children.Add(_chipRipples);
            chips.Children.Add(_chipHalo);
            chips.Children.Add(_chipKeys);
            chips.Children.Add(_chipWebcam);
            chips.Children.Add(_chipFrame);
            chips.Children.Add(_chipCountdown);
            chips.Children.Add(_chipHideUi);

            _chipWebcam.Click += delegate
            {
                _settings.ShowWebcam = (_chipWebcam.IsChecked == true);
                _settings.Save();
                ToggleWebcamOverlay(_settings.ShowWebcam);
            };
            RoutedEventHandler saveChipHandler = delegate { ReadSettingsFromUiAndSave(); };
            _chipCursor.Click += saveChipHandler;
            _chipRipples.Click += saveChipHandler;
            _chipHalo.Click += saveChipHandler;
            _chipKeys.Click += saveChipHandler;
            _chipFrame.Click += saveChipHandler;
            _chipCountdown.Click += saveChipHandler;
            _chipHideUi.Click += saveChipHandler;

            overlayCard.Child = chips;
            Grid.SetRow(overlayCard, 3);
            col.Children.Add(overlayCard);

            // 5. Bottom Format & Record Dock
            Border dock = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 8, 7)
            };
            Grid dg = new Grid();
            dg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel opts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _formatCombo = new ComboBox { Width = 64, Margin = new Thickness(0, 0, 5, 0), ToolTip = "Output Format" };
            _formatCombo.Items.Add("MP4");
            _formatCombo.Items.Add("GIF");
            _formatCombo.SelectionChanged += delegate { if (!_loadingUi) ReadSettingsFromUiAndSave(); };
            opts.Children.Add(_formatCombo);

            _fpsCombo = new ComboBox { Width = 68, Margin = new Thickness(0, 0, 5, 0), ToolTip = "Frame Rate (FPS)" };
            _fpsCombo.Items.Add("15 fps");
            _fpsCombo.Items.Add("24 fps");
            _fpsCombo.Items.Add("30 fps");
            _fpsCombo.Items.Add("60 fps");
            _fpsCombo.SelectionChanged += delegate { if (!_loadingUi) ReadSettingsFromUiAndSave(); };
            opts.Children.Add(_fpsCombo);

            _qualityCombo = new ComboBox { Width = 86, Margin = new Thickness(0, 0, 5, 0), ToolTip = "Video Quality / Bitrate" };
            _qualityCombo.Items.Add("Light");
            _qualityCombo.Items.Add("Balanced");
            _qualityCombo.Items.Add("High");
            _qualityCombo.Items.Add("Ultra");
            _qualityCombo.SelectionChanged += delegate { if (!_loadingUi) ReadSettingsFromUiAndSave(); };
            opts.Children.Add(_qualityCombo);

            _autoStopCombo = new ComboBox { Width = 72, ToolTip = "Auto-stop Timer" };
            _autoStopCombo.Items.Add("No limit");
            _autoStopCombo.Items.Add("1 min");
            _autoStopCombo.Items.Add("5 min");
            _autoStopCombo.Items.Add("15 min");
            _autoStopCombo.Items.Add("30 min");
            _autoStopCombo.Items.Add("60 min");
            _autoStopCombo.SelectionChanged += delegate { if (!_loadingUi) ReadSettingsFromUiAndSave(); };
            opts.Children.Add(_autoStopCombo);

            Grid.SetColumn(opts, 0);
            dg.Children.Add(opts);

            _recordCtaBtn = new Button { MinWidth = 134, Margin = new Thickness(8, 0, 0, 0) };
            _recordCtaBtn.Style = (Style)Application.Current.FindResource("PrimaryRecordButton");
            StackPanel ctaSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            ctaSp.Children.Add(Theme.CreateIcon(IconKind.Record, 12, Brushes.White));
            _recordCtaLabel = new TextBlock { Text = "Start Rec", Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            ctaSp.Children.Add(_recordCtaLabel);
            _recordCtaBtn.Content = ctaSp;
            _recordCtaBtn.Click += delegate { ToggleStartStopRecording(); };
            Grid.SetColumn(_recordCtaBtn, 1);
            dg.Children.Add(_recordCtaBtn);

            dock.Child = dg;
            Grid.SetRow(dock, 4);
            col.Children.Add(dock);

            return col;
        }

        private Grid BuildAudioRow(bool isSystem, out ToggleButton toggle, out ComboBox combo, out Border meterFill, out Slider gainSlider)
        {
            Grid row = new Grid { Margin = isSystem ? new Thickness(0, 0, 0, 6) : new Thickness(0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });

            toggle = MakeChip(isSystem ? IconKind.Speaker : IconKind.Mic, isSystem ? "System" : "Mic", isSystem ? "Record Desktop / Speaker Audio (WASAPI Loopback)" : "Record Microphone Input");
            toggle.Margin = new Thickness(0, 0, 6, 0);
            toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
            toggle.Click += delegate { ReadSettingsFromUiAndSave(); SyncAudioMonitoring(); };
            Grid.SetColumn(toggle, 0);
            row.Children.Add(toggle);

            StackPanel mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            combo = new ComboBox { Height = 24 };
            combo.SelectionChanged += delegate { if (!_loadingUi) { ReadSettingsFromUiAndSave(); SyncAudioMonitoring(); } };
            mid.Children.Add(combo);

            // Live VU Meter Bar
            Border meterBg = new Border
            {
                Height = 4,
                Background = Theme.Bg,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 4, 0, 0),
                ClipToBounds = true
            };
            meterFill = new Border
            {
                Width = 0,
                Height = 4,
                Background = Theme.Success,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(2)
            };
            meterBg.Child = meterFill;
            mid.Children.Add(meterBg);

            Grid.SetColumn(mid, 1);
            row.Children.Add(mid);

            gainSlider = new Slider
            {
                Minimum = 0.0,
                Maximum = 2.0,
                Value = 1.0,
                ToolTip = isSystem ? "System Audio Volume Gain (0% - 200%)" : "Microphone Volume Gain (0% - 200%)"
            };
            gainSlider.ValueChanged += delegate { if (!_loadingUi) ReadSettingsFromUiAndSave(); };
            Grid.SetColumn(gainSlider, 2);
            row.Children.Add(gainSlider);

            return row;
        }

        private Button MakeTargetButton(IconKind icon, string label)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(Theme.CreateIcon(icon, 13.5, Theme.TextPrimary));
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 });
            return new Button { Content = sp, Padding = new Thickness(6, 6, 6, 6) };
        }

        private ToggleButton MakeChip(IconKind icon, string label, string tip)
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(Theme.CreateIcon(icon, 12.5, Theme.TextPrimary));
            sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return new ToggleButton
            {
                Content = sp,
                ToolTip = tip,
                Margin = new Thickness(0, 0, 5, 4),
                Style = (Style)Application.Current.FindResource("ChipToggle")
            };
        }

        private UIElement BuildRightLibraryColumn()
        {
            Border panel = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10)
            };

            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Folder bar
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // List

            // Header
            DockPanel hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            Button refreshBtn = new Button { ToolTip = "Refresh Captures List", Content = Theme.CreateIcon(IconKind.Refresh, 13, Theme.TextMuted) };
            refreshBtn.Style = (Style)Application.Current.FindResource("IconFlatButton");
            refreshBtn.Click += delegate { RefreshLibrary(); };
            DockPanel.SetDock(refreshBtn, Dock.Right);
            hdr.Children.Add(refreshBtn);

            StackPanel titleSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleSp.Children.Add(new TextBlock { Text = "Recent Captures", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Theme.TextPrimary });
            _libraryCountText = new TextBlock { Text = " (0)", FontSize = 11.5, Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center };
            titleSp.Children.Add(_libraryCountText);
            hdr.Children.Add(titleSp);

            Grid.SetRow(hdr, 0);
            g.Children.Add(hdr);

            // Output folder bar
            Border folderBar = new Border
            {
                Background = Theme.Bg,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 4, 4, 4),
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid fg = new Grid();
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _outputPathText = new TextBlock
            {
                Text = _settings.OutputDirectory,
                Foreground = Theme.TextMuted,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = _settings.OutputDirectory
            };
            Grid.SetColumn(_outputPathText, 0);
            fg.Children.Add(_outputPathText);

            Button openDirBtn = new Button { ToolTip = "Open Output Folder", Content = Theme.CreateIcon(IconKind.Explorer, 13, Theme.TextPrimary), Margin = new Thickness(4, 0, 2, 0) };
            openDirBtn.Style = (Style)Application.Current.FindResource("IconFlatButton");
            openDirBtn.Click += delegate { OpenOutputFolder(); };
            Grid.SetColumn(openDirBtn, 1);
            fg.Children.Add(openDirBtn);

            Button browseBtn = new Button { ToolTip = "Change Output Folder", Content = Theme.CreateIcon(IconKind.Folder, 13, Theme.Accent) };
            browseBtn.Style = (Style)Application.Current.FindResource("IconFlatButton");
            browseBtn.Click += delegate { BrowseOutputFolder(); };
            Grid.SetColumn(browseBtn, 2);
            fg.Children.Add(browseBtn);

            folderBar.Child = fg;
            Grid.SetRow(folderBar, 1);
            g.Children.Add(folderBar);

            // Captures List
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _libraryStack = new StackPanel();
            sv.Content = _libraryStack;
            Grid.SetRow(sv, 2);
            g.Children.Add(sv);

            panel.Child = g;
            return panel;
        }

        private void PopulateHardwareLists()
        {
            _loadingUi = true;
            try
            {
                // Monitors
                _monitorCombo.Items.Clear();
                Forms.Screen[] screens = Forms.Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    Forms.Screen s = screens[i];
                    _monitorCombo.Items.Add(string.Format("Display {0}: {1}x{2}{3}", i + 1, s.Bounds.Width, s.Bounds.Height, s.Primary ? " *" : ""));
                }
                if (_monitorCombo.Items.Count > 0) _monitorCombo.SelectedIndex = 0;

                // Audio Render Devices (Loopback)
                _renderDevices = AudioEngine.EnumerateDevices(false);
                _sysAudioCombo.Items.Clear();
                int sysIdx = 0;
                for (int i = 0; i < _renderDevices.Count; i++)
                {
                    _sysAudioCombo.Items.Add(_renderDevices[i]);
                    if (!string.IsNullOrEmpty(_settings.SystemAudioDeviceId) && _renderDevices[i].Id == _settings.SystemAudioDeviceId)
                        sysIdx = i;
                    else if (string.IsNullOrEmpty(_settings.SystemAudioDeviceId) && _renderDevices[i].IsDefault)
                        sysIdx = i;
                }
                if (_sysAudioCombo.Items.Count > 0) _sysAudioCombo.SelectedIndex = sysIdx;

                // Audio Capture Devices (Microphone)
                _captureDevices = AudioEngine.EnumerateDevices(true);
                _micAudioCombo.Items.Clear();
                int micIdx = 0;
                for (int i = 0; i < _captureDevices.Count; i++)
                {
                    _micAudioCombo.Items.Add(_captureDevices[i]);
                    if (!string.IsNullOrEmpty(_settings.MicrophoneDeviceId) && _captureDevices[i].Id == _settings.MicrophoneDeviceId)
                        micIdx = i;
                    else if (string.IsNullOrEmpty(_settings.MicrophoneDeviceId) && _captureDevices[i].IsDefault)
                        micIdx = i;
                }
                if (_micAudioCombo.Items.Count > 0) _micAudioCombo.SelectedIndex = micIdx;
            }
            finally
            {
                _loadingUi = false;
            }
        }

        private void ApplySettingsToUi()
        {
            _loadingUi = true;
            try
            {
                _sysAudioToggle.IsChecked = _settings.CaptureSystemAudio;
                _micAudioToggle.IsChecked = _settings.CaptureMicrophone;
                _sysGainSlider.Value = _settings.SystemAudioGain;
                _micGainSlider.Value = _settings.MicrophoneGain;

                _chipCursor.IsChecked = _settings.ShowCursor;
                _chipRipples.IsChecked = _settings.ShowClickRipples;
                _chipHalo.IsChecked = _settings.ShowCursorHalo;
                _chipKeys.IsChecked = _settings.ShowKeystrokes;
                _chipWebcam.IsChecked = _settings.ShowWebcam;
                _chipFrame.IsChecked = _settings.ShowRegionFrame;
                _chipCountdown.IsChecked = (_settings.CountdownSeconds > 0);
                _chipHideUi.IsChecked = _settings.HideMainWindowOnRecord;

                _formatCombo.SelectedIndex = (_settings.OutputFormat == "GIF") ? 1 : 0;
                _fpsCombo.SelectedIndex = (_settings.Fps == 15) ? 0 : (_settings.Fps == 24 ? 1 : (_settings.Fps == 60 ? 3 : 2));
                _qualityCombo.SelectedIndex = (_settings.QualityPreset == "Light") ? 0 : (_settings.QualityPreset == "High" ? 2 : (_settings.QualityPreset == "Ultra" ? 3 : 1));
                _autoStopCombo.SelectedIndex = (_settings.AutoStopMinutes == 1) ? 1 : (_settings.AutoStopMinutes == 5 ? 2 : (_settings.AutoStopMinutes == 15 ? 3 : (_settings.AutoStopMinutes == 30 ? 4 : (_settings.AutoStopMinutes == 60 ? 5 : 0))));

                _outputPathText.Text = _settings.OutputDirectory;
                _outputPathText.ToolTip = _settings.OutputDirectory;
                UpdateTargetVisuals();
            }
            finally
            {
                _loadingUi = false;
            }
        }

        private void ReadSettingsFromUiAndSave()
        {
            if (_loadingUi) return;
            _settings.CaptureSystemAudio = (_sysAudioToggle.IsChecked == true);
            _settings.CaptureMicrophone = (_micAudioToggle.IsChecked == true);
            AudioDeviceInfo sysDev = _sysAudioCombo.SelectedItem as AudioDeviceInfo;
            AudioDeviceInfo micDev = _micAudioCombo.SelectedItem as AudioDeviceInfo;
            _settings.SystemAudioDeviceId = (sysDev != null) ? sysDev.Id : "";
            _settings.MicrophoneDeviceId = (micDev != null) ? micDev.Id : "";
            _settings.SystemAudioGain = _sysGainSlider.Value;
            _settings.MicrophoneGain = _micGainSlider.Value;

            _settings.ShowCursor = (_chipCursor.IsChecked == true);
            _settings.ShowClickRipples = (_chipRipples.IsChecked == true);
            _settings.ShowCursorHalo = (_chipHalo.IsChecked == true);
            _settings.ShowKeystrokes = (_chipKeys.IsChecked == true);
            _settings.ShowRegionFrame = (_chipFrame.IsChecked == true);
            _settings.CountdownSeconds = (_chipCountdown.IsChecked == true) ? 3 : 0;
            _settings.HideMainWindowOnRecord = (_chipHideUi.IsChecked == true);

            _settings.OutputFormat = (_formatCombo.SelectedIndex == 1) ? "GIF" : "MP4";
            int[] fpsVals = new int[] { 15, 24, 30, 60 };
            _settings.Fps = fpsVals[Math.Max(0, Math.Min(3, _fpsCombo.SelectedIndex))];
            string[] qVals = new string[] { "Light", "Balanced", "High", "Ultra" };
            _settings.QualityPreset = qVals[Math.Max(0, Math.Min(3, _qualityCombo.SelectedIndex))];
            int[] stopVals = new int[] { 0, 1, 5, 15, 30, 60 };
            _settings.AutoStopMinutes = stopVals[Math.Max(0, Math.Min(5, _autoStopCombo.SelectedIndex))];

            _settings.Save();
        }

        private void SyncAudioMonitoring()
        {
            _audioEngine.ConfigureMonitoring(
                _settings.CaptureSystemAudio,
                _settings.SystemAudioDeviceId,
                _settings.CaptureMicrophone,
                _settings.MicrophoneDeviceId);
        }

        private Rectangle GetActiveTargetBounds()
        {
            if (_targetMode == CaptureTargetMode.CustomRegion && _customRegionBounds.Width >= 64 && _customRegionBounds.Height >= 64)
            {
                return _customRegionBounds;
            }
            if (_targetMode == CaptureTargetMode.Window && _selectedWindow != null && NativeMethods.IsWindow(_selectedWindow.Handle))
            {
                NativeMethods.RECT r;
                if (NativeMethods.DwmGetWindowAttribute(_selectedWindow.Handle, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.RECT))) != 0)
                {
                    NativeMethods.GetWindowRect(_selectedWindow.Handle, out r);
                }
                if (r.Width >= 64 && r.Height >= 64)
                {
                    return new Rectangle(r.Left, r.Top, r.Width, r.Height);
                }
            }
            Forms.Screen[] screens = Forms.Screen.AllScreens;
            int idx = Math.Max(0, Math.Min(screens.Length - 1, _selectedMonitorIndex));
            return screens[idx].Bounds;
        }

        private void UpdateTargetVisuals()
        {
            _modeFullBtn.BorderBrush = (_targetMode == CaptureTargetMode.FullScreen) ? Theme.Accent : Theme.Border;
            _modeFullBtn.Background = (_targetMode == CaptureTargetMode.FullScreen) ? Theme.AccentSoft : Theme.Elevated;

            _modeRegionBtn.BorderBrush = (_targetMode == CaptureTargetMode.CustomRegion) ? Theme.Accent : Theme.Border;
            _modeRegionBtn.Background = (_targetMode == CaptureTargetMode.CustomRegion) ? Theme.AccentSoft : Theme.Elevated;

            _modeWindowBtn.BorderBrush = (_targetMode == CaptureTargetMode.Window) ? Theme.Accent : Theme.Border;
            _modeWindowBtn.Background = (_targetMode == CaptureTargetMode.Window) ? Theme.AccentSoft : Theme.Elevated;

            Rectangle b = GetActiveTargetBounds();
            if (_targetMode == CaptureTargetMode.FullScreen)
            {
                _previewBadgeText.Text = string.Format("Full Screen  |  {0} x {1} px", b.Width, b.Height);
                _reselectTargetBtn.Visibility = Visibility.Collapsed;
                _monitorCombo.Visibility = (Forms.Screen.AllScreens.Length > 1) ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (_targetMode == CaptureTargetMode.CustomRegion)
            {
                _previewBadgeText.Text = string.Format("Region ({0},{1})  |  {2} x {3} px", b.X, b.Y, b.Width, b.Height);
                _reselectTargetBtn.Content = "Reselect Region";
                _reselectTargetBtn.Visibility = Visibility.Visible;
                _monitorCombo.Visibility = Visibility.Collapsed;
            }
            else
            {
                string t = (_selectedWindow != null) ? _selectedWindow.Title : "Window";
                if (t.Length > 28) t = t.Substring(0, 28) + "...";
                _previewBadgeText.Text = string.Format("Window: {0}  |  {1} x {2}", t, b.Width, b.Height);
                _reselectTargetBtn.Content = "Change Window";
                _reselectTargetBtn.Visibility = Visibility.Visible;
                _monitorCombo.Visibility = Visibility.Collapsed;
            }

            RefreshPreviewFrame();
        }

        private void OpenRegionSelector()
        {
            if (_recorder.IsRecording) return;
            bool wasVisible = IsVisible;
            if (wasVisible) Hide();
            Thread.Sleep(90);

            RegionSelectorWindow sel = new RegionSelectorWindow(_customRegionBounds);
            sel.ShowDialog();
            if (wasVisible) Show();

            if (sel.Confirmed)
            {
                _customRegionBounds = sel.SelectedPhysicalBounds;
                _targetMode = CaptureTargetMode.CustomRegion;
                UpdateTargetVisuals();
            }
        }

        private void OpenWindowPicker()
        {
            if (_recorder.IsRecording) return;
            WindowPickerDialog dlg = new WindowPickerDialog(this);
            if (dlg.ShowDialog() == true && dlg.SelectedWindow != null)
            {
                _selectedWindow = dlg.SelectedWindow;
                _targetMode = CaptureTargetMode.Window;
                UpdateTargetVisuals();
            }
        }

        private void TakeInstantScreenshot()
        {
            Rectangle b = GetActiveTargetBounds();
            bool temporarilyHid = (!_recorder.IsRecording && IsVisible && _settings.HideMainWindowOnRecord);
            if (temporarilyHid)
            {
                Hide();
                Thread.Sleep(110);
            }

            AppSettings.EnsureOutputDir(_settings.OutputDirectory);
            string outPath = Path.Combine(_settings.OutputDirectory, string.Format("Screenshot_{0:yyyyMMdd_HHmmss}.png", DateTime.Now));
            RecordingEngine.CaptureScreenshot(b, outPath, true);

            if (temporarilyHid) Show();
            ShowToast("Screenshot saved & copied to clipboard: " + Path.GetFileName(outPath));
            RefreshLibrary();
        }

        private void ToggleWebcamOverlay(bool enable)
        {
            if (enable)
            {
                if (_webcamWindow != null) return;
                List<WebcamDeviceInfo> cams = WebcamOverlayWindow.EnumerateWebcams();
                if (cams.Count == 0)
                {
                    ShowToast("No webcam detected on this PC.");
                    _chipWebcam.IsChecked = false;
                    _settings.ShowWebcam = false;
                    return;
                }
                _webcamWindow = new WebcamOverlayWindow(0);
                _webcamWindow.ClosedByUser += delegate
                {
                    _webcamWindow = null;
                    _chipWebcam.IsChecked = false;
                    _settings.ShowWebcam = false;
                    _settings.Save();
                };
                _webcamWindow.Show();
            }
            else
            {
                if (_webcamWindow != null)
                {
                    _webcamWindow.Close();
                    _webcamWindow = null;
                }
            }
        }

        public void ToggleStartStopRecording()
        {
            if (_recorder.IsRecording)
            {
                StopRecordingSession();
            }
            else
            {
                StartRecordingSession();
            }
        }

        private void StartRecordingSession()
        {
            ReadSettingsFromUiAndSave();
            SyncAudioMonitoring();

            if (_settings.HideMainWindowOnRecord && IsVisible)
            {
                Hide();
            }

            if (_settings.CountdownSeconds > 0)
            {
                CountdownOverlayWindow cd = new CountdownOverlayWindow(_settings.CountdownSeconds);
                cd.ShowDialog();
                if (cd.Cancelled)
                {
                    Show();
                    Activate();
                    return;
                }
            }

            Rectangle bounds = GetActiveTargetBounds();
            AppSettings.EnsureOutputDir(_settings.OutputDirectory);
            string ext = (_settings.OutputFormat == "GIF") ? "gif" : "mp4";
            string outPath = Path.Combine(_settings.OutputDirectory, string.Format("Recording_{0:yyyyMMdd_HHmmss}.{1}", DateTime.Now, ext));

            RecordingConfig cfg = new RecordingConfig();
            cfg.TargetMode = _targetMode;
            cfg.CaptureBounds = bounds;
            cfg.TargetWindowHandle = (_targetMode == CaptureTargetMode.Window && _selectedWindow != null) ? _selectedWindow.Handle : IntPtr.Zero;
            cfg.OutputPath = outPath;
            cfg.OutputFormat = _settings.OutputFormat;
            cfg.Fps = _settings.Fps;
            cfg.VideoBitrate = _settings.GetVideoBitrate();
            cfg.CaptureSystemAudio = _settings.CaptureSystemAudio;
            cfg.CaptureMicrophone = _settings.CaptureMicrophone;
            cfg.SystemAudioGain = (float)_settings.SystemAudioGain;
            cfg.MicrophoneGain = (float)_settings.MicrophoneGain;
            cfg.ShowCursor = _settings.ShowCursor;
            cfg.ShowCursorHalo = _settings.ShowCursorHalo;
            cfg.ShowClickRipples = _settings.ShowClickRipples;
            cfg.ShowKeystrokes = _settings.ShowKeystrokes;
            cfg.AutoStopSeconds = _settings.AutoStopMinutes * 60;
            cfg.GifMaxWidth = _settings.GifMaxWidth;

            if (cfg.ShowClickRipples || cfg.ShowKeystrokes)
            {
                _inputTracker.StartHooks();
            }

            if (_settings.ShowRegionFrame && _targetMode != CaptureTargetMode.FullScreen)
            {
                _regionBorder = new RegionBorderWindow(bounds);
                _regionBorder.Show();
            }

            _annotationWindow = new AnnotationOverlayWindow();
            _annotationWindow.DrawModeChanged += delegate(bool active)
            {
                if (_hudWindow != null) _hudWindow.SetDrawActive(active);
            };
            _annotationWindow.Show();

            _hudWindow = new RecordingHudWindow();
            _hudWindow.PauseResumeClicked += TogglePauseResume;
            _hudWindow.StopClicked += StopRecordingSession;
            _hudWindow.DrawToggleClicked += ToggleDrawMode;
            _hudWindow.MicMuteToggleClicked += ToggleMicMuteLive;
            _hudWindow.WebcamToggleClicked += delegate
            {
                bool next = (_webcamWindow == null);
                _chipWebcam.IsChecked = next;
                _settings.ShowWebcam = next;
                ToggleWebcamOverlay(next);
            };
            _hudWindow.HideHudClicked += delegate { if (_hudWindow != null) _hudWindow.Hide(); };
            _hudWindow.SetMicMuted(_audioEngine.MicMutedLive);
            _hudWindow.Show();

            _recordCtaLabel.Text = "Stop Rec";
            _recorder.Start(cfg);
        }

        private void TogglePauseResume()
        {
            if (!_recorder.IsRecording) return;
            if (_recorder.IsPaused)
            {
                _recorder.Resume();
                if (_regionBorder != null) _regionBorder.SetPausedVisual(false);
            }
            else
            {
                _recorder.Pause();
                if (_regionBorder != null) _regionBorder.SetPausedVisual(true);
            }
        }

        private void ToggleDrawMode()
        {
            if (!_recorder.IsRecording || _annotationWindow == null) return;
            _annotationWindow.SetInteractiveMode(!_annotationWindow.IsDrawInteractive);
        }

        private void ToggleMicMuteLive()
        {
            _audioEngine.MicMutedLive = !_audioEngine.MicMutedLive;
            if (_hudWindow != null) _hudWindow.SetMicMuted(_audioEngine.MicMutedLive);
        }

        private void StopRecordingSession()
        {
            if (!_recorder.IsRecording) return;
            _recorder.Stop();
        }

        private void OnAutoStopReached()
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                ShowToast("Auto-stop time limit reached. Saving recording...");
            });
        }

        private void OnRecordingStoppedFromWorker(string savedPath)
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                _inputTracker.StopHooks();
                if (_hudWindow != null) { _hudWindow.Close(); _hudWindow = null; }
                if (_regionBorder != null) { _regionBorder.Close(); _regionBorder = null; }
                if (_annotationWindow != null) { _annotationWindow.Close(); _annotationWindow = null; }
                _recordCtaLabel.Text = "Start Rec";

                if (!IsVisible)
                {
                    Show();
                    WindowState = WindowState.Normal;
                    Activate();
                }

                if (!string.IsNullOrEmpty(_recorder.LastError))
                {
                    ShowToast("Recording error: " + _recorder.LastError);
                }
                else if (File.Exists(savedPath))
                {
                    ShowToast("Saved: " + Path.GetFileName(savedPath));
                }
                RefreshLibrary();
            });
        }

        private void OnUiTick(object sender, EventArgs e)
        {
            if (_recorder.IsRecording && _hudWindow != null)
            {
                _hudWindow.UpdateTelemetry(_recorder.GetElapsedActiveTime(), _recorder.CurrentFps, _recorder.IsPaused);
            }

            if (IsVisible && WindowState != WindowState.Minimized)
            {
                double maxW = Math.Max(40.0, _sysAudioCombo.ActualWidth);
                float sp = Math.Min(1.0f, _audioEngine.SystemPeak * (float)_settings.SystemAudioGain);
                float mp = Math.Min(1.0f, _audioEngine.MicPeak * (float)_settings.MicrophoneGain);
                _sysMeterFill.Width = sp * maxW;
                _sysMeterFill.Background = (sp > 0.85f) ? Theme.Warning : Theme.Success;
                _micMeterFill.Width = mp * maxW;
                _micMeterFill.Background = (mp > 0.85f) ? Theme.Warning : Theme.Success;
            }
        }

        private void OnPreviewTick(object sender, EventArgs e)
        {
            if (_recorder.IsRecording || !IsVisible || WindowState == WindowState.Minimized) return;
            RefreshPreviewFrame();
        }

        private void RefreshPreviewFrame()
        {
            try
            {
                Rectangle b = GetActiveTargetBounds();
                if (b.Width <= 0 || b.Height <= 0) return;

                int maxW = 480;
                int maxH = 270;
                double scale = Math.Min(1.0, Math.Min((double)maxW / (double)b.Width, (double)maxH / (double)b.Height));
                int dw = Math.Max(32, (int)Math.Round(b.Width * scale));
                int dh = Math.Max(32, (int)Math.Round(b.Height * scale));
                int needed = dw * dh * 4;

                if (_previewPixels == null || _previewPixels.Length != needed)
                {
                    _previewPixels = new byte[needed];
                }
                if (RecordingEngine.CaptureScaledPixels(b, dw, dh, _previewPixels))
                {
                    if (_previewWb == null || _previewWb.PixelWidth != dw || _previewWb.PixelHeight != dh)
                    {
                        _previewWb = new WriteableBitmap(dw, dh, 96, 96, PixelFormats.Bgr32, null);
                        _previewImage.Source = _previewWb;
                    }
                    _previewWb.WritePixels(new Int32Rect(0, 0, dw, dh), _previewPixels, dw * 4, 0);
                }
            }
            catch
            {
            }
        }

        private void RefreshLibrary()
        {
            string dir = _settings.OutputDirectory;
            AppSettings.EnsureOutputDir(dir);
            if (!Directory.Exists(dir)) return;

            List<FileInfo> files = new List<FileInfo>();
            string[] exts = new string[] { "*.mp4", "*.gif", "*.png" };
            for (int i = 0; i < exts.Length; i++)
            {
                try
                {
                    string[] found = Directory.GetFiles(dir, exts[i]);
                    for (int j = 0; j < found.Length; j++) files.Add(new FileInfo(found[j]));
                }
                catch { }
            }
            files.Sort(delegate(FileInfo a, FileInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            if (files.Count > 25) files = files.GetRange(0, 25);

            _libraryCountText.Text = string.Format(" ({0})", files.Count);
            _libraryStack.Children.Clear();

            if (files.Count == 0)
            {
                _libraryStack.Children.Add(new TextBlock
                {
                    Text = "No captures yet.\nClick Start Rec or press Ctrl+Shift+R.",
                    Foreground = Theme.TextMuted,
                    FontSize = 12,
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(12, 48, 12, 0)
                });
                return;
            }

            List<FileInfo> snapshot = new List<FileInfo>(files);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<MediaInfo> infos = new List<MediaInfo>();
                for (int i = 0; i < snapshot.Count; i++)
                {
                    infos.Add(MediaTools.ProbeMedia(snapshot[i].FullName, true));
                }
                Dispatcher.BeginInvoke((Action)delegate
                {
                    _libraryStack.Children.Clear();
                    for (int i = 0; i < infos.Count; i++)
                    {
                        _libraryStack.Children.Add(BuildLibraryItemCard(infos[i]));
                    }
                });
            });
        }

        private UIElement BuildLibraryItemCard(MediaInfo info)
        {
            Border card = new Border
            {
                Background = Theme.Bg,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 2, 7)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border thumbBox = new Border
            {
                Width = 80,
                Height = 52,
                CornerRadius = new CornerRadius(5),
                Background = Theme.Surface,
                ClipToBounds = true
            };
            Grid thumbGrid = new Grid();
            if (info.Thumbnail != null)
            {
                thumbGrid.Children.Add(new System.Windows.Controls.Image { Source = info.Thumbnail, Stretch = Stretch.UniformToFill });
            }
            Border extTag = new Border
            {
                Background = (info.Extension == "MP4") ? Theme.Primary : (info.Extension == "GIF" ? Theme.Accent : Theme.Success),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 0, 4, 1),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(3),
                Child = new TextBlock { Text = info.Extension, FontSize = 9, FontWeight = FontWeights.Bold, Foreground = Brushes.White }
            };
            thumbGrid.Children.Add(extTag);
            thumbBox.Child = thumbGrid;
            thumbBox.Cursor = Cursors.Hand;
            thumbBox.MouseLeftButtonUp += delegate { OpenFileDefault(info.FilePath); };
            Grid.SetColumn(thumbBox, 0);
            g.Children.Add(thumbBox);

            StackPanel right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            right.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(info.FilePath),
                Foreground = Theme.TextPrimary,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = info.FilePath
            });

            string metaStr = FormatBytes(info.FileSizeBytes);
            if (info.Width > 0 && info.Height > 0) metaStr = string.Format("{0}x{1}  |  {2}", info.Width, info.Height, metaStr);
            if (info.DurationSeconds > 0.05) metaStr = string.Format("{0:0.0}s  |  {1}", info.DurationSeconds, metaStr);
            right.Children.Add(new TextBlock
            {
                Text = metaStr,
                Foreground = Theme.TextMuted,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 10.5,
                Margin = new Thickness(0, 2, 0, 4)
            });

            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal };
            actions.Children.Add(MakeItemActionBtn(IconKind.Play, "Open / Play", Theme.TextPrimary, delegate { OpenFileDefault(info.FilePath); }));
            actions.Children.Add(MakeItemActionBtn(IconKind.Copy, "Copy File to Clipboard (Paste in Slack/Discord/Explorer)", Theme.TextPrimary, delegate
            {
                try
                {
                    StringCollection sc = new StringCollection();
                    sc.Add(info.FilePath);
                    Clipboard.SetFileDropList(sc);
                    ShowToast("Copied to clipboard — press Ctrl+V to share!");
                }
                catch { }
            }));

            if (info.Extension == "MP4")
            {
                actions.Children.Add(MakeItemActionBtn(IconKind.Scissors, "Trim Video or Export to GIF", Theme.Accent, delegate
                {
                    TrimDialogWindow dlg = new TrimDialogWindow(this, info.FilePath, info.DurationSeconds);
                    dlg.ShowDialog();
                    if (!string.IsNullOrEmpty(dlg.ProducedFilePath))
                    {
                        ShowToast("Exported: " + Path.GetFileName(dlg.ProducedFilePath));
                        RefreshLibrary();
                    }
                }));
            }

            actions.Children.Add(MakeItemActionBtn(IconKind.Explorer, "Reveal in File Explorer", Theme.TextMuted, delegate
            {
                try { Process.Start("explorer.exe", "/select,\"" + info.FilePath + "\""); } catch { }
            }));
            actions.Children.Add(MakeItemActionBtn(IconKind.Trash, "Delete File", Theme.Primary, delegate
            {
                try
                {
                    if (File.Exists(info.FilePath)) File.Delete(info.FilePath);
                    RefreshLibrary();
                    ShowToast("Deleted " + Path.GetFileName(info.FilePath));
                }
                catch (Exception ex)
                {
                    ShowToast("Could not delete: " + ex.Message);
                }
            }));

            right.Children.Add(actions);
            Grid.SetColumn(right, 1);
            g.Children.Add(right);

            card.Child = g;
            return card;
        }

        private Button MakeItemActionBtn(IconKind icon, string tip, System.Windows.Media.Brush brush, Action onClick)
        {
            Button b = new Button
            {
                ToolTip = tip,
                Content = Theme.CreateIcon(icon, 12.5, brush),
                Padding = new Thickness(5, 4, 5, 4),
                Margin = new Thickness(0, 0, 3, 0)
            };
            b.Style = (Style)Application.Current.FindResource("IconFlatButton");
            b.Click += delegate { onClick(); };
            return b;
        }

        private void OpenFileDefault(string path)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(path);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                ShowToast("Open failed: " + ex.Message);
            }
        }

        private void OpenOutputFolder()
        {
            AppSettings.EnsureOutputDir(_settings.OutputDirectory);
            try { Process.Start("explorer.exe", "\"" + _settings.OutputDirectory + "\""); } catch { }
        }

        private void BrowseOutputFolder()
        {
            using (Forms.FolderBrowserDialog dlg = new Forms.FolderBrowserDialog())
            {
                dlg.Description = "Choose where LiteRec saves recordings & screenshots";
                dlg.SelectedPath = _settings.OutputDirectory;
                if (dlg.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                {
                    _settings.OutputDirectory = dlg.SelectedPath;
                    _settings.Save();
                    _outputPathText.Text = _settings.OutputDirectory;
                    _outputPathText.ToolTip = _settings.OutputDirectory;
                    RefreshLibrary();
                }
            }
        }

        private void ShowToast(string msg)
        {
            _toastText.Text = msg;
            _toastBanner.Visibility = Visibility.Visible;
            _toastTimer.Stop();
            _toastTimer.Start();
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            _trayIcon.Text = "LiteRec Screen Recorder";
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                _trayIcon.Icon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            }
            catch
            {
                _trayIcon.Icon = System.Drawing.SystemIcons.Application;
            }
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += delegate
            {
                Dispatcher.BeginInvoke((Action)delegate { Show(); WindowState = WindowState.Normal; Activate(); });
            };

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show LiteRec Studio", null, delegate { Dispatcher.BeginInvoke((Action)delegate { Show(); WindowState = WindowState.Normal; Activate(); }); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Start / Stop Recording (Ctrl+Shift+R)", null, delegate { Dispatcher.BeginInvoke((Action)ToggleStartStopRecording); });
            menu.Items.Add("Pause / Resume (Ctrl+Shift+P)", null, delegate { Dispatcher.BeginInvoke((Action)TogglePauseResume); });
            menu.Items.Add("Take Screenshot (Ctrl+Shift+S)", null, delegate { Dispatcher.BeginInvoke((Action)TakeInstantScreenshot); });
            menu.Items.Add("Open Captures Folder", null, delegate { Dispatcher.BeginInvoke((Action)OpenOutputFolder); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Exit LiteRec", null, delegate { Dispatcher.BeginInvoke((Action)delegate { _exitingApp = true; Close(); }); });
            _trayIcon.ContextMenuStrip = menu;
        }

        private void RegisterGlobalHotkeys()
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }
            uint mod = NativeMethods.MOD_CONTROL | NativeMethods.MOD_SHIFT | NativeMethods.MOD_NOREPEAT;
            NativeMethods.RegisterHotKey(hwnd, HK_REC, mod, 0x52);   // R
            NativeMethods.RegisterHotKey(hwnd, HK_PAUSE, mod, 0x50); // P
            NativeMethods.RegisterHotKey(hwnd, HK_DRAW, mod, 0x44);  // D
            NativeMethods.RegisterHotKey(hwnd, HK_SHOT, mod, 0x53);  // S
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == HK_REC) { ToggleStartStopRecording(); handled = true; }
                else if (id == HK_PAUSE) { TogglePauseResume(); handled = true; }
                else if (id == HK_DRAW) { ToggleDrawMode(); handled = true; }
                else if (id == HK_SHOT) { TakeInstantScreenshot(); handled = true; }
            }
            return IntPtr.Zero;
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_recorder.IsRecording)
            {
                _recorder.Stop();
            }
            if (!_exitingApp)
            {
                _exitingApp = true;
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _uiTimer.Stop();
            _previewTimer.Stop();
            _toastTimer.Stop();

            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.UnregisterHotKey(hwnd, HK_REC);
                NativeMethods.UnregisterHotKey(hwnd, HK_PAUSE);
                NativeMethods.UnregisterHotKey(hwnd, HK_DRAW);
                NativeMethods.UnregisterHotKey(hwnd, HK_SHOT);
            }
            if (_hwndSource != null) _hwndSource.RemoveHook(WndProc);

            if (_webcamWindow != null) { _webcamWindow.Close(); _webcamWindow = null; }
            if (_hudWindow != null) { _hudWindow.Close(); _hudWindow = null; }
            if (_regionBorder != null) { _regionBorder.Close(); _regionBorder = null; }
            if (_annotationWindow != null) { _annotationWindow.Close(); _annotationWindow = null; }
            if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); _trayIcon = null; }

            _recorder.Dispose();
            _inputTracker.Dispose();
            _audioEngine.Dispose();
            Application.Current.Shutdown();
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return string.Format("{0:0.0} KB", bytes / 1024.0);
            return string.Format("{0:0.00} MB", bytes / (1024.0 * 1024.0));
        }
    }
}
