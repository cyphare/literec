using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LiteRec
{
    public sealed class TrimDialogWindow : Window
    {
        private readonly string _sourcePath;
        private readonly double _totalDuration;
        private readonly Image _previewImage;
        private readonly Slider _startSlider;
        private readonly Slider _endSlider;
        private readonly TextBlock _startLabel;
        private readonly TextBlock _endLabel;
        private readonly TextBlock _rangeLabel;
        private readonly ComboBox _gifFpsCombo;
        private readonly ComboBox _gifWidthCombo;
        private readonly ProgressBar _progressBar;
        private readonly TextBlock _statusText;
        private readonly Button _trimBtn;
        private readonly Button _gifBtn;
        private readonly DispatcherTimer _scrubDebounce;
        private double _pendingScrubTime;
        private bool _updatingSliders;
        private bool _isBusy;

        public string ProducedFilePath { get; private set; }

        public TrimDialogWindow(Window owner, string mp4Path, double durationSeconds)
        {
            Owner = owner;
            _sourcePath = mp4Path;
            _totalDuration = Math.Max(0.2, durationSeconds);

            Title = "Trim & Export GIF — " + Path.GetFileName(mp4Path);
            Width = 680;
            Height = 490;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Bg;
            Foreground = Theme.TextPrimary;
            ResizeMode = ResizeMode.NoResize;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(240) }); // Preview
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });     // Sliders
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });     // GIF Options
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });     // Progress
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // 1. Preview Stage
            Border stage = new Border
            {
                Background = Brushes.Black,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true
            };
            _previewImage = new Image { Stretch = Stretch.Uniform };
            stage.Child = _previewImage;
            Grid.SetRow(stage, 0);
            root.Children.Add(stage);

            // 2. Trim Range Sliders
            Border trimCard = new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 10, 0, 8)
            };
            StackPanel trimStack = new StackPanel();

            Grid startRow = new Grid();
            startRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            startRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            startRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            startRow.Children.Add(new TextBlock { Text = "Start", Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            _startSlider = new Slider { Minimum = 0.0, Maximum = _totalDuration, Value = 0.0, Margin = new Thickness(6, 0, 8, 0) };
            Grid.SetColumn(_startSlider, 1);
            startRow.Children.Add(_startSlider);
            _startLabel = new TextBlock { Text = "00:00.0", Foreground = Theme.TextPrimary, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(_startLabel, 2);
            startRow.Children.Add(_startLabel);
            trimStack.Children.Add(startRow);

            Grid endRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            endRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            endRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            endRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
            endRow.Children.Add(new TextBlock { Text = "End", Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            _endSlider = new Slider { Minimum = 0.0, Maximum = _totalDuration, Value = _totalDuration, Margin = new Thickness(6, 0, 8, 0) };
            Grid.SetColumn(_endSlider, 1);
            endRow.Children.Add(_endSlider);
            _endLabel = new TextBlock { Text = FormatSec(_totalDuration), Foreground = Theme.TextPrimary, FontFamily = new FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(_endLabel, 2);
            endRow.Children.Add(_endLabel);
            trimStack.Children.Add(endRow);

            _rangeLabel = new TextBlock
            {
                Text = string.Format("Selected clip: {0} / Total: {1}", FormatSec(_totalDuration), FormatSec(_totalDuration)),
                Foreground = Theme.Accent,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                Margin = new Thickness(0, 6, 0, 0)
            };
            trimStack.Children.Add(_rangeLabel);

            trimCard.Child = trimStack;
            Grid.SetRow(trimCard, 1);
            root.Children.Add(trimCard);

            // 3. GIF Export Options Row
            StackPanel gifOpts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 2, 2, 8) };
            gifOpts.Children.Add(new TextBlock { Text = "GIF Export Settings:", Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(0, 0, 10, 0) });
            gifOpts.Children.Add(new TextBlock { Text = "FPS:", Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(0, 0, 4, 0) });
            _gifFpsCombo = new ComboBox { Width = 68, Margin = new Thickness(0, 0, 12, 0) };
            _gifFpsCombo.Items.Add("10");
            _gifFpsCombo.Items.Add("12");
            _gifFpsCombo.Items.Add("15");
            _gifFpsCombo.Items.Add("20");
            _gifFpsCombo.SelectedIndex = 1; // 12 FPS
            gifOpts.Children.Add(_gifFpsCombo);

            gifOpts.Children.Add(new TextBlock { Text = "Max Width:", Foreground = Theme.TextMuted, VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5, Margin = new Thickness(0, 0, 4, 0) });
            _gifWidthCombo = new ComboBox { Width = 96 };
            _gifWidthCombo.Items.Add("480 px");
            _gifWidthCombo.Items.Add("640 px");
            _gifWidthCombo.Items.Add("960 px");
            _gifWidthCombo.Items.Add("Native");
            _gifWidthCombo.SelectedIndex = 1; // 640 px
            gifOpts.Children.Add(_gifWidthCombo);
            Grid.SetRow(gifOpts, 2);
            root.Children.Add(gifOpts);

            // 4. Progress + Status
            StackPanel progPanel = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            _progressBar = new ProgressBar { Height = 6, Minimum = 0, Maximum = 100, Value = 0, Background = Theme.Elevated, Foreground = Theme.Accent, BorderThickness = new Thickness(0) };
            _statusText = new TextBlock { Text = "Drag Start or End to scrub frames.", Foreground = Theme.TextMuted, FontSize = 11.5, Margin = new Thickness(0, 4, 0, 0) };
            progPanel.Children.Add(_progressBar);
            progPanel.Children.Add(_statusText);
            Grid.SetRow(progPanel, 3);
            root.Children.Add(progPanel);

            // 5. Bottom Actions
            DockPanel bottom = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
            Button closeBtn = new Button { Content = "Close", Padding = new Thickness(14, 6, 14, 6) };
            closeBtn.Click += delegate { if (!_isBusy) Close(); };
            DockPanel.SetDock(closeBtn, Dock.Right);
            bottom.Children.Add(closeBtn);

            StackPanel actionBtns = new StackPanel { Orientation = Orientation.Horizontal };
            _trimBtn = new Button { Margin = new Thickness(0, 0, 8, 0) };
            _trimBtn.Style = (Style)Application.Current.FindResource("AccentButton");
            StackPanel trimBtnSp = new StackPanel { Orientation = Orientation.Horizontal };
            trimBtnSp.Children.Add(Theme.CreateIcon(IconKind.Scissors, 14, Brushes.White));
            trimBtnSp.Children.Add(new TextBlock { Text = "Save Trimmed MP4", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            _trimBtn.Content = trimBtnSp;
            _trimBtn.Click += OnSaveTrimClick;
            actionBtns.Children.Add(_trimBtn);

            _gifBtn = new Button();
            StackPanel gifBtnSp = new StackPanel { Orientation = Orientation.Horizontal };
            gifBtnSp.Children.Add(Theme.CreateIcon(IconKind.Gif, 14, Theme.TextPrimary));
            gifBtnSp.Children.Add(new TextBlock { Text = "Export Range as GIF", Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            _gifBtn.Content = gifBtnSp;
            _gifBtn.Click += OnExportGifClick;
            actionBtns.Children.Add(_gifBtn);

            bottom.Children.Add(actionBtns);
            Grid.SetRow(bottom, 4);
            root.Children.Add(bottom);

            Content = root;

            _scrubDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _scrubDebounce.Tick += delegate
            {
                _scrubDebounce.Stop();
                LoadPreviewFrame(_pendingScrubTime);
            };

            _startSlider.ValueChanged += delegate
            {
                if (_updatingSliders) return;
                _updatingSliders = true;
                if (_startSlider.Value > _endSlider.Value - 0.15)
                {
                    _startSlider.Value = Math.Max(0.0, _endSlider.Value - 0.15);
                }
                _updatingSliders = false;
                UpdateLabels();
                ScheduleScrub(_startSlider.Value);
            };

            _endSlider.ValueChanged += delegate
            {
                if (_updatingSliders) return;
                _updatingSliders = true;
                if (_endSlider.Value < _startSlider.Value + 0.15)
                {
                    _endSlider.Value = Math.Min(_totalDuration, _startSlider.Value + 0.15);
                }
                _updatingSliders = false;
                UpdateLabels();
                ScheduleScrub(_endSlider.Value);
            };

            Loaded += delegate { LoadPreviewFrame(0.0); };
        }

        private void UpdateLabels()
        {
            _startLabel.Text = FormatSec(_startSlider.Value);
            _endLabel.Text = FormatSec(_endSlider.Value);
            double span = Math.Max(0.0, _endSlider.Value - _startSlider.Value);
            _rangeLabel.Text = string.Format("Selected clip: {0} / Total: {1}", FormatSec(span), FormatSec(_totalDuration));
        }

        private void ScheduleScrub(double sec)
        {
            _pendingScrubTime = sec;
            _scrubDebounce.Stop();
            _scrubDebounce.Start();
        }

        private void LoadPreviewFrame(double sec)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                BitmapSource frame = MediaTools.ReadFrameAt(_sourcePath, sec);
                if (frame != null)
                {
                    Dispatcher.BeginInvoke((Action)delegate { _previewImage.Source = frame; });
                }
            });
        }

        private void OnSaveTrimClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            double s = _startSlider.Value;
            double en = _endSlider.Value;
            string dir = Path.GetDirectoryName(_sourcePath);
            string baseName = Path.GetFileNameWithoutExtension(_sourcePath);
            string outPath = Path.Combine(dir, string.Format("{0}_trim_{1:HHmmss}.mp4", baseName, DateTime.Now));

            SetBusy(true, "Trimming MP4 with hardware encoder...");
            Thread t = new Thread(delegate()
            {
                bool ok = MediaTools.TrimMp4(_sourcePath, outPath, s, en, delegate(double p)
                {
                    Dispatcher.BeginInvoke((Action)delegate { _progressBar.Value = p * 100.0; });
                });
                Dispatcher.BeginInvoke((Action)delegate
                {
                    SetBusy(false, ok ? ("Saved trimmed video: " + Path.GetFileName(outPath)) : "Trim failed. Ensure selected duration is valid.");
                    if (ok) ProducedFilePath = outPath;
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnExportGifClick(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            double s = _startSlider.Value;
            double en = _endSlider.Value;
            int gifFps = 12;
            int.TryParse((_gifFpsCombo.SelectedItem ?? "12").ToString(), out gifFps);
            int maxW = 640;
            string wText = (_gifWidthCombo.SelectedItem ?? "640 px").ToString();
            if (wText.StartsWith("480")) maxW = 480;
            else if (wText.StartsWith("960")) maxW = 960;
            else if (wText == "Native") maxW = 0;

            string dir = Path.GetDirectoryName(_sourcePath);
            string baseName = Path.GetFileNameWithoutExtension(_sourcePath);
            string outPath = Path.Combine(dir, string.Format("{0}_{1:HHmmss}.gif", baseName, DateTime.Now));

            SetBusy(true, "Encoding looping GIF...");
            Thread t = new Thread(delegate()
            {
                bool ok = MediaTools.ConvertMp4ToGif(_sourcePath, outPath, s, en, gifFps, maxW, delegate(double p)
                {
                    Dispatcher.BeginInvoke((Action)delegate { _progressBar.Value = p * 100.0; });
                });
                Dispatcher.BeginInvoke((Action)delegate
                {
                    SetBusy(false, ok ? ("Exported looping GIF: " + Path.GetFileName(outPath)) : "GIF export failed.");
                    if (ok) ProducedFilePath = outPath;
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SetBusy(bool busy, string msg)
        {
            _isBusy = busy;
            _trimBtn.IsEnabled = !busy;
            _gifBtn.IsEnabled = !busy;
            _startSlider.IsEnabled = !busy;
            _endSlider.IsEnabled = !busy;
            _statusText.Text = msg;
            if (!busy && _progressBar.Value < 100) _progressBar.Value = 0;
        }

        private static string FormatSec(double sec)
        {
            TimeSpan ts = TimeSpan.FromSeconds(Math.Max(0.0, sec));
            return string.Format("{0:00}:{1:00}.{2}", (int)ts.TotalMinutes, ts.Seconds, ts.Milliseconds / 100);
        }
    }
}
