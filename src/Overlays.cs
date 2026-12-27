using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace LiteRec
{
    public sealed class DesktopWindowInfo
    {
        public IntPtr Handle;
        public string Title;
        public System.Drawing.Rectangle Bounds;
        public BitmapSource Thumbnail;
    }

    public static class WindowEnumerator
    {
        public static List<DesktopWindowInfo> GetOpenWindows(bool includeThumbnails)
        {
            List<DesktopWindowInfo> result = new List<DesktopWindowInfo>();
            uint selfPid = (uint)Process.GetCurrentProcess().Id;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!NativeMethods.IsWindowVisible(hWnd) || NativeMethods.IsIconic(hWnd)) return true;

                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == selfPid) return true;

                int cloaked = 0;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
                {
                    return true;
                }

                int len = NativeMethods.GetWindowTextLength(hWnd);
                if (len <= 0) return true;
                StringBuilder sb = new StringBuilder(len + 1);
                NativeMethods.GetWindowText(hWnd, sb, sb.Capacity);
                string title = sb.ToString().Trim();
                if (string.IsNullOrEmpty(title) || title == "Program Manager") return true;

                NativeMethods.RECT r;
                if (NativeMethods.DwmGetWindowAttribute(hWnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(NativeMethods.RECT))) != 0)
                {
                    NativeMethods.GetWindowRect(hWnd, out r);
                }

                if (r.Width < 100 || r.Height < 70) return true;

                DesktopWindowInfo info = new DesktopWindowInfo();
                info.Handle = hWnd;
                info.Title = title;
                info.Bounds = new System.Drawing.Rectangle(r.Left, r.Top, r.Width, r.Height);
                if (includeThumbnails)
                {
                    try
                    {
                        BitmapSource raw = RecordingEngine.CaptureScreenBitmap(info.Bounds);
                        if (raw != null)
                        {
                            double scale = Math.Min(1.0, 140.0 / (double)Math.Max(1, info.Bounds.Width));
                            if (scale < 0.99)
                            {
                                TransformedBitmap tb = new TransformedBitmap(raw, new ScaleTransform(scale, scale));
                                tb.Freeze();
                                info.Thumbnail = tb;
                            }
                            else
                            {
                                info.Thumbnail = raw;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                result.Add(info);
                return true;
            }, IntPtr.Zero);

            return result;
        }
    }

    // =========================================================================
    // 1. Interactive Region Selector Overlay (Free + Aspect Presets + Live Px)
    // =========================================================================
    public sealed class RegionSelectorWindow : Window
    {
        private readonly Canvas _canvas;
        private readonly System.Windows.Shapes.Rectangle _dimTop;
        private readonly System.Windows.Shapes.Rectangle _dimBottom;
        private readonly System.Windows.Shapes.Rectangle _dimLeft;
        private readonly System.Windows.Shapes.Rectangle _dimRight;
        private readonly Border _selBox;
        private readonly Border _sizeBadge;
        private readonly TextBlock _sizeText;
        private readonly Line _gridV1, _gridV2, _gridH1, _gridH2;
        private readonly Border _topBar;

        private bool _isDragging;
        private bool _isMoving;
        private System.Windows.Point _dragStart;
        private System.Windows.Point _moveOffset;
        private Rect _selRect; // in Window DIP coordinates
        private double _aspectLock; // 0 = free
        private double _dpiX = 1.0;
        private double _dpiY = 1.0;
        private int _virtPxX;
        private int _virtPxY;

        public System.Drawing.Rectangle SelectedPhysicalBounds { get; private set; }
        public bool Confirmed { get; private set; }

        public RegionSelectorWindow(System.Drawing.Rectangle initialBounds)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.Cross;

            _virtPxX = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            _virtPxY = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int virtW = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int virtH = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);

            Left = _virtPxX;
            Top = _virtPxY;
            Width = virtW;
            Height = virtH;

            _canvas = new Canvas();
            _canvas.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));

            SolidColorBrush dimBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(148, 8, 12, 20));
            _dimTop = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimBottom = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimLeft = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };
            _dimRight = new System.Windows.Shapes.Rectangle { Fill = dimBrush, IsHitTestVisible = false };

            _canvas.Children.Add(_dimTop);
            _canvas.Children.Add(_dimBottom);
            _canvas.Children.Add(_dimLeft);
            _canvas.Children.Add(_dimRight);

            // Rule of thirds guides
            SolidColorBrush guideBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(100, 255, 255, 255));
            DoubleCollection dash = new DoubleCollection { 4, 4 };
            _gridV1 = new Line { Stroke = guideBrush, StrokeThickness = 1, StrokeDashArray = dash, IsHitTestVisible = false };
            _gridV2 = new Line { Stroke = guideBrush, StrokeThickness = 1, StrokeDashArray = dash, IsHitTestVisible = false };
            _gridH1 = new Line { Stroke = guideBrush, StrokeThickness = 1, StrokeDashArray = dash, IsHitTestVisible = false };
            _gridH2 = new Line { Stroke = guideBrush, StrokeThickness = 1, StrokeDashArray = dash, IsHitTestVisible = false };
            _canvas.Children.Add(_gridV1);
            _canvas.Children.Add(_gridV2);
            _canvas.Children.Add(_gridH1);
            _canvas.Children.Add(_gridH2);

            _selBox = new Border();
            _selBox.BorderBrush = Theme.Primary;
            _selBox.BorderThickness = new Thickness(2);
            _selBox.Background = Brushes.Transparent;
            _selBox.IsHitTestVisible = false;
            _canvas.Children.Add(_selBox);

            _sizeText = new TextBlock
            {
                Foreground = Theme.TextPrimary,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold
            };
            _sizeBadge = new Border
            {
                Background = Theme.Bg,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                Child = _sizeText,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(_sizeBadge);

            // Floating Top Preset & Action Bar
            _topBar = BuildPresetBar();
            _canvas.Children.Add(_topBar);

            Content = _canvas;

            Loaded += delegate
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    _dpiX = src.CompositionTarget.TransformToDevice.M11;
                    _dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
                Left = _virtPxX / _dpiX;
                Top = _virtPxY / _dpiY;
                Width = virtW / _dpiX;
                Height = virtH / _dpiY;

                Canvas.SetLeft(_topBar, Math.Max(12, (Width - 680) / 2.0));
                Canvas.SetTop(_topBar, 14);

                if (initialBounds.Width >= 80 && initialBounds.Height >= 60)
                {
                    _selRect = new Rect(
                        (initialBounds.X - _virtPxX) / _dpiX,
                        (initialBounds.Y - _virtPxY) / _dpiY,
                        initialBounds.Width / _dpiX,
                        initialBounds.Height / _dpiY);
                }
                else
                {
                    double w = Math.Min(800, Width * 0.6);
                    double h = Math.Min(450, Height * 0.6);
                    _selRect = new Rect((Width - w) / 2.0, (Height - h) / 2.0, w, h);
                }
                UpdateVisuals();
            };

            MouseLeftButtonDown += OnMouseDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseUp;
            KeyDown += OnKeyDown;
        }

        private Border BuildPresetBar()
        {
            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(MakePresetBtn("Free", 0, 0, 0));
            sp.Children.Add(MakePresetBtn("16:9", 16.0 / 9.0, 0, 0));
            sp.Children.Add(MakePresetBtn("4:3", 4.0 / 3.0, 0, 0));
            sp.Children.Add(MakePresetBtn("1:1", 1.0, 0, 0));
            sp.Children.Add(MakePresetBtn("9:16", 9.0 / 16.0, 0, 0));
            sp.Children.Add(MakePresetBtn("1280x720", 0, 1280, 720));
            sp.Children.Add(MakePresetBtn("800x600", 0, 800, 600));

            Button okBtn = new Button { Content = "Confirm (Enter)", Margin = new Thickness(8, 0, 4, 0), Padding = new Thickness(10, 4, 10, 4) };
            okBtn.Style = (Style)Application.Current.FindResource("PrimaryRecordButton");
            okBtn.Click += delegate { ConfirmSelection(); };
            sp.Children.Add(okBtn);

            Button cancelBtn = new Button { Content = "Cancel (Esc)", Padding = new Thickness(8, 4, 8, 4) };
            cancelBtn.Click += delegate { Confirmed = false; Close(); };
            sp.Children.Add(cancelBtn);

            return new Border
            {
                Background = Theme.Surface,
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 5, 8, 5),
                Child = sp,
                Cursor = Cursors.Arrow
            };
        }

        private Button MakePresetBtn(string label, double aspect, int fixedW, int fixedH)
        {
            Button btn = new Button { Content = label, Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(8, 4, 8, 4), FontSize = 11.5 };
            btn.Click += delegate
            {
                _aspectLock = aspect;
                if (fixedW > 0 && fixedH > 0)
                {
                    double dw = Math.Min(Width - 20, fixedW / _dpiX);
                    double dh = Math.Min(Height - 20, fixedH / _dpiY);
                    _selRect = new Rect((Width - dw) / 2.0, (Height - dh) / 2.0, dw, dh);
                    UpdateVisuals();
                }
                else if (aspect > 0.0 && _selRect.Width > 40)
                {
                    double newH = _selRect.Width / aspect;
                    if (newH > Height - 40)
                    {
                        newH = Height - 40;
                        _selRect.Width = newH * aspect;
                    }
                    _selRect.Height = newH;
                    UpdateVisuals();
                }
            };
            return btn;
        }

        private void OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ConfirmSelection();
                return;
            }
            System.Windows.Point pt = e.GetPosition(_canvas);
            if (_selRect.Contains(pt) && _selRect.Width > 20 && _selRect.Height > 20)
            {
                _isMoving = true;
                _moveOffset = new System.Windows.Point(pt.X - _selRect.X, pt.Y - _selRect.Y);
            }
            else
            {
                _isDragging = true;
                _dragStart = pt;
                _selRect = new Rect(pt.X, pt.Y, 1, 1);
            }
            CaptureMouse();
            UpdateVisuals();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            System.Windows.Point pt = e.GetPosition(_canvas);
            if (_isMoving)
            {
                double nx = Math.Max(0, Math.Min(Width - _selRect.Width, pt.X - _moveOffset.X));
                double ny = Math.Max(0, Math.Min(Height - _selRect.Height, pt.Y - _moveOffset.Y));
                _selRect = new Rect(nx, ny, _selRect.Width, _selRect.Height);
                UpdateVisuals();
            }
            else if (_isDragging)
            {
                double x = Math.Min(_dragStart.X, pt.X);
                double y = Math.Min(_dragStart.Y, pt.Y);
                double w = Math.Abs(pt.X - _dragStart.X);
                double h = Math.Abs(pt.Y - _dragStart.Y);
                if (_aspectLock > 0.0 && w > 10)
                {
                    h = w / _aspectLock;
                    if (pt.Y < _dragStart.Y) y = _dragStart.Y - h;
                }
                _selRect = new Rect(Math.Max(0, x), Math.Max(0, y), Math.Min(Width - x, w), Math.Min(Height - y, h));
                UpdateVisuals();
            }
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            _isDragging = false;
            _isMoving = false;
            ReleaseMouseCapture();
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Confirmed = false;
                Close();
            }
            else if (e.Key == Key.Enter)
            {
                ConfirmSelection();
            }
        }

        private void ConfirmSelection()
        {
            int px = (int)Math.Round(_selRect.X * _dpiX) + _virtPxX;
            int py = (int)Math.Round(_selRect.Y * _dpiY) + _virtPxY;
            int pw = Math.Max(64, ((int)Math.Round(_selRect.Width * _dpiX)) & ~1);
            int ph = Math.Max(64, ((int)Math.Round(_selRect.Height * _dpiY)) & ~1);
            SelectedPhysicalBounds = new System.Drawing.Rectangle(px, py, pw, ph);
            Confirmed = true;
            Close();
        }

        private void UpdateVisuals()
        {
            double x = Math.Max(0, _selRect.X);
            double y = Math.Max(0, _selRect.Y);
            double w = Math.Max(2, _selRect.Width);
            double h = Math.Max(2, _selRect.Height);

            Canvas.SetLeft(_dimTop, 0); Canvas.SetTop(_dimTop, 0);
            _dimTop.Width = Width; _dimTop.Height = y;

            Canvas.SetLeft(_dimBottom, 0); Canvas.SetTop(_dimBottom, y + h);
            _dimBottom.Width = Width; _dimBottom.Height = Math.Max(0, Height - (y + h));

            Canvas.SetLeft(_dimLeft, 0); Canvas.SetTop(_dimLeft, y);
            _dimLeft.Width = x; _dimLeft.Height = h;

            Canvas.SetLeft(_dimRight, x + w); Canvas.SetTop(_dimRight, y);
            _dimRight.Width = Math.Max(0, Width - (x + w)); _dimRight.Height = h;

            Canvas.SetLeft(_selBox, x); Canvas.SetTop(_selBox, y);
            _selBox.Width = w; _selBox.Height = h;

            _gridV1.X1 = _gridV1.X2 = x + w / 3.0; _gridV1.Y1 = y; _gridV1.Y2 = y + h;
            _gridV2.X1 = _gridV2.X2 = x + 2.0 * w / 3.0; _gridV2.Y1 = y; _gridV2.Y2 = y + h;
            _gridH1.Y1 = _gridH1.Y2 = y + h / 3.0; _gridH1.X1 = x; _gridH1.X2 = x + w;
            _gridH2.Y1 = _gridH2.Y2 = y + 2.0 * h / 3.0; _gridH2.X1 = x; _gridH2.X2 = x + w;

            int pxW = Math.Max(64, ((int)Math.Round(w * _dpiX)) & ~1);
            int pxH = Math.Max(64, ((int)Math.Round(h * _dpiY)) & ~1);
            _sizeText.Text = string.Format("{0} x {1} px  (Drag inside to move, Enter to confirm)", pxW, pxH);
            Canvas.SetLeft(_sizeBadge, Math.Min(Width - 320, Math.Max(8, x)));
            Canvas.SetTop(_sizeBadge, y > 40 ? (y - 30) : (y + h + 8));
        }
    }

    // =========================================================================
    // 2. Window Picker Modal
    // =========================================================================
    public sealed class WindowPickerDialog : Window
    {
        public DesktopWindowInfo SelectedWindow { get; private set; }

        public WindowPickerDialog(Window owner)
        {
            Owner = owner;
            Title = "Select Application Window";
            Width = 560;
            Height = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Bg;
            Foreground = Theme.TextPrimary;
            ResizeMode = ResizeMode.NoResize;

            Grid root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock hdr = new TextBlock
            {
                Text = "Pick an open window to record",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Theme.TextPrimary,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel listPanel = new StackPanel();
            List<DesktopWindowInfo> windows = WindowEnumerator.GetOpenWindows(true);
            for (int i = 0; i < windows.Count; i++)
            {
                DesktopWindowInfo item = windows[i];
                Border card = new Border
                {
                    Background = Theme.Surface,
                    BorderBrush = Theme.Border,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(8),
                    Margin = new Thickness(0, 0, 4, 8),
                    Cursor = Cursors.Hand
                };
                card.MouseEnter += delegate { card.Background = Theme.Elevated; card.BorderBrush = Theme.Accent; };
                card.MouseLeave += delegate { card.Background = Theme.Surface; card.BorderBrush = Theme.Border; };
                card.MouseLeftButtonUp += delegate
                {
                    SelectedWindow = item;
                    DialogResult = true;
                    Close();
                };

                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                Border thumbWrap = new Border
                {
                    Width = 100,
                    Height = 62,
                    CornerRadius = new CornerRadius(5),
                    Background = Theme.Bg,
                    ClipToBounds = true
                };
                if (item.Thumbnail != null)
                {
                    thumbWrap.Child = new System.Windows.Controls.Image { Source = item.Thumbnail, Stretch = Stretch.UniformToFill };
                }
                Grid.SetColumn(thumbWrap, 0);
                g.Children.Add(thumbWrap);

                StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
                meta.Children.Add(new TextBlock
                {
                    Text = item.Title,
                    Foreground = Theme.TextPrimary,
                    FontWeight = FontWeights.SemiBold,
                    FontSize = 12.5,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                meta.Children.Add(new TextBlock
                {
                    Text = string.Format("{0} x {1} px  at ({2}, {3})", item.Bounds.Width, item.Bounds.Height, item.Bounds.X, item.Bounds.Y),
                    Foreground = Theme.TextMuted,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    FontSize = 11,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                Grid.SetColumn(meta, 1);
                g.Children.Add(meta);
                card.Child = g;
                listPanel.Children.Add(card);
            }

            if (windows.Count == 0)
            {
                listPanel.Children.Add(new TextBlock
                {
                    Text = "No other visible application windows were detected.",
                    Foreground = Theme.TextMuted,
                    Margin = new Thickness(0, 20, 0, 0)
                });
            }

            sv.Content = listPanel;
            Grid.SetRow(sv, 1);
            root.Children.Add(sv);

            Button cancel = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(14, 6, 14, 6) };
            cancel.Click += delegate { DialogResult = false; Close(); };
            Grid.SetRow(cancel, 2);
            root.Children.Add(cancel);

            Content = root;
        }
    }

    // =========================================================================
    // 3. Click-Through Capture-Invisible Region Border Frame
    // =========================================================================
    public sealed class RegionBorderWindow : Window
    {
        private readonly Border _border;

        public RegionBorderWindow(System.Drawing.Rectangle physicalBounds)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            IsHitTestVisible = false;

            _border = new Border
            {
                BorderBrush = Theme.Primary,
                BorderThickness = new Thickness(2.5),
                CornerRadius = new CornerRadius(2),
                Background = Brushes.Transparent
            };
            Content = _border;

            Loaded += delegate
            {
                double dx = 1.0, dy = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dx = src.CompositionTarget.TransformToDevice.M11;
                    dy = src.CompositionTarget.TransformToDevice.M22;
                }
                Left = (physicalBounds.X / dx) - 3;
                Top = (physicalBounds.Y / dy) - 3;
                Width = (physicalBounds.Width / dx) + 6;
                Height = (physicalBounds.Height / dy) + 6;
            };
        }

        public void SetPausedVisual(bool paused)
        {
            _border.BorderBrush = paused ? Theme.Warning : Theme.Primary;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }
    }

    // =========================================================================
    // 4. Countdown Overlay (Excluded From Capture)
    // =========================================================================
    public sealed class CountdownOverlayWindow : Window
    {
        private readonly TextBlock _numText;
        private readonly DispatcherTimer _timer;
        private int _remaining;
        public bool Cancelled { get; private set; }

        public CountdownOverlayWindow(int seconds)
        {
            _remaining = Math.Max(1, seconds);
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            Width = 170;
            Height = 170;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _numText = new TextBlock
            {
                Text = _remaining.ToString(),
                FontSize = 68,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            StackPanel sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(_numText);
            sp.Children.Add(new TextBlock
            {
                Text = "ESC TO CANCEL",
                FontSize = 10,
                Foreground = Theme.TextMuted,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, -4, 0, 0)
            });

            Content = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(228, 11, 15, 23)),
                BorderBrush = Theme.Primary,
                BorderThickness = new Thickness(2.5),
                CornerRadius = new CornerRadius(85),
                Child = sp
            };

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Escape)
                {
                    Cancelled = true;
                    _timer.Stop();
                    Close();
                }
            };

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += delegate
            {
                _remaining--;
                if (_remaining <= 0)
                {
                    _timer.Stop();
                    Close();
                }
                else
                {
                    _numText.Text = _remaining.ToString();
                }
            };
            Loaded += delegate { _timer.Start(); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }
    }

    // =========================================================================
    // 5. Live On-Screen Annotation Canvas + Capture-Invisible Tool Palette
    // =========================================================================
    public enum DrawToolKind { Pen, Highlighter, Arrow, Rectangle, Ellipse }

    public sealed class AnnotationToolbarWindow : Window
    {
        public event Action<DrawToolKind> ToolChanged;
        public event Action<System.Windows.Media.Color> ColorChanged;
        public event Action UndoClicked;
        public event Action ClearClicked;
        public event Action DoneClicked;

        public AnnotationToolbarWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Left = Math.Max(40, (SystemParameters.PrimaryScreenWidth - 520) / 2.0);
            Top = 16;

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(MakeToolBtn(IconKind.Pen, "Freehand Pen", DrawToolKind.Pen));
            sp.Children.Add(MakeToolBtn(IconKind.Highlighter, "Highlighter", DrawToolKind.Highlighter));
            sp.Children.Add(MakeToolBtn(IconKind.Arrow, "Arrow", DrawToolKind.Arrow));
            sp.Children.Add(MakeToolBtn(IconKind.Rect, "Rectangle", DrawToolKind.Rectangle));
            sp.Children.Add(MakeToolBtn(IconKind.Circle, "Ellipse", DrawToolKind.Ellipse));

            sp.Children.Add(new Border { Width = 1, Height = 20, Background = Theme.Border, Margin = new Thickness(6, 0, 6, 0) });

            string[] colors = new string[] { "#EF4444", "#F59E0B", "#10B981", "#3B82F6", "#F8FAFC" };
            for (int i = 0; i < colors.Length; i++)
            {
                System.Windows.Media.Color c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colors[i]);
                Button swatch = new Button
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(2, 0, 2, 0),
                    Padding = new Thickness(0),
                    Cursor = Cursors.Hand,
                    Content = new Ellipse { Width = 14, Height = 14, Fill = new SolidColorBrush(c) }
                };
                swatch.Style = (Style)Application.Current.FindResource("IconFlatButton");
                swatch.Click += delegate
                {
                    Action<System.Windows.Media.Color> cb = ColorChanged;
                    if (cb != null) cb(c);
                };
                sp.Children.Add(swatch);
            }

            sp.Children.Add(new Border { Width = 1, Height = 20, Background = Theme.Border, Margin = new Thickness(6, 0, 6, 0) });

            Button undoBtn = new Button { ToolTip = "Undo (Ctrl+Z)", Content = Theme.CreateIcon(IconKind.Undo, 14, Theme.TextPrimary), Margin = new Thickness(2, 0, 2, 0) };
            undoBtn.Style = (Style)Application.Current.FindResource("IconFlatButton");
            undoBtn.Click += delegate { Action cb = UndoClicked; if (cb != null) cb(); };
            sp.Children.Add(undoBtn);

            Button clearBtn = new Button { ToolTip = "Clear All Drawings", Content = Theme.CreateIcon(IconKind.Trash, 14, Theme.Primary), Margin = new Thickness(2, 0, 4, 0) };
            clearBtn.Style = (Style)Application.Current.FindResource("IconFlatButton");
            clearBtn.Click += delegate { Action cb = ClearClicked; if (cb != null) cb(); };
            sp.Children.Add(clearBtn);

            Button doneBtn = new Button { Content = "Done (Esc)", Padding = new Thickness(10, 4, 10, 4), FontSize = 11.5 };
            doneBtn.Style = (Style)Application.Current.FindResource("AccentButton");
            doneBtn.Click += delegate { Action cb = DoneClicked; if (cb != null) cb(); };
            sp.Children.Add(doneBtn);

            Border wrap = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 19, 25, 38)),
                BorderBrush = Theme.Accent,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 5, 8, 5),
                Child = sp
            };
            wrap.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.OriginalSource == wrap) { try { DragMove(); } catch { } }
            };
            Content = wrap;
        }

        private Button MakeToolBtn(IconKind icon, string tip, DrawToolKind kind)
        {
            Button b = new Button
            {
                ToolTip = tip,
                Content = Theme.CreateIcon(icon, 15, Theme.TextPrimary),
                Margin = new Thickness(2, 0, 2, 0)
            };
            b.Style = (Style)Application.Current.FindResource("IconFlatButton");
            b.Click += delegate
            {
                Action<DrawToolKind> cb = ToolChanged;
                if (cb != null) cb(kind);
            };
            return b;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }
    }

    public sealed class AnnotationOverlayWindow : Window
    {
        private readonly Canvas _canvas;
        private readonly List<List<UIElement>> _undoStack;
        private AnnotationToolbarWindow _toolbar;
        private DrawToolKind _tool;
        private System.Windows.Media.Color _color;
        private bool _isDrawInteractive;
        private bool _isDrawing;
        private System.Windows.Point _startPt;
        private Polyline _currentPolyline;
        private Shape _currentShape;
        private List<UIElement> _currentGroup;

        public bool IsDrawInteractive { get { return _isDrawInteractive; } }
        public event Action<bool> DrawModeChanged;

        public AnnotationOverlayWindow()
        {
            _undoStack = new List<List<UIElement>>();
            _tool = DrawToolKind.Pen;
            _color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#EF4444");

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            int vx = NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN);
            int vy = NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN);
            int vw = NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN);
            int vh = NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN);
            Left = vx; Top = vy; Width = vw; Height = vh;

            _canvas = new Canvas { Background = Brushes.Transparent };
            Content = _canvas;

            Loaded += delegate
            {
                double dx = 1.0, dy = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dx = src.CompositionTarget.TransformToDevice.M11;
                    dy = src.CompositionTarget.TransformToDevice.M22;
                }
                Left = vx / dx; Top = vy / dy; Width = vw / dx; Height = vh / dy;
            };

            MouseLeftButtonDown += OnDown;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnUp;
            KeyDown += OnKey;
            Closed += delegate { if (_toolbar != null) { _toolbar.Close(); _toolbar = null; } };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            SetInteractiveMode(false);
        }

        public void SetInteractiveMode(bool interactive)
        {
            _isDrawInteractive = interactive;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
                if (interactive)
                {
                    NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, (ex & ~NativeMethods.WS_EX_TRANSPARENT) | NativeMethods.WS_EX_TOOLWINDOW);
                    _canvas.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
                    Cursor = Cursors.Pen;
                    Activate();
                }
                else
                {
                    NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_TOOLWINDOW);
                    _canvas.Background = Brushes.Transparent;
                    Cursor = Cursors.Arrow;
                }
            }

            if (interactive)
            {
                if (_toolbar == null)
                {
                    _toolbar = new AnnotationToolbarWindow();
                    _toolbar.ToolChanged += delegate(DrawToolKind t) { _tool = t; };
                    _toolbar.ColorChanged += delegate(System.Windows.Media.Color c) { _color = c; };
                    _toolbar.UndoClicked += UndoLast;
                    _toolbar.ClearClicked += ClearAll;
                    _toolbar.DoneClicked += delegate { SetInteractiveMode(false); };
                }
                _toolbar.Show();
            }
            else if (_toolbar != null)
            {
                _toolbar.Hide();
            }

            Action<bool> cb = DrawModeChanged;
            if (cb != null) cb(interactive);
        }

        public void UndoLast()
        {
            if (_undoStack.Count == 0) return;
            List<UIElement> last = _undoStack[_undoStack.Count - 1];
            _undoStack.RemoveAt(_undoStack.Count - 1);
            for (int i = 0; i < last.Count; i++)
            {
                _canvas.Children.Remove(last[i]);
            }
        }

        public void ClearAll()
        {
            _canvas.Children.Clear();
            _undoStack.Clear();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SetInteractiveMode(false);
            }
            else if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                UndoLast();
            }
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (!_isDrawInteractive) return;
            _isDrawing = true;
            _startPt = e.GetPosition(_canvas);
            _currentGroup = new List<UIElement>();

            if (_tool == DrawToolKind.Pen || _tool == DrawToolKind.Highlighter)
            {
                System.Windows.Media.Color c = (_tool == DrawToolKind.Highlighter)
                    ? System.Windows.Media.Color.FromArgb(115, _color.R, _color.G, _color.B)
                    : _color;
                _currentPolyline = new Polyline
                {
                    Stroke = new SolidColorBrush(c),
                    StrokeThickness = (_tool == DrawToolKind.Highlighter) ? 18.0 : 3.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round
                };
                _currentPolyline.Points.Add(_startPt);
                _canvas.Children.Add(_currentPolyline);
                _currentGroup.Add(_currentPolyline);
            }
            else if (_tool == DrawToolKind.Rectangle)
            {
                System.Windows.Shapes.Rectangle r = new System.Windows.Shapes.Rectangle
                {
                    Stroke = new SolidColorBrush(_color),
                    StrokeThickness = 3.2,
                    RadiusX = 3,
                    RadiusY = 3
                };
                Canvas.SetLeft(r, _startPt.X);
                Canvas.SetTop(r, _startPt.Y);
                _currentShape = r;
                _canvas.Children.Add(r);
                _currentGroup.Add(r);
            }
            else if (_tool == DrawToolKind.Ellipse)
            {
                Ellipse el = new Ellipse
                {
                    Stroke = new SolidColorBrush(_color),
                    StrokeThickness = 3.2
                };
                Canvas.SetLeft(el, _startPt.X);
                Canvas.SetTop(el, _startPt.Y);
                _currentShape = el;
                _canvas.Children.Add(el);
                _currentGroup.Add(el);
            }
            else if (_tool == DrawToolKind.Arrow)
            {
                Line shaft = new Line
                {
                    Stroke = new SolidColorBrush(_color),
                    StrokeThickness = 3.5,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    X1 = _startPt.X,
                    Y1 = _startPt.Y,
                    X2 = _startPt.X,
                    Y2 = _startPt.Y
                };
                Polygon head = new Polygon { Fill = new SolidColorBrush(_color) };
                _currentShape = shaft;
                _canvas.Children.Add(shaft);
                _canvas.Children.Add(head);
                _currentGroup.Add(shaft);
                _currentGroup.Add(head);
            }
            CaptureMouse();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_isDrawing) return;
            System.Windows.Point pt = e.GetPosition(_canvas);
            if (_tool == DrawToolKind.Pen || _tool == DrawToolKind.Highlighter)
            {
                if (_currentPolyline != null) _currentPolyline.Points.Add(pt);
            }
            else if (_tool == DrawToolKind.Rectangle || _tool == DrawToolKind.Ellipse)
            {
                if (_currentShape != null)
                {
                    double x = Math.Min(_startPt.X, pt.X);
                    double y = Math.Min(_startPt.Y, pt.Y);
                    Canvas.SetLeft(_currentShape, x);
                    Canvas.SetTop(_currentShape, y);
                    _currentShape.Width = Math.Max(2, Math.Abs(pt.X - _startPt.X));
                    _currentShape.Height = Math.Max(2, Math.Abs(pt.Y - _startPt.Y));
                }
            }
            else if (_tool == DrawToolKind.Arrow && _currentGroup != null && _currentGroup.Count == 2)
            {
                Line shaft = _currentGroup[0] as Line;
                Polygon head = _currentGroup[1] as Polygon;
                if (shaft != null && head != null)
                {
                    shaft.X2 = pt.X;
                    shaft.Y2 = pt.Y;
                    double angle = Math.Atan2(pt.Y - _startPt.Y, pt.X - _startPt.X);
                    double headLen = 14.0;
                    double a1 = angle + Math.PI * 0.82;
                    double a2 = angle - Math.PI * 0.82;
                    head.Points = new PointCollection
                    {
                        pt,
                        new System.Windows.Point(pt.X + headLen * Math.Cos(a1), pt.Y + headLen * Math.Sin(a1)),
                        new System.Windows.Point(pt.X + headLen * Math.Cos(a2), pt.Y + headLen * Math.Sin(a2))
                    };
                }
            }
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDrawing) return;
            _isDrawing = false;
            ReleaseMouseCapture();
            if (_currentGroup != null && _currentGroup.Count > 0)
            {
                _undoStack.Add(_currentGroup);
            }
            _currentGroup = null;
            _currentPolyline = null;
            _currentShape = null;
        }
    }

    // =========================================================================
    // 6. Floating Capture-Invisible Recording Mini-HUD
    // =========================================================================
    public sealed class RecordingHudWindow : Window
    {
        private readonly Ellipse _recDot;
        private readonly TextBlock _timerText;
        private readonly TextBlock _fpsText;
        private readonly Button _pauseBtn;
        private readonly Button _drawBtn;
        private readonly Button _micBtn;
        private bool _isPaused;
        private bool _isMicMuted;
        private bool _isDrawing;
        private bool _pulseOn;

        public event Action PauseResumeClicked;
        public event Action StopClicked;
        public event Action DrawToggleClicked;
        public event Action MicMuteToggleClicked;
        public event Action WebcamToggleClicked;
        public event Action HideHudClicked;

        public RecordingHudWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;

            Rect work = SystemParameters.WorkArea;
            Left = Math.Max(20, (work.Width - 360) / 2.0);
            Top = Math.Max(20, work.Bottom - 62);

            StackPanel sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _recDot = new Ellipse { Width = 10, Height = 10, Fill = Theme.Primary, Margin = new Thickness(4, 0, 8, 0) };
            sp.Children.Add(_recDot);

            _timerText = new TextBlock
            {
                Text = "00:00:00",
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Foreground = Theme.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            sp.Children.Add(_timerText);

            _fpsText = new TextBlock
            {
                Text = "30 fps",
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                FontSize = 10.5,
                Foreground = Theme.TextMuted,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            sp.Children.Add(_fpsText);

            sp.Children.Add(new Border { Width = 1, Height = 20, Background = Theme.Border, Margin = new Thickness(0, 0, 6, 0) });

            _pauseBtn = MakeHudBtn(IconKind.Pause, "Pause / Resume (Ctrl+Shift+P)", Theme.TextPrimary);
            _pauseBtn.Click += delegate { Action cb = PauseResumeClicked; if (cb != null) cb(); };
            sp.Children.Add(_pauseBtn);

            Button stopBtn = new Button
            {
                ToolTip = "Stop & Save (Ctrl+Shift+R)",
                Margin = new Thickness(4, 0, 4, 0),
                Padding = new Thickness(10, 5, 10, 5),
                Content = Theme.CreateIcon(IconKind.Stop, 13, Brushes.White)
            };
            stopBtn.Style = (Style)Application.Current.FindResource("PrimaryRecordButton");
            stopBtn.Click += delegate { Action cb = StopClicked; if (cb != null) cb(); };
            sp.Children.Add(stopBtn);

            sp.Children.Add(new Border { Width = 1, Height = 20, Background = Theme.Border, Margin = new Thickness(4, 0, 4, 0) });

            _drawBtn = MakeHudBtn(IconKind.Pen, "Draw / Annotate Screen (Ctrl+Shift+D)", Theme.TextPrimary);
            _drawBtn.Click += delegate { Action cb = DrawToggleClicked; if (cb != null) cb(); };
            sp.Children.Add(_drawBtn);

            _micBtn = MakeHudBtn(IconKind.Mic, "Mute / Unmute Mic", Theme.TextPrimary);
            _micBtn.Click += delegate { Action cb = MicMuteToggleClicked; if (cb != null) cb(); };
            sp.Children.Add(_micBtn);

            Button camBtn = MakeHudBtn(IconKind.Webcam, "Toggle Webcam Overlay", Theme.TextPrimary);
            camBtn.Click += delegate { Action cb = WebcamToggleClicked; if (cb != null) cb(); };
            sp.Children.Add(camBtn);

            Button hideBtn = MakeHudBtn(IconKind.Hide, "Hide HUD (Control via Tray / Hotkeys)", Theme.TextMuted);
            hideBtn.Click += delegate { Action cb = HideHudClicked; if (cb != null) cb(); };
            sp.Children.Add(hideBtn);

            Border pill = new Border
            {
                Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(242, 11, 15, 23)),
                BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 6, 8, 6),
                Child = sp
            };
            pill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (e.ButtonState == MouseButtonState.Pressed) { try { DragMove(); } catch { } }
            };
            Content = pill;
        }

        private Button MakeHudBtn(IconKind icon, string tip, System.Windows.Media.Brush brush)
        {
            Button b = new Button
            {
                ToolTip = tip,
                Content = Theme.CreateIcon(icon, 14, brush),
                Margin = new Thickness(2, 0, 2, 0)
            };
            b.Style = (Style)Application.Current.FindResource("IconFlatButton");
            return b;
        }

        public void UpdateTelemetry(TimeSpan elapsed, double fps, bool paused)
        {
            _isPaused = paused;
            _timerText.Text = string.Format("{0:00}:{1:00}:{2:00}", (int)elapsed.TotalHours, elapsed.Minutes, elapsed.Seconds);
            _fpsText.Text = paused ? "PAUSED" : string.Format("{0:0} fps", fps);
            _pulseOn = !_pulseOn;
            if (paused)
            {
                _recDot.Fill = Theme.Warning;
                _recDot.Opacity = 1.0;
                _pauseBtn.Content = Theme.CreateIcon(IconKind.Play, 14, Theme.Success);
            }
            else
            {
                _recDot.Fill = Theme.Primary;
                _recDot.Opacity = _pulseOn ? 1.0 : 0.35;
                _pauseBtn.Content = Theme.CreateIcon(IconKind.Pause, 14, Theme.TextPrimary);
            }
        }

        public void SetMicMuted(bool muted)
        {
            _isMicMuted = muted;
            _micBtn.Content = Theme.CreateIcon(muted ? IconKind.MicOff : IconKind.Mic, 14, muted ? Theme.Primary : Theme.TextPrimary);
        }

        public void SetDrawActive(bool active)
        {
            _isDrawing = active;
            _drawBtn.Content = Theme.CreateIcon(IconKind.Pen, 14, active ? Theme.Accent : Theme.TextPrimary);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE);
            NativeMethods.SetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TOOLWINDOW);
            NativeMethods.SetWindowDisplayAffinity(hwnd, NativeMethods.WDA_EXCLUDEFROMCAPTURE);
        }
    }
}
